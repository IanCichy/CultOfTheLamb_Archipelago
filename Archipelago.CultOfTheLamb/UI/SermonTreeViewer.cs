using System;
using HarmonyLib;
using I2.Loc;
using Lamb.UI;
using src.Extensions;
using TMPro;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.UI;

// Randomizing sermons takes away the only normal way to see this tree. It creates the prefab
// directly instead of calling ShowPlayerUpgradeTree, because on a Seasons save that call sets a
// reveal mode that unlocks an upgrade for free when the menu opens.
internal static class SermonTreeViewer
{
    // The cancel patch compares against this by reference, so it can never touch the game's own.
    internal static UIUpgradePlayerTreeMenuController Viewer { get; private set; }

    // False at the main menu, which is why the IMGUI fallback panel still exists.
    internal static bool IsAvailable =>
        MonoSingleton<UIManager>.Instance != null
        && MonoSingleton<UIManager>.Instance.UpgradePlayerTreeMenuTemplate != null;

    // onClosed also runs when the viewer can't open, so a caller that hid itself still comes back.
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

        // Awake ran inside Instantiate, so set this before anything that can raise a callback.
        Viewer = viewer;

        Neuter(viewer);
        HideTierDividers(viewer);

        // Awake deactivates this so the vanilla flow can't be escaped, but a viewer must be.
        if (viewer.disableBackPrompt != null)
        {
            viewer.disableBackPrompt.SetActive(true);
        }

        // OnShowStarted re-subscribes every node's confirm handler, after the setup above.
        viewer.OnShow += () => Neuter(viewer);

        // OnHidden rather than OnCancel, because the subclass's empty OnCancelButtonInput never
        // sets _didCancel, so OnCancel never fires. Hide always reaches this.
        viewer.OnHidden += () =>
        {
            Viewer = null;
            onClosed?.Invoke();
        };

        // The inherited Show(bool). Never Show(UpgradeSystem.Type). See the class comment.
        viewer.Show(false);

        // A no-op if something else is still the current menu, which is why callers hide first.
        MonoSingleton<UIManager>.Instance.SetMenuInstance(viewer, 0f, false);
    }

    // Required. UIPlayerUpgradeUnlockOverlayController.IsAvailable always returns true, so this
    // tree has no currency gate: holding confirm unlocks any available node for free.
    private static void Neuter(UIUpgradePlayerTreeMenuController viewer)
    {
        foreach (var node in viewer.GetComponentsInChildren<UpgradeTreeNode>(includeInactive: true))
        {
            if (node == null)
            {
                continue;
            }

            // The only route from the node's onClick to DoUnlock. It also covers Button.OnSubmit,
            // which MMButton doesn't route through Confirmable.
            node.OnUpgradeNodeSelected = null;

            // Confirmable, not Interactable. UpgradeMenuCursor only considers interactable nodes
            // and dereferences the nearest unguarded, so a dead tree throws on the first flick.
            if (node.Button != null)
            {
                node.Button.Confirmable = false;
            }
        }
    }


    // The "N / M" tier rules describe spending upgrades to open the next row, which can't happen
    // here. Done on our instance rather than by patching NumRequiredNodesForTier, which also
    // decides node state for the game's own sermon tree.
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
