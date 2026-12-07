using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Only the slot shops shopKeeperManager drives. The Mystic Shop, spider shop, seed shop and others
// take payment themselves. Patched rather than using OnItemBought, which is per-instance and would
// mean hooking every slot object as it spawns.
[HarmonyPatch(typeof(Interaction_BuyItem))]
internal static class ShopPurchasePatch
{
    internal static event Action<BuyEntry> OnItemPurchased;

    [HarmonyPatch("Activate")]
    [HarmonyPostfix]
    private static void Activate_Postfix(Interaction_BuyItem __instance)
    {
        // customItemForSale entries are built at runtime and Activate() bails early for them, so
        // there is nothing stable to key a location off.
        if (__instance == null || __instance.customItemForSale)
        {
            return;
        }

        var entry = __instance.itemForSale;
        if (entry == null)
        {
            return;
        }

        Log.LogInfo($"[AP] Shop purchase: tarot={entry.TarotCard} card={entry.Card} "
            + $"decoration={entry.Decoration} item={entry.itemToBuy} "
            + $"cost={entry.itemCost} {entry.costType}");

        try
        {
            OnItemPurchased?.Invoke(entry);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] A shop purchase completed but reporting it failed: {e}");
        }
    }
}
