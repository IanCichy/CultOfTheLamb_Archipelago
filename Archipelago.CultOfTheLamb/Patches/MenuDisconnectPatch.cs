using System;
using Archipelago.CultOfTheLamb.Console;
using HarmonyLib;
using Lamb.UI.MainMenu;

namespace Archipelago.CultOfTheLamb.Patches;

// Ends the session on the way back to the main menu.
// A connection never follows the player into a different save.
[HarmonyPatch(typeof(MainMenu), "Start")]
internal static class MenuDisconnectPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        try
        {
            var client = ArchipelagoPlugin.Instance?.Client;
            if (client == null)
            {
                return;
            }

            // Left up, the warning's Connect anyway would run at the menu, past the loaded-save check.
            client.DismissSaveWarning();

            // Also stops a retry loop, or it reconnects at the menu or inside the next save.
            if (!client.IsConnected && !client.Reconnecting)
            {
                return;
            }

            Log.LogInfo("[AP] Back at the main menu, so the session is being closed. Reconnect "
                + "after loading a save.");

            ArchipelagoConsoleCommand.Disconnect();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't close the session on returning to the menu, so it "
                + $"may still be connected: {e.Message}");
        }
    }
}
