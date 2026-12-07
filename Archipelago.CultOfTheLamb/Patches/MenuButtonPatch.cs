using System;
using HarmonyLib;
using I2.Loc;
using Lamb.UI.MainMenu;
using Lamb.UI.PauseMenu;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Clones an existing menu button so the entry inherits the prefab's styling and hover behavior.
// The pause menu entry is the one that matters, since connecting can only finish at a loaded save
// (ApPanelBase.HasLoadedSave).
[HarmonyPatch]
internal static class MenuButtonPatch
{
    internal static event Action OnArchipelagoButtonPressed;

    private const string ButtonName = "ArchipelagoButton";
    private const string ButtonLabel = "Archipelago";

    private static readonly AccessTools.FieldRef<UIPauseMenuController, MMButton> TwitchButtonField =
        AccessTools.FieldRefAccess<UIPauseMenuController, MMButton>("_twitchSettingsButton");

    private static readonly AccessTools.FieldRef<MainMenu, Button> SettingsButtonField =
        AccessTools.FieldRefAccess<MainMenu, Button>("_settingsButton");

    // Twitch Settings is the donor because it is also a connection to an outside service
    [HarmonyPatch(typeof(UIPauseMenuController), "Start")]
    [HarmonyPostfix]
    private static void PauseMenu_Start_Postfix(UIPauseMenuController __instance)
    {
        TryAddButton(() => TwitchButtonField(__instance), "pause menu", donorHasGlyph: true);
    }

    [HarmonyPatch(typeof(MainMenu), "Start")]
    [HarmonyPostfix]
    private static void MainMenu_Start_Postfix(MainMenu __instance)
    {
        TryAddButton(() => SettingsButtonField(__instance), "main menu", donorHasGlyph: false);
    }

    // A throw in a Start postfix leaves the menu half-initialized. The donor is a delegate so the
    // field refs, which throw from the type initializer if the game renames a field, resolve
    // inside this try.
    private static void TryAddButton(Func<Button> donor, string where, bool donorHasGlyph)
    {
        try
        {
            AddButton(donor(), where, donorHasGlyph);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not add the Archipelago button to the {where}: {e}");
        }
    }

    private static void AddButton(Button donor, string where, bool donorHasGlyph)
    {
        if (donor == null)
        {
            Log.LogWarning($"[AP] No donor button found for the {where} - skipping.");
            return;
        }

        var parent = donor.transform.parent;
        if (parent == null)
        {
            return;
        }

        // Start can run again on a rebuilt menu
        if (parent.Find(ButtonName) != null)
        {
            return;
        }

        var clone = UnityEngine.Object.Instantiate(donor.gameObject, parent);
        clone.name = ButtonName;
        clone.SetActive(true);

        clone.transform.SetSiblingIndex(donor.transform.GetSiblingIndex() + 1);

        var button = clone.GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => OnArchipelagoButtonPressed?.Invoke());

        SetLabel(clone, ButtonLabel);
        if (donorHasGlyph)
        {
            SetIcon(clone, where);
        }

        Log.LogInfo($"[AP] Added the Archipelago button to the {where}.");
    }

    // Matched on the sprite name because a button is several Images deep and replacing the wrong
    // one wipes its background. A sprite name breaks on any art rename, so a miss warns.
    private static void SetIcon(GameObject button, string where)
    {
        var icon = ApAssets.IconSprite();
        if (icon == null)
        {
            return;
        }

        var replacedAny = false;
        foreach (var image in button.GetComponentsInChildren<Image>(true))
        {
            if (image.sprite == null)
            {
                continue;
            }

            if (image.sprite.name.IndexOf("twitch", StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            image.sprite = icon;
            image.preserveAspect = true;
            replacedAny = true;
        }

        if (!replacedAny)
        {
            Log.LogWarning($"[AP] Expected a glyph on the {where} donor button and found none - "
                + "the Archipelago button will be text-only. The sprite may have been renamed.");
        }
    }

    // Every menu label has an I2 Localize component that rewrites its text on enable and on any
    // language change, so the components have to go before .text is set.
    internal static void SetLabel(GameObject button, string label)
    {
        foreach (var localize in button.GetComponentsInChildren<Localize>(true))
        {
            UnityEngine.Object.Destroy(localize);
        }

        foreach (var text in button.GetComponentsInChildren<TMP_Text>(true))
        {
            text.text = label;
        }
    }
}
