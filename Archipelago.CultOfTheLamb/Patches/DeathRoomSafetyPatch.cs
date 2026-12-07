using HarmonyLib;
using MMTools;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Sends the player home when the death screen wants a room that doesn't exist. Both special
// death rooms are built as part of a crusade, so elsewhere the fade throws on a room that was
// never loaded and leaves a black screen.
internal static class DeathRoomSafetyPatch
{
    // Asks whether the room is loaded, since the player's location doesn't reliably say whether
    // this is a crusade. Both rooms sit inactive until played, so the search includes inactive.
    private static bool RoomIsInScene<T>() where T : Object =>
        Object.FindObjectOfType<T>(true) != null;

    private static void GoHome(string room)
    {
        Time.timeScale = 1f;
        Log.LogInfo($"[AP] Died where there is no {room}. Returning to base instead.");

        // ToShip doesn't update CurrentLocation, and the world map won't travel to the location
        // it holds (UIWorldMapMenuController.cs:182), so it has to say Base.
        DataManager.Instance.CurrentLocation = FollowerLocation.Base;

        GameManager.ToShip("Base Biome 1", 2f, MMTransition.Effect.BlackFade);
    }

    [HarmonyPatch(typeof(DeathCatRoomManager), nameof(DeathCatRoomManager.Play))]
    internal static class DeathCatRoom
    {
        // Falling through gives the vanilla black screen for one death, which beats breaking all.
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

    // Checked before the Death Cat room, and its condition is story progress only, with no test
    // for where the player is. So any death anywhere can be routed here.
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

        // The line after Play() reads MysticShopKeeperManager.Instance.transform, so skipping the
        // room isn't enough. The stand-in starts inactive so the real room's startup never runs.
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
