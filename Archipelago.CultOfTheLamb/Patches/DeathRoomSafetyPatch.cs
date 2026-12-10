using HarmonyLib;
using MMTools;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Sends the player home when the death screen wants a death room that isn't loaded.
// The Death Cat and Mystic Shop keeper rooms only exist during a crusade.
internal static class DeathRoomSafetyPatch
{
    // The player's location doesn't reliably say whether this is a crusade.
    // Includes inactive objects: both rooms sit inactive until played.
    private static bool RoomIsInScene<T>() where T : Object =>
        Object.FindObjectOfType<T>(true) != null;

    private static void GoHome(string room)
    {
        Time.timeScale = 1f;
        Log.LogInfo($"[AP] Died where there is no {room}. Returning to base instead.");

        // ToShip doesn't set CurrentLocation.
        // The world map won't travel to the current location (UIWorldMapMenuController :182).
        DataManager.Instance.CurrentLocation = FollowerLocation.Base;

        GameManager.ToShip("Base Biome 1", 2f, MMTransition.Effect.BlackFade);
    }

    [HarmonyPatch(typeof(DeathCatRoomManager), nameof(DeathCatRoomManager.Play))]
    internal static class DeathCatRoom
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            try
            {
                if (RoomIsInScene<DeathCatRoomManager>())
                {
                    return true;
                }

                GoHome("Death Cat room");
                return false;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"[AP] Couldn't check for the Death Cat room, so the game's own "
                    + $"handling stands: {e}");
                return true;
            }
        }
    }

    // Checked before the Death Cat room (UIDeathScreenOverlayController :450).
    // Its condition is story progress only. Any death anywhere can land here.
    [HarmonyPatch(typeof(MysticShopKeeperManager), nameof(MysticShopKeeperManager.Play))]
    internal static class MysticShop
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            try
            {
                if (RoomIsInScene<MysticShopKeeperManager>())
                {
                    return true;
                }

                StubInstance();
                GoHome("Mystic Shop keeper room");
                return false;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"[AP] Couldn't check for the Mystic Shop keeper room, so the "
                    + $"game's own handling stands: {e}");
                return true;
            }
        }

        // The line after Play() reads MysticShopKeeperManager.Instance.transform (:457).
        // Inactive stand-in, the real room's startup never runs.
        private static void StubInstance()
        {
            if (MysticShopKeeperManager.Instance != null)
            {
                return;
            }

            var stub = new GameObject("AP_MysticShopKeeperStub");
            stub.SetActive(false);
            MysticShopKeeperManager.Instance = stub.AddComponent<MysticShopKeeperManager>();
        }
    }
}
