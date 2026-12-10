using System;
using UnityEngine;

using UnityEngine.UI;

namespace Archipelago.CultOfTheLamb.UI;

// The Archipelago icon on the HUD: full color while connected, faded while not.
// Hides with the HUD by copying HUD_Manager.Hidden. Never catches clicks.
internal class ArchipelagoHudIndicator : MonoBehaviour
{
    internal static Func<bool> IsConnected;

    private const string ObjectName = "ArchipelagoStatusIcon";

    // Canvas units from the top-left corner, above and left of the faith ring.
    private static readonly Vector2 Inset = new(34f, -34f);
    private static readonly Vector2 Size = new(44f, 44f);

    private static readonly Color ConnectedTint = Color.white;
    private static readonly Color DisconnectedTint = new(1f, 1f, 1f, 0.3f);

    // Above the HUD (0) and below the pause menu.
    private const int SortingOrder = 100;

    private static GameObject root;

    private Image image;

    // Polled every frame. The HUD is rebuilt per scene.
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

        // No GraphicRaycaster. A click caught over the play area could eat an attack.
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
