using System;
using Archipelago.CultOfTheLamb.UI;
using HarmonyLib;
using Lamb.UI;
using Lamb.UI.AltarMenu;
using TMPro;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Adds an Archipelago entry to the Temple Altar menu that opens the sermon tree viewer. The altar
// is where players already look at what the Crown has given them.
[HarmonyPatch(typeof(UIAltarMenuController))]
internal static class AltarMenuButtonPatch
{
    private const string ButtonName = "ArchipelagoSermonsButton";

    // The label width comes from the cloned button, sized for eight characters, so TMP would wrap
    // "Archipelago" mid word. Widening it would overlap Crown and Rituals (icons are ~130px apart).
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
        // A throw in a Start postfix leaves the menu half-wired, which is worse than no button.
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

        // OnSelected is assigned at runtime rather than serialized, so the clone starts with none.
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

    // Blocks a second click before the menu finishes hiding, which would stack another OnHidden
    // handler whose Open call is refused, leaving nothing to reopen the altar.
    private static bool opening;

    // Mirrors Interaction_TempleAltar.DoCultUpgrade: hide the altar, open the next screen, and
    // bring the altar back when it closes.
    private static void OnClicked(UIAltarMenuController menu)
    {
        if (opening)
        {
            return;
        }

        opening = true;

        var altar = Interaction_TempleAltar.Instance;

        // Waits for OnHidden because SetMenuInstance does nothing while the altar is still the
        // current menu. The handler removes itself since OnHidden is never cleared and the menu
        // is reused, which would otherwise open the viewer on every later altar close.
        Action openViewer = null;
        openViewer = () =>
        {
            menu.OnHidden -= openViewer;
            SermonTreeViewer.Open(() => ReopenAltar(altar));
        };
        menu.OnHidden += openViewer;

        MonoSingleton<UIManager>.Instance.ForceBlockMenus = false;

        // Otherwise OnInteract's `if (!Activated)` guard silently drops the reopen
        if (altar != null)
        {
            altar.Activated = false;
        }

        // Hide, not Cancel. Cancel raises DoCancel, which unpauses the sim, resets the camera and
        // releases the followers.
        menu.Hide(false);

        // Deliberately unreverted: every later altar open focuses Player Upgrades, which sits
        // directly above our entry.
        DefaultIndex() = PlayerUpgradesIndex;
    }

    // Reopens one frame later, never inside OnHidden. The tree's OnHideCompleted still kills every
    // tween after it, and UIManager only clears its current menu in its own later hide handler.
    private static void ReopenAltar(Interaction_TempleAltar altar)
    {
        // Released here so every path out clears it, or the entry stays dead for the session.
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
