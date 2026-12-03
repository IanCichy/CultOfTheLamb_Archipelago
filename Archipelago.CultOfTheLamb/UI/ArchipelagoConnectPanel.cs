using System;
using Archipelago.CultOfTheLamb.Console;
using BepInEx.Configuration;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.UI;

// The connect form. IMGUI rather than the game's UI, since a native form means reusing a
// prefab's private fields, and getting that wrong can break the game's menus.
internal class ArchipelagoConnectPanel : ApPanelBase
{
    private readonly ArchipelagoClient client;

    // The BepInEx config is where these are remembered between sessions
    private readonly ConfigEntry<string> serverEntry;
    private readonly ConfigEntry<int> portEntry;
    private readonly ConfigEntry<string> slotEntry;
    private readonly ConfigEntry<string> passwordEntry;

    private string server;
    private string port;
    private string slot;
    private string password;

    // Any fixed number other windows won't use
    protected override int WindowId => 0x0AA7E1;

    protected override string Title => "Archipelago";

    private GUIStyle labelStyle;
    private GUIStyle statusStyle;
    private GUIStyle warningStyle;
    private GUIStyle errorStyle;
    private GUIStyle selectedButtonStyle;

    // Controller state. The highlight only shows once a controller is used, so mouse players
    // never see it.
    private int selected;
    private bool showSelection;
    private bool stickHeld;
    private bool showingSaveWarning;

    // The A press that opened the panel from the pause menu is still "down" for a moment, and
    // would otherwise press Connect straight away
    private float ignoreControllerUntil;

    private readonly struct PanelButton
    {
        internal readonly string Label;
        internal readonly bool Enabled;
        internal readonly Action Press;

        internal PanelButton(string label, bool enabled, Action press)
        {
            Label = label;
            Enabled = enabled;
            Press = press;
        }
    }

    internal ArchipelagoConnectPanel(
        ArchipelagoClient client,
        ConfigEntry<string> serverEntry,
        ConfigEntry<int> portEntry,
        ConfigEntry<string> slotEntry,
        ConfigEntry<string> passwordEntry)
    {
        this.client = client;
        this.serverEntry = serverEntry;
        this.portEntry = portEntry;
        this.slotEntry = slotEntry;
        this.passwordEntry = passwordEntry;

        server = serverEntry.Value;
        port = portEntry.Value.ToString();
        slot = slotEntry.Value;
        password = passwordEntry.Value;
    }

    protected override void OnOpened()
    {
        selected = client.IsConnected ? 1 : 0;
        showSelection = false;
        stickHeld = true;
        showingSaveWarning = false;
        ignoreControllerUntil = Time.unscaledTime + 0.25f;
    }

    protected override void DrawContents(int id)
    {
        EnsureStyles();

        GUILayout.Space(4f);
        if (!HasLoadedSave() && !client.IsConnected)
        {
            GUILayout.Label("Load a save to connect. What you type here is remembered.",
                errorStyle);
        }
        else
        {
            GUILayout.Label(StatusText(), statusStyle);
        }

        GUILayout.Space(8f);

        server = Field("Server", server);
        port = Field("Port", port);
        slot = Field("Slot (your name)", slot);
        password = Field("Password", password, secret: true);

        GUILayout.Space(10f);

        if (SaveWarningUp)
        {
            GUILayout.Label(client.SaveWarning, warningStyle);
            GUILayout.Space(8f);
        }

        var buttons = Buttons();
        GUILayout.BeginHorizontal();

        for (var i = 0; i < buttons.Length; i++)
        {
            GUI.enabled = buttons[i].Enabled;
            var isSelected = showSelection && i == selected;

            // A tint over the normal button, so the shape and corners stay the same
            GUI.backgroundColor = isSelected ? new Color(1f, 0.15f, 0.15f) : Color.white;
            var style = isSelected ? selectedButtonStyle : GUI.skin.button;

            if (GUILayout.Button(buttons[i].Label, style, GUILayout.Height(34f)))
            {
                buttons[i].Press();
            }
        }

        GUI.enabled = true;
        GUI.backgroundColor = Color.white;
        GUILayout.EndHorizontal();

        GUILayout.Space(4f);

        // Only the title bar drags, so the fields stay clickable
        GUI.DragWindow(new Rect(0f, 0f, window.width, 24f));
    }

    // Left and right pick a button and confirm presses it. Typing still needs a keyboard, but a
    // controller player can connect and disconnect with details entered earlier.
    protected override void OnTick()
    {
        if (Time.unscaledTime < ignoreControllerUntil)
        {
            return;
        }

        var buttons = Buttons();

        // The save warning swaps the buttons out, so start on Cancel rather than "Connect anyway"
        if (SaveWarningUp != showingSaveWarning)
        {
            showingSaveWarning = SaveWarningUp;
            selected = showingSaveWarning ? 1 : 0;
        }

        var stick = ControllerAxis(UiHorizontalAction);
        if (Mathf.Abs(stick) < 0.5f)
        {
            stickHeld = false;
        }
        else if (!stickHeld)
        {
            stickHeld = true;
            showSelection = true;
            selected = (selected + (stick > 0f ? 1 : buttons.Length - 1)) % buttons.Length;
        }

        if (!ControllerButtonDown(UiAcceptAction))
        {
            return;
        }

        showSelection = true;
        if (selected < buttons.Length && buttons[selected].Enabled)
        {
            buttons[selected].Press();
        }
    }

    private bool SaveWarningUp => client.SaveWarning != null && !client.Connecting;

    // One list for the mouse and the controller, so they can't disagree about what's enabled
    private PanelButton[] Buttons()
    {
        if (SaveWarningUp)
        {
            return new[]
            {
                new PanelButton("Connect anyway", true, () =>
                {
                    client.AcceptSaveWarning();
                    SaveAndConnect();
                }),
                new PanelButton("Cancel", true, client.DismissSaveWarning),
            };
        }

        // Only an attempt in flight blocks Connect. A pending retry doesn't, so pressing it
        // retries straight away instead of waiting out the backoff.
        var canConnect = !client.Connecting && HasLoadedSave() && slot.Trim().Length > 0;

        return new[]
        {
            new PanelButton("Connect", canConnect, SaveAndConnect),

            // While retrying this means "stop retrying"
            new PanelButton("Disconnect", client.IsConnected || client.Reconnecting,
                ArchipelagoConsoleCommand.Disconnect),

            new PanelButton("Close (Esc)", true, () => Close("the Close button")),
        };
    }

    private string Field(string label, string value, bool secret = false)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, labelStyle, GUILayout.Width(110f));

        var result = secret
            ? GUILayout.PasswordField(value ?? string.Empty, '*', GUILayout.Height(26f))
            : GUILayout.TextField(value ?? string.Empty, GUILayout.Height(26f));

        GUILayout.EndHorizontal();
        return result;
    }

    // In-progress states win over the last error, so a retry doesn't flash the old failure.
    // The attempt number shows it's still trying during a long backoff.
    private string StatusText()
    {
        if (client.IsConnected)
        {
            return $"Connected as {ArchipelagoClient.ConnectedPlayerName}.";
        }

        if (client.Connecting)
        {
            return "Connecting...";
        }

        if (client.Reconnecting)
        {
            return $"Lost the connection, retrying (attempt {client.ReconnectAttempt}). "
                + "Press Connect to retry now, or Disconnect to give up.";
        }

        if (client.LastError == null)
        {
            return "Not connected.";
        }

        // Can be a whole exception. The log has the full text.
        var error = client.LastError;
        if (error.Length > 140)
        {
            error = error.Substring(0, 137) + "...";
        }

        return $"Not connected. {error}";
    }

    // Saved before connecting, not after, so a typo is still there to fix when it fails
    private void SaveAndConnect()
    {
        serverEntry.Value = server.Trim();
        portEntry.Value = ParsePort();
        slotEntry.Value = slot.Trim();
        passwordEntry.Value = password;

        ArchipelagoConsoleCommand.Connect(server.Trim(), ParsePort(), slot.Trim(), password);
    }

    // Not a number falls back to the last saved port
    private int ParsePort() => int.TryParse(port, out var parsed) ? parsed : portEntry.Value;

    private void EnsureStyles()
    {
        if (labelStyle != null)
        {
            return;
        }

        labelStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
        statusStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontStyle = FontStyle.Bold };
        warningStyle = new GUIStyle(statusStyle);
        warningStyle.normal.textColor = new Color(1f, 0.78f, 0.3f);
        errorStyle = new GUIStyle(statusStyle);
        errorStyle.normal.textColor = new Color(1f, 0.42f, 0.42f);

        selectedButtonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        selectedButtonStyle.normal.textColor = Color.white;
        selectedButtonStyle.hover.textColor = Color.white;
    }
}
