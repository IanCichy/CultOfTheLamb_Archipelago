using Archipelago.CultOfTheLamb.UI;
using HarmonyLib;
using Lamb.UI;
using TMPro;

namespace Archipelago.CultOfTheLamb.Patches;

// Lets the player close the sermon tree when SermonTreeViewer opened it, or on an AP save with
// nothing left to buy. The game blocks cancel because its normal uses hand out a reward. Matching
// our exact menu object means a flag stuck on by an error can't reopen that hole.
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

        // The base class's guards. Canceling mid-fade would call Hide before the show coroutine
        // ends and leave navigation locked.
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

    // Items can own every upgrade early, and a sermon given while disconnected still opens the
    // vanilla menu, which has no other exit. Closing it with no pick still counts the level.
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

    // A postfix, because Configure rewrites the info card on every selection. The game shows the
    // description in the hold-to-confirm popup, which a read-only viewer never opens.
    [HarmonyPatch(typeof(UpgradeTreeNodeInfoCard), nameof(UpgradeTreeNodeInfoCard.Configure))]
    [HarmonyPostfix]
    private static void InfoCard_Configure_Postfix(UpgradeTreeNodeInfoCard __instance, UpgradeTreeNode node)
    {
        // Only our viewer's card. The Divine Inspiration and Woolhaven trees should read as vanilla.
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

        // The card is authored for one short name, so the description needs room.
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Overflow;

        label.text = $"{label.text}\n<size=75%>{description}</size>";
    }
}
