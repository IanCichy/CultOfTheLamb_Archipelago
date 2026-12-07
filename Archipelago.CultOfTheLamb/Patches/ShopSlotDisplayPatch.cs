using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Turns a tarot shop slot into an Archipelago check. Everything here re-raises as an event or asks
// through a delegate, so ShopIconService stays the only place that knows about locations.
[HarmonyPatch]
internal static class ShopSlotDisplayPatch
{
    internal static event Action<shopKeeperManager> OnShopInitialized;

    internal static event Action<Interaction_BuyItem> OnLabelBuilt;

    private static readonly AccessTools.FieldRef<Interaction, string> LabelField =
        AccessTools.FieldRefAccess<Interaction, string>("label");

    // Interaction.Label's getter calls GetLabel() (Interaction.cs:136), and handlers run from a
    // GetLabel postfix, so going through the property would recurse.
    internal static void ReplaceLabel(Interaction_BuyItem buyItem, string label)
    {
        if (buyItem == null || string.IsNullOrEmpty(label))
        {
            return;
        }

        LabelField(buyItem) = label;
    }

    // Returns null when the card is not an AP location. The delegate itself is null while
    // disconnected, which leaves this whole file inert.
    internal static Func<TarotCards.Card, bool?> SlotIsSpent;

    private static bool initializingTarotShop;

    // The only initializer a tarot shop runs: shopKeeperManager.Start branches on TarotCardShop.
    [HarmonyPatch(typeof(shopKeeperManager), "InitTarotShop")]
    [HarmonyPrefix]
    private static void InitTarotShop_Prefix()
    {
        initializingTarotShop = true;
    }

    [HarmonyPatch(typeof(shopKeeperManager), "InitTarotShop")]
    [HarmonyPostfix]
    private static void InitTarotShop_Postfix(shopKeeperManager __instance)
    {
        try
        {
            OnShopInitialized?.Invoke(__instance);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] A tarot shop opened but marking its slots failed: {e}");
        }
    }

    // A finalizer, so one exception in InitTarotShop can't leave TrinketUnlocked overridden for
    // the rest of the session.
    [HarmonyPatch(typeof(shopKeeperManager), "InitTarotShop")]
    [HarmonyFinalizer]
    private static void InitTarotShop_Finalizer()
    {
        initializingTarotShop = false;
    }

    // InitTarotShop shows a slot only if you don't own the card (shopKeeperManager.cs:362), so a
    // card from the multiworld would hide its slot and a bought slot would come back. Answering
    // from check state leaves price, stock and the sold out sign alone.
    [HarmonyPatch(typeof(DataManager), nameof(DataManager.TrinketUnlocked))]
    [HarmonyPrefix]
    private static bool TrinketUnlocked_Prefix(TarotCards.Card card, ref bool __result)
    {
        if (!initializingTarotShop || SlotIsSpent == null)
        {
            return true;
        }

        bool? spent;
        try
        {
            spent = SlotIsSpent(card);
        }
        catch (Exception e)
        {
            // A wrong-looking slot beats throwing out of InitTarotShop and leaving the shop empty.
            Log.LogWarning($"[AP] Couldn't read the check state for tarot slot {card}, so the "
                + $"shop decides for itself: {e}");
            return true;
        }

        if (!spent.HasValue)
        {
            return true;
        }

        __result = spent.Value;
        return false;
    }

    [HarmonyPatch(typeof(Interaction_BuyItem), "GetLabel")]
    [HarmonyPostfix]
    private static void GetLabel_Postfix(Interaction_BuyItem __instance)
    {
        try
        {
            OnLabelBuilt?.Invoke(__instance);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't rewrite a shop slot label: {e}");
        }
    }

    internal static event Action<UITarotDisplay, TarotCards.Card> OnTarotDisplayBuilt;

    private static readonly AccessTools.FieldRef<UITarotDisplay, TarotCards.Card> DisplayCardField =
        AccessTools.FieldRefAccess<UITarotDisplay, TarotCards.Card>("tarotCard");
    private static readonly AccessTools.FieldRef<UITarotDisplay, TMP_Text> DisplayTitleField =
        AccessTools.FieldRefAccess<UITarotDisplay, TMP_Text>("title");
    private static readonly AccessTools.FieldRef<UITarotDisplay, TMP_Text> DisplayLoreField =
        AccessTools.FieldRefAccess<UITarotDisplay, TMP_Text>("loreText");
    private static readonly AccessTools.FieldRef<UITarotDisplay, TMP_Text> DisplayDescriptionField =
        AccessTools.FieldRefAccess<UITarotDisplay, TMP_Text>("descriptionText");

    // LocalizeText rather than Play, because it also runs on a language change. Needs no scoping
    // because TarotCardDisplay is the only thing that spawns a UITarotDisplay.
    [HarmonyPatch(typeof(UITarotDisplay), "LocalizeText")]
    [HarmonyPostfix]
    private static void LocalizeText_Postfix(UITarotDisplay __instance)
    {
        // The field refs resolve by name, so a drifted game build lands here.
        try
        {
            OnTarotDisplayBuilt?.Invoke(__instance, DisplayCardField(__instance));
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't rewrite the floating tarot panel: {e}");
        }
    }

    // Null leaves a line as it was
    internal static void SetTarotDisplayText(
        UITarotDisplay display, string title, string lore, string description)
    {
        if (display == null)
        {
            return;
        }

        var titleText = DisplayTitleField(display);
        if (titleText != null && title != null)
        {
            titleText.text = title;
        }

        var loreText = DisplayLoreField(display);
        if (loreText != null && lore != null)
        {
            loreText.text = lore;
        }

        var descriptionText = DisplayDescriptionField(display);
        if (descriptionText != null && description != null)
        {
            descriptionText.text = description;
        }
    }

    // Card to the time its entry goes stale
    private static readonly Dictionary<TarotCards.Card, float> suppressedUnlocks = new();

    // The purchase runs about 1.5 seconds from buy to unlock (Interaction_BuyItem.cs:346 through
    // UITarotCardsMenuController.cs:52). Overshooting only costs a stale entry.
    private const float SuppressionWindowSeconds = 15f;

    // An AP slot is a location, not a purchase, so without this one buy pays out twice.
    internal static void SuppressNextUnlock(TarotCards.Card card)
    {
        suppressedUnlocks[card] = Time.unscaledTime + SuppressionWindowSeconds;
    }

    // A stale entry reads as no suppression, so a failure counts a card as earned rather than
    // silently swallowing it.
    internal static bool ConsumeSuppressedUnlock(TarotCards.Card card)
    {
        if (!suppressedUnlocks.TryGetValue(card, out var expiresAt))
        {
            return false;
        }

        suppressedUnlocks.Remove(card);

        if (Time.unscaledTime <= expiresAt)
        {
            return true;
        }

        Log.LogInfo($"[AP] Stale unlock suppression for {card} - treating it as earned normally.");
        return false;
    }
}
