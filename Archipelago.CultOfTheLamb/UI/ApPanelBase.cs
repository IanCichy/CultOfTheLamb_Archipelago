using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Archipelago.CultOfTheLamb.UI;

// Freezing the player and suspending the game's UI input both wait for the first repaint rather
// than Open. Applied up front, a window that never appears would leave the player frozen with the
// only way out drawn inside it.
internal abstract class ApPanelBase
{
    // Two IMGUI windows sharing one id fight over position and focus, so each must be unique.
    protected abstract int WindowId { get; }

    protected abstract string Title { get; }

    protected abstract void DrawContents(int id);

    internal bool IsOpen { get; private set; }

    // IMGUI's default font is unreadably small on modern screens, so everything is authored at this
    // height and scaled to the actual screen.
    protected const float DesignHeight = 1080f;

    protected Rect window = new(60f, 60f, 460f, 0f);

    // So closing can't unfreeze something else that started while the panel was open, such as
    // a cutscene.
    private bool frozePlayer;

    private readonly List<BaseInputModule> suspendedModules = new();

    private ApPanelHost host;

    private bool hasRepainted;

    // No draw calls means OnGUI never ran, while draws with no repaints means IMGUI ran and Unity
    // never painted the window.
    private int drawCalls;
    private int repaintCalls;

    private bool drawFailed;
    private bool loggedScaleFallback;

    // One entry per panel constructed in Awake, so it never grows during play.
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

        // With no live host there is no OnGUI call at all, so refusing beats opening blind.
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

        // A zero screen height scales the window to nothing while everything else looks healthy.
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

    // The host is disabled while the panel is closed, so IMGUI dispatch costs nothing.
    internal void AttachTo(ApPanelHost host)
    {
        this.host = host;
        host.Panel = this;
        host.enabled = IsOpen;
    }

    // Driven from ArchipelagoPlugin.Update rather than the host, because a way out of a panel
    // that cannot draw must not run through the thing that cannot draw.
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
                // Shares the plugin's only Update with draining the client's queues. Logged once,
                // or a persistent fault would bury the rest of the log.
                if (!loggedTickFailure)
                {
                    loggedTickFailure = true;
                    Log.LogError("[AP] A panel's per-frame check threw, so its escape key is "
                        + $"unreliable for this session: {e}");
                }
            }
        }
    }

    // The escape hatch, so everything in here has to work with the window invisible.
    private void Tick()
    {
        if (!IsOpen)
        {
            return;
        }

        // One that has painted is on screen with its own Close button, and pulling it out over a
        // single bad frame would be the worse trade.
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

    // The game's UI actions (RewiredUIInputSource.cs:39-69)
    protected const int UiHorizontalAction = 35;
    protected const int UiAcceptAction = 38;
    protected const int UiCancelAction = 39;

    // Rewired also maps keys like Space and Backspace to these, which would fire while typing.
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

    // The pause button matters, since a controller player can't reach the drawn Close button once
    // UI input is suspended. Read from Rewired because InputManager's Instance getter re-inits
    // Steam input when the game has not (Singleton.cs:9-18, InputManager.cs:47-54).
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

            // RewiredInputManager only wraps this call (RewiredInputManager.cs:30) and needs an
            // unreferenced assembly. Same sweep as InputSource.GetButtonDown
            // (InputSource.cs:89-104).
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

        // Only catches GUILayout.Window itself. IMGUI runs DrawContents after this returns, so a
        // throw in the contents is logged by Unity instead, and Escape or pause is the way out.
        try
        {
            window = GUILayout.Window(WindowId, window, DrawContents, Title);
        }
        catch (ExitGUIException)
        {
            // IMGUI's own control flow, and swallowing it corrupts the pass it is unwinding.
            GUI.matrix = previousMatrix;
            throw;
        }
        catch (Exception e)
        {
            // Tick does the closing, so a GUI pass already in trouble doesn't tear state down too.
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

        FreezePlayer();
        SuspendGameUi();
    }

    // A non-positive height would scale the window to nothing, leaving its side effects with no
    // visible window, so that falls back to 1:1.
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

    // Otherwise typing walks the player around. The state has no timeout
    // (PlayerFarming.cs:757-771) and nothing in the game clears it, so it waits for a repaint.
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

    // IMGUI and the game's UI take input separately, so clicks would land on the menu behind too.
    // The modules are disabled rather than the EventSystem, because the game reads
    // EventSystem.current unguarded every frame (ForceSelection.cs:13, :24, :33).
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

    // The game's menus read the controller through UINavigatorNew, not the EventSystem. The
    // game's own error popup uses the same two locks (ErrorMessage.cs:15-25).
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

        // So closing doesn't unlock a menu the game had locked already.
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
