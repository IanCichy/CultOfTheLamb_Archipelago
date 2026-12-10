using System;
using Archipelago.CultOfTheLamb.UI;
using HarmonyLib;
using Lamb.UI;
using Lamb.UI.AltarMenu;
using TMPro;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Adds an Archipelago entry to the Temple Altar menu.
// It opens the sermon tree viewer.
[HarmonyPatch(typeof(UIAltarMenuController))]
internal static class AltarMenuButtonPatch
{
    private const string ButtonName = "ArchipelagoSermonsButton";

    // The cloned label fits about eight characters.
    // Widening it would overlap Crown and Rituals (icons are ~130px apart).
    private const string ButtonLabel = "AP";

    private const string ButtonDescription =
        "Archipelago: view the sermon upgrades you have been granted.";

    private const int PlayerUpgradesIndex = 1;

    private static readonly AccessTools.FieldRef<UIAltarMenuController, MMButton> PlayerUpgradesButton =
        AccessTools.FieldRefAccess<UIAltarMenuController, MMButton>("_playerUpgradesButton");

    private static readonly AccessTools.FieldRef<UIAltarMenuController, TextMeshProUGUI> Description =
        AccessTools.FieldRefAccess<UIAltarMenuController, TextMeshProUGUI>("_description");

    private static readonly AccessTools.FieldRef<int> DefaultIndex =
        AccessTools.StaticFieldRefAccess<int>(
            AccessTools.Field(typeof(UIAltarMenuController), "_defaultIndex"));

    [HarmonyPatch(nameof(UIAltarMenuController.Start))]
    [HarmonyPostfix]
    private static void Start_Postfix(UIAltarMenuController __instance)
    {
        try
        {
            AddButton(__instance);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not add the Archipelago entry to the altar menu: {e}");
        }
    }

    private static void AddButton(UIAltarMenuController menu)
    {
        if (!SermonTreeViewer.IsAvailable)
        {
            return;
        }

        var donor = PlayerUpgradesButton(menu);
        if (donor == null)
        {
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

        var button = clone.GetComponent<MMButton>();
        if (button == null)
        {
            return;
        }

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => OnClicked(menu));

        // OnSelected isn't serialized. The clone starts with no handlers.
        button.OnSelected = () =>
        {
            var description = Description(menu);
            if (description != null)
            {
                description.text = ButtonDescription;
            }
        };

        MenuButtonPatch.SetLabel(clone, ButtonLabel);

        Log.LogInfo("[AP] Added the Archipelago entry to the Temple Altar menu.");
    }

    // Blocks a second click while the menu is hiding.
    // A second OnHidden handler would leave nothing to reopen the altar.
    private static bool opening;

    // Hides the altar, opens the viewer and brings the altar back when it closes.
    // Same flow as Interaction_TempleAltar.DoCultUpgrade (:353).
    private static void OnClicked(UIAltarMenuController menu)
    {
        if (opening)
        {
            return;
        }

        opening = true;

        var altar = Interaction_TempleAltar.Instance;

        // Opens on OnHidden. SetMenuInstance does nothing while the altar is still the current menu.
        Action openViewer = null;
        openViewer = () =>
        {
            menu.OnHidden -= openViewer;
            SermonTreeViewer.Open(() => ReopenAltar(altar));
        };
        menu.OnHidden += openViewer;

        MonoSingleton<UIManager>.Instance.ForceBlockMenus = false;

        // OnInteract does nothing while Activated is true (Interaction_TempleAltar :132)
        if (altar != null)
        {
            altar.Activated = false;
        }

        // Hide, not Cancel.
        // Cancel runs DoCancel, which unpauses the sim, resets the camera and releases the followers.
        menu.Hide(false);

        // Left set: the next altar open focuses Player Upgrades, right above our entry.
        DefaultIndex() = PlayerUpgradesIndex;
    }

    // Reopens one frame later, not inside OnHidden.
    // The tree's OnHideCompleted kills every tween after it.
    // UIManager clears its current menu in a later hide handler.
    private static void ReopenAltar(Interaction_TempleAltar altar)
    {
        // Cleared before any return, or the entry stays dead for the session.
        opening = false;

        if (altar == null)
        {
            return;
        }

        var plugin = ArchipelagoPlugin.Instance;
        if (plugin == null)
        {
            OpenAltarNow(altar);
            return;
        }

        plugin.StartCoroutine(ReopenNextFrame(altar));
    }

    private static System.Collections.IEnumerator ReopenNextFrame(Interaction_TempleAltar altar)
    {
        yield return null;
        OpenAltarNow(altar);
    }

    private static void OpenAltarNow(Interaction_TempleAltar altar)
    {
        if (altar == null)
        {
            return;
        }

        var state = altar.state != null ? altar.state : PlayerFarming.Instance?.state;
        if (state == null)
        {
            Log.LogWarning("[AP] No state machine to reopen the altar with.");
            return;
        }

        altar.OnInteract(state);
    }
}
