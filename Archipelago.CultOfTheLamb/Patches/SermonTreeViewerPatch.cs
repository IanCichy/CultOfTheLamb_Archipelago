using Archipelago.CultOfTheLamb.UI;
using HarmonyLib;
using Lamb.UI;
using TMPro;

namespace Archipelago.CultOfTheLamb.Patches;

// Lets the player close the sermon tree when SermonTreeViewer opened it, or on an AP save with
// nothing left to buy. The game blocks cancel here because its normal uses hand out a reward.
// Matching our exact menu object rather than a flag means a flag left on by an error can't
// reopen that hole.
[HarmonyPatch(typeof(UIUpgradePlayerTreeMenuController))]
internal static class SermonTreeViewerPatch
{
    [HarmonyPatch(nameof(UIUpgradePlayerTreeMenuController.OnCancelButtonInput))]
    [HarmonyPrefix]
    private static bool OnCancelButtonInput_Prefix(UIUpgradePlayerTreeMenuController __instance)
    {
        if (!ReferenceEquals(__instance, SermonTreeViewer.Viewer) && !NothingToBuy(__instance))
        {
            return true;
        }

        // The same guards the base class uses. Cancelling mid-fade would call Hide before the show
        // coroutine finishes and leave the menu up with navigation still locked.
        if (__instance.IsShowing || __instance.IsHiding)
        {
            return false;
        }

        if (__instance.CanvasGroup == null || !__instance.CanvasGroup.interactable)
        {
            return false;
        }

        if (!ReferenceEquals(__instance, SermonTreeViewer.Viewer))
        {
            Log.LogInfo("[AP] Closed the sermon upgrade tree: nothing in it is left to buy.");
        }

        __instance.Hide(false);
        return false;
    }

    // A real sermon reward on an AP save whose tree has no node left to buy. Items can own every
    // upgrade early, and a sermon given while disconnected still opens the vanilla menu, which has
    // no other exit. Closing it with no pick still counts the level, so its check sends on reconnect.
    private static bool NothingToBuy(UIUpgradePlayerTreeMenuController menu)
    {
        try
        {
            if (!OnboardingCompatibilityPatches.IsArchipelagoSave)
            {
                return false;
            }

            foreach (var node in menu.GetComponentsInChildren<UpgradeTreeNode>(includeInactive: true))
            {
                if (node != null && node.State == UpgradeTreeNode.NodeState.Available)
                {
                    return false;
                }
            }

            return true;
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check the sermon tree for something to buy: {e.Message}");
            return false;
        }
    }

    private static readonly AccessTools.FieldRef<UpgradeTreeNodeInfoCard, TextMeshProUGUI> CardName =
        AccessTools.FieldRefAccess<UpgradeTreeNodeInfoCard, TextMeshProUGUI>("_nodeNameText");

    // Adds the upgrade's description under its name on the selected node
    //
    // The info card is the label you actually see. UpgradeTreeNode has its own _title, but that
    // isn't what's drawn here.
    //
    // A postfix, because Configure rewrites the text on every selection. The game normally shows
    // the description in the hold-to-confirm popup, which a read-only viewer never opens
    [HarmonyPatch(typeof(UpgradeTreeNodeInfoCard), nameof(UpgradeTreeNodeInfoCard.Configure))]
    [HarmonyPostfix]
    private static void InfoCard_Configure_Postfix(UpgradeTreeNodeInfoCard __instance, UpgradeTreeNode node)
    {
        // Only our viewer's card. The same component serves the Divine Inspiration and Woolhaven
        // trees, which are the game's own and should read as the game wrote them.
        if (SermonTreeViewer.Viewer == null || node == null)
        {
            return;
        }

        if (__instance.GetComponentInParent<UIUpgradePlayerTreeMenuController>() != SermonTreeViewer.Viewer)
        {
            return;
        }

        var label = CardName(__instance);
        if (label == null)
        {
            return;
        }

        string description;
        try
        {
            description = UpgradeSystem.GetLocalizedDescription(node.Upgrade);
        }
        catch (System.Exception)
        {
            // I2 throws for a term it doesn't have. The name alone is still correct.
            return;
        }

        if (string.IsNullOrEmpty(description))
        {
            return;
        }

        // The card is authored for a single short name, so a description needs somewhere to go.
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Overflow;

        label.text = $"{label.text}\n<size=75%>{description}</size>";
    }
}
