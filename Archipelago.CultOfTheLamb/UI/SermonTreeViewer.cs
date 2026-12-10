using System;
using HarmonyLib;
using I2.Loc;
using Lamb.UI;
using src.Extensions;
using TMPro;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.UI;

// Opens the sermon tree view-only, for seeds that randomize sermons.
// Instantiates the prefab, not ShowPlayerUpgradeTree (UIManager (:1782)).
// On a Seasons save that call sets a reveal mode that unlocks an upgrade for free.
internal static class SermonTreeViewer
{
    // The open viewer. The patches match it by reference and leave the game's own tree alone.
    internal static UIUpgradePlayerTreeMenuController Viewer { get; private set; }

    // False when UIManager or its tree prefab isn't loaded, like at the main menu.
    internal static bool IsAvailable =>
        MonoSingleton<UIManager>.Instance != null
        && MonoSingleton<UIManager>.Instance.UpgradePlayerTreeMenuTemplate != null;

    // onClosed also runs when the viewer fails to open. A caller that hid itself comes back.
    internal static void Open(Action onClosed)
    {
        if (Viewer != null)
        {
            Log.LogWarning("[AP] The sermon tree viewer is already open.");

            onClosed?.Invoke();
            return;
        }

        if (!IsAvailable)
        {
            Log.LogWarning("[AP] The sermon tree prefab isn't loaded - can't open the viewer here.");
            UIManager.PlayAudio("event:/ui/negative_feedback");
            onClosed?.Invoke();
            return;
        }

        UIUpgradePlayerTreeMenuController viewer;
        try
        {
            viewer = MonoSingleton<UIManager>.Instance.UpgradePlayerTreeMenuTemplate
                .Instantiate<UIUpgradePlayerTreeMenuController>();
        }
        catch (Exception e)
        {
            Log.LogError($"[AP] Could not open the sermon tree viewer: {e}");
            onClosed?.Invoke();
            return;
        }

        // Awake ran inside Instantiate. Set this before anything that can raise a callback.
        Viewer = viewer;

        Neuter(viewer);
        HideTierDividers(viewer);

        // Awake hides the back prompt (UIUpgradePlayerTreeMenuController (:101)).
        // The viewer needs it.
        if (viewer.disableBackPrompt != null)
        {
            viewer.disableBackPrompt.SetActive(true);
        }

        // Again on show. OnShowStarted re-subscribes every node's confirm handler.
        viewer.OnShow += () => Neuter(viewer);

        // OnHidden, not OnCancel. The empty OnCancelButtonInput (:93) never sets _didCancel.
        viewer.OnHidden += () =>
        {
            Viewer = null;
            onClosed?.Invoke();
        };

        // The inherited Show(bool), never Show(UpgradeSystem.Type). See the class comment.
        viewer.Show(false);

        // A no-op while another menu is current. Callers hide first.
        MonoSingleton<UIManager>.Instance.SetMenuInstance(viewer, 0f, false);
    }

    // Makes every node unbuyable.
    // The tree has no currency gate.
    // UIPlayerUpgradeUnlockOverlayController.IsAvailable always returns true.
    private static void Neuter(UIUpgradePlayerTreeMenuController viewer)
    {
        foreach (var node in viewer.GetComponentsInChildren<UpgradeTreeNode>(includeInactive: true))
        {
            if (node == null)
            {
                continue;
            }

            // The only route from the node's onClick to DoUnlock.
            // Also covers Button.OnSubmit, which MMButton doesn't route through Confirmable.
            node.OnUpgradeNodeSelected = null;

            // Confirmable, not Interactable. UpgradeMenuCursor only considers interactable nodes,
            // and with none it throws on the first flick.
            if (node.Button != null)
            {
                node.Button.Confirmable = false;
            }
        }
    }


    // Hides the "N / M" tier dividers. Nothing can be bought here to open the next row.
    // Done on this instance, not by patching NumRequiredNodesForTier.
    // The game's own sermon tree uses that too.
    private static void HideTierDividers(UIUpgradePlayerTreeMenuController viewer)
    {
        foreach (var divider in viewer.GetComponentsInChildren<TierLockIcon>(includeInactive: true))
        {
            if (divider != null)
            {
                divider.gameObject.SetActive(false);
            }
        }
    }
}
