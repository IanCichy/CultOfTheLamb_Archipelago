using System;
using UnityEngine;

using UnityEngine.UI;

namespace Archipelago.CultOfTheLamb.UI;

// Not clickable, since anything catching clicks over the play area could eat attacks. Its own
// canvas doesn't hide with the HUD, so visibility is copied from HUD_Manager.Hidden.
internal class ArchipelagoHudIndicator : MonoBehaviour
{
    internal static Func<bool> IsConnected;

    private const string ObjectName = "ArchipelagoStatusIcon";

    // Canvas units, tucked above and left of the faith ring. y is negative because the anchor is
    // the top edge.
    private static readonly Vector2 Inset = new(34f, -34f);
    private static readonly Vector2 Size = new(44f, 44f);

    private static readonly Color ConnectedTint = Color.white;
    private static readonly Color DisconnectedTint = new(1f, 1f, 1f, 0.3f);

    // The HUD sits at 0 and the pause menu far higher, so this clears the HUD without fighting
    // the pause menu.
    private const int SortingOrder = 100;

    private static GameObject root;

    private Image image;

    // Polled every frame rather than hooked to a HUD method, because the HUD is rebuilt per scene.
    internal static void EnsureExists()
    {
        if (root != null)
        {
            return;
        }

        var icon = ApAssets.IconSprite();
        if (icon == null)
        {
            return;
        }

        // No GraphicRaycaster, so this canvas can't intercept a click even in principle.
        root = new GameObject("ArchipelagoHud", typeof(Canvas));
        UnityEngine.Object.DontDestroyOnLoad(root);

        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        var go = new GameObject(ObjectName, typeof(RectTransform));
        go.transform.SetParent(root.transform, worldPositionStays: false);

        var rect = (RectTransform)go.transform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = Size;
        rect.anchoredPosition = Inset;

        var image = go.AddComponent<Image>();
        image.sprite = icon;
        image.preserveAspect = true;
        image.raycastTarget = false;

        go.AddComponent<ArchipelagoHudIndicator>().image = image;

        Log.LogInfo("[AP] Added the connection indicator to the screen.");
    }

    private void Update()
    {
        if (image == null)
        {
            return;
        }

        image.color = IsConnected != null && IsConnected() ? ConnectedTint : DisconnectedTint;

        var hud = HUD_Manager.Instance;
        var visible = hud == null || !hud.Hidden;
        if (image.enabled != visible)
        {
            image.enabled = visible;
        }
    }
}
