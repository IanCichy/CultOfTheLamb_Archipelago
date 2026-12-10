using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Archipelago.CultOfTheLamb.UI;

// Base for the mod's IMGUI panels: open, close, draw and the close keys.
// Freezes the player and the game's menus while a panel is on screen.
internal abstract class ApPanelBase
{
    // Unique per panel. Two windows with one id fight over position and focus.
    protected abstract int WindowId { get; }

    protected abstract string Title { get; }

    protected abstract void DrawContents(int id);

    internal bool IsOpen { get; private set; }

    // Panels are laid out at this screen height and scaled to the real one.
    protected const float DesignHeight = 1080f;

    protected Rect window = new(60f, 60f, 460f, 0f);

    // True only when this panel froze the player.
    // Closing won't unfreeze a cutscene that started while it was open.
    private bool frozePlayer;

    private readonly List<BaseInputModule> suspendedModules = new();

    private ApPanelHost host;

    private bool hasRepainted;

    // Zero draws means OnGUI never ran.
    // Draws with no repaints means IMGUI ran but the window never painted.
    private int drawCalls;
    private int repaintCalls;

    private bool drawFailed;
    private bool loggedScaleFallback;

    // Every panel, added by its constructor.
    private static readonly List<ApPanelBase> panels = new();

    private static bool loggedInputFailure;
    private static bool loggedTickFailure;

    protected ApPanelBase()
    {
        panels.Add(this);
    }

    internal void Toggle()
    {
        if (IsOpen)
        {
            Close("toggled off");
        }
        else
        {
            Open();
        }
    }

    internal void Open()
    {
        if (IsOpen)
        {
            Log.LogInfo($"[AP] The {Title} panel is already open.");
            return;
        }

        // No host means no OnGUI calls, and the panel would open invisible.
        if (host == null)
        {
            Log.LogWarning($"[AP] The {Title} panel has no OnGUI host, so it cannot be shown. "
                + "The mod's own GameObject is gone or was never set up.");
            return;
        }

        IsOpen = true;
        host.enabled = true;

        hasRepainted = false;
        drawCalls = 0;
        repaintCalls = 0;
        drawFailed = false;
        loggedScaleFallback = false;

        OnOpened();

        // Logs the screen size. A zero height scales the window to nothing.
        Log.LogInfo($"[AP] Opened the {Title} panel. Screen {Screen.width}x{Screen.height}, "
            + $"scale {CurrentScale():0.000}. Escape, pause or back closes it.");
    }

    internal void Close(string reason = "requested")
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        if (host != null)
        {
            host.enabled = false;
        }

        UnfreezePlayer();
        RestoreGameUi();

        Log.LogInfo($"[AP] Closed the {Title} panel ({reason}). Drew {drawCalls} times, "
            + $"repainted {repaintCalls} times.");
    }

    protected virtual void OnOpened()
    {
    }

    // The host stays disabled while the panel is closed.
    internal void AttachTo(ApPanelHost host)
    {
        this.host = host;
        host.Panel = this;
        host.enabled = IsOpen;
    }

    // Called from ArchipelagoPlugin.Update, not the host.
    // A panel that can't draw still has to close.
    internal static void TickAll()
    {
        UnlockGameNavigatorWhenDue();

        for (var i = 0; i < panels.Count; i++)
        {
            try
            {
                panels[i].Tick();
            }
            catch (Exception e)
            {
                // Logged once, or a persistent fault would bury the rest of the log.
                if (!loggedTickFailure)
                {
                    loggedTickFailure = true;
                    Log.LogError("[AP] A panel's per-frame check threw, so its escape key is "
                        + $"unreliable for this session: {e}");
                }
            }
        }
    }

    // The way out. Everything here has to work with the window invisible.
    private void Tick()
    {
        if (!IsOpen)
        {
            return;
        }

        // Only closes a panel that never painted. One that painted has its own Close button.
        if (drawFailed && !hasRepainted)
        {
            Close("it threw before it ever drew");
            return;
        }

        if (ClosePressed())
        {
            Close("Escape, pause or back");
            return;
        }

        OnTick();
    }

    protected virtual void OnTick()
    {
    }

    // The game's UI actions (RewiredUIInputSource (:35-69))
    protected const int UiHorizontalAction = 35;
    protected const int UiAcceptAction = 38;
    protected const int UiCancelAction = 39;

    // Controller only, or keys like Space and Backspace would fire these while typing.
    protected static bool ControllerButtonDown(int action)
    {
        if (!Rewired.ReInput.isReady)
        {
            return false;
        }

        for (var i = 0; i < 4; i++)
        {
            var player = Rewired.ReInput.players.GetPlayer(i);
            if (player != null && player.GetButtonDown(action) && UsingController(player))
            {
                return true;
            }
        }

        return false;
    }

    protected static float ControllerAxis(int action)
    {
        if (!Rewired.ReInput.isReady)
        {
            return 0f;
        }

        for (var i = 0; i < 4; i++)
        {
            var player = Rewired.ReInput.players.GetPlayer(i);
            if (player == null || !UsingController(player))
            {
                continue;
            }

            var value = player.GetAxis(action);
            if (Mathf.Abs(value) > 0.01f)
            {
                return value;
            }
        }

        return 0f;
    }

    private static bool UsingController(Rewired.Player player) =>
        player.controllers.GetLastActiveController()?.type == Rewired.ControllerType.Joystick;

    // Escape, the pause button, or a controller's cancel.
    // A controller can't reach the drawn Close button while UI input is suspended.
    // Reads Rewired directly. InputManager's Instance getter can re-init Steam input
    // (Singleton (:9-18), InputManager (:47-54)).
    private static bool ClosePressed()
    {
        try
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                return true;
            }

            if (!Rewired.ReInput.isReady)
            {
                return false;
            }

            // Same sweep as InputSource.GetButtonDown (InputSource (:89-104)).
            // RewiredInputManager (:30) only wraps this call and needs an unreferenced assembly.
            for (var i = 0; i < 4; i++)
            {
                var player = Rewired.ReInput.players.GetPlayer(i);
                if (player != null && player.GetButtonDown(RewiredConsts.Action.Pause))
                {
                    return true;
                }
            }

            if (ControllerButtonDown(UiCancelAction))
            {
                return true;
            }
        }
        catch (Exception e)
        {
            if (!loggedInputFailure)
            {
                loggedInputFailure = true;
                Log.LogWarning("[AP] Could not read the close keys, so the panel's keyboard and "
                    + $"pause-button escapes are off for this session: {e.Message}");
            }
        }

        return false;
    }

    // OnGUI runs this several times a frame: a layout pass, one per input event, and a repaint.
    internal void Draw()
    {
        if (!IsOpen)
        {
            return;
        }

        drawCalls++;

        var scale = CurrentScale();
        var previousMatrix = GUI.matrix;

        // Scaling the matrix rather than each font keeps hit-testing correct.
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        // Catches GUILayout.Window only. IMGUI runs DrawContents after this returns.
        // Unity logs a throw in the contents, and Escape or pause still closes the panel.
        try
        {
            window = GUILayout.Window(WindowId, window, DrawContents, Title);
        }
        catch (ExitGUIException)
        {
            // IMGUI's own control flow. Swallowing it corrupts the pass it unwinds.
            GUI.matrix = previousMatrix;
            throw;
        }
        catch (Exception e)
        {
            // Tick does the closing, outside the GUI pass.
            if (!drawFailed)
            {
                drawFailed = true;
                Log.LogError($"[AP] The {Title} panel threw while drawing: {e}");
            }

            GUI.matrix = previousMatrix;
            return;
        }

        GUI.matrix = previousMatrix;

        // Only a repaint proves the window reached the screen.
        if (Event.current == null || Event.current.type != EventType.Repaint)
        {
            return;
        }

        repaintCalls++;

        if (hasRepainted)
        {
            return;
        }

        hasRepainted = true;

        Log.LogInfo($"[AP] The {Title} panel painted its first frame, so the player is frozen and "
            + "the game's menus are inert until it closes.");

        // Waits for the first repaint. A window that never shows would leave the player stuck.
        FreezePlayer();
        SuspendGameUi();
    }

    // Screen height over DesignHeight, else 1:1 when the height isn't positive.
    private float CurrentScale()
    {
        var height = Screen.height;
        if (height > 0)
        {
            return height / DesignHeight;
        }

        if (!loggedScaleFallback)
        {
            loggedScaleFallback = true;
            Log.LogWarning($"[AP] Screen.height is {height}, so the {Title} panel is drawing "
                + "unscaled. It will be the wrong size rather than invisible.");
        }

        return 1f;
    }

    // Connecting writes into save state, and the upgrade trees only exist once a save is up.
    protected static bool HasLoadedSave() =>
        DataManager.Instance != null && PlayerFarming.Instance != null;

    // Stops typing from walking the player around.
    // InActive has no timeout (PlayerFarming (:757-771)) and nothing in the game clears it.
    private void FreezePlayer()
    {
        if (PlayerFarming.Instance == null)
        {
            return;
        }

        try
        {
            PlayerFarming.SetStateForAllPlayers(StateMachine.State.InActive, false, null);
            frozePlayer = true;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not freeze the player for the panel: {e.Message}");
        }
    }

    private void UnfreezePlayer()
    {
        if (!frozePlayer)
        {
            return;
        }

        frozePlayer = false;

        if (PlayerFarming.Instance == null)
        {
            return;
        }

        try
        {
            PlayerFarming.SetStateForAllPlayers(StateMachine.State.Idle, false, null);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not restore the player after the panel: {e.Message}");
        }
    }

    // Stops clicks on the panel also landing on the game's menu behind it.
    // Disables the input modules, not the EventSystem. The game reads EventSystem.current
    // without a null check (ForceSelection (:13, :24, :36)).
    private void SuspendGameUi()
    {
        LockGameNavigator();

        var eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return;
        }

        foreach (var module in eventSystem.GetComponents<BaseInputModule>())
        {
            if (module.enabled)
            {
                module.enabled = false;
                suspendedModules.Add(module);
            }
        }
    }

    private void RestoreGameUi()
    {
        foreach (var module in suspendedModules)
        {
            if (module != null)
            {
                module.enabled = true;
            }
        }

        suspendedModules.Clear();

        // A frame late, or the button that closed the panel also reaches the menu behind it.
        if (lockedNavigator)
        {
            unlockNavigatorFrame = Time.frameCount + 1;
        }
    }

    // The game's menus read the controller through UINavigatorNew, not the EventSystem.
    // Same two locks as the game's error popup (ErrorMessage (:15-25)).
    private static bool lockedNavigator;
    private static bool navigatorWasLocked;
    private static int unlockNavigatorFrame = -1;

    private static void LockGameNavigator()
    {
        var navigator = MonoSingleton<src.UINavigator.UINavigatorNew>.Instance;
        if (navigator == null || lockedNavigator)
        {
            return;
        }

        // Closing won't unlock a menu the game had already locked.
        navigatorWasLocked = navigator.LockInput || navigator.LockNavigation;
        navigator.LockInput = true;
        navigator.LockNavigation = true;
        lockedNavigator = true;
        unlockNavigatorFrame = -1;
    }

    private static void UnlockGameNavigatorWhenDue()
    {
        if (unlockNavigatorFrame < 0 || Time.frameCount < unlockNavigatorFrame)
        {
            return;
        }

        unlockNavigatorFrame = -1;
        lockedNavigator = false;

        var navigator = MonoSingleton<src.UINavigator.UINavigatorNew>.Instance;
        if (navigator != null && !navigatorWasLocked)
        {
            navigator.LockInput = false;
            navigator.LockNavigation = false;
        }
    }
}
