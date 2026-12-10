using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Makes AP popups stay up longer and glow in the mod's colors.
// Patches NotificationGeneric.Configure, the first point the popup exists with its loc key.
[HarmonyPatch]
internal static class NotificationStylePatch
{
    // Vanilla's 3s is too short to read a check name mid-crusade. The game uses 10s for Winter flair.
    private const float OnScreenSeconds = 12f;

    // The info color. Every other color means a send or an item type.
    private static readonly Color DefaultGlow = ApColors.Info;

    // Each graphic's original color. Popups are pooled and restored before reuse.
    private static readonly Dictionary<Graphic, Color> originalColors = new();

    // The glow goes into the flair shader's _Color (COTL/FX_ParticleMaster_A_UI).
    // Image.color multiplies with that teal. It has almost no red, and warm colors vanish.
    private static readonly int ShaderColor = Shader.PropertyToID("_Color");

    // One material copy per glow color. Two popups can be up at once.
    // The prefab's own material is shared with the game's other notifications and is never written to.
    private static readonly Dictionary<int, Material> glowMaterials = new();

    private static readonly Dictionary<Graphic, Material> originalMaterials = new();

    private static readonly AccessTools.FieldRef<NotificationBase, GameObject> PositiveFlair =
        AccessTools.FieldRefAccess<NotificationBase, GameObject>("_positiveFlair");

    private static bool loggedFlairContents;

    [HarmonyPatch(typeof(NotificationGeneric), nameof(NotificationGeneric.Configure),
        new[] { typeof(string), typeof(NotificationBase.Flair) })]
    [HarmonyPostfix]
    private static void Configure_Postfix(NotificationGeneric __instance, string locKey)
    {
        // Only AP messages use this prefix. Configure gets the loc key, not the text.
        var mine = locKey != null
            && locKey.StartsWith(ApNotification.TermPrefix, StringComparison.Ordinal);

        // A postfix: Configure resets _overrideScreenDuration to -1f (NotificationBase :24).
        // Non-AP popups keep -1f, the vanilla 3s.
        if (mine)
        {
            __instance.SetOverrideShowDuration(OnScreenSeconds);
        }

        // ApNotification keeps the glow by loc key. Configure gets nothing else.
        Recolor(__instance, mine ? ApNotification.GlowFor(locKey) ?? DefaultGlow : null,
            mine && ApNotification.IsRainbow(locKey));
    }

    // Tints the popup's positive flair. A null glow restores the original.
    private static void Recolor(NotificationBase notification, Color? glow, bool rainbow = false)
    {
        // First: a pooled popup reused for a game message drops the old rainbow.
        StopRainbow(notification);

        GameObject flair;
        try
        {
            flair = PositiveFlair(notification);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't reach the notification's positive flair: {e.Message}");
            return;
        }

        if (flair == null)
        {
            return;
        }

        // Notifications are uGUI (SpawnUI), not SpriteRenderers.
        // Includes inactive: Configure only turns the flair on for Positive.
        var graphics = flair.GetComponentsInChildren<Graphic>(includeInactive: true);

        // Logs once what _positiveFlair holds. It's a prefab reference the decompile can't show.
        if (glow != null && !loggedFlairContents)
        {
            loggedFlairContents = true;
            Log.LogInfo($"[AP] Notification positive flair '{flair.name}' has {graphics.Length} "
                + "graphic(s): "
                + string.Join(", ", Array.ConvertAll(graphics, g => $"{g.name}:{g.GetType().Name}")));
        }

        foreach (var graphic in graphics)
        {
            if (graphic == null)
            {
                continue;
            }

            if (!originalColors.ContainsKey(graphic))
            {
                originalColors[graphic] = graphic.color;
                originalMaterials[graphic] = graphic.material;
            }

            var original = originalMaterials[graphic];
            if (glow == null)
            {
                graphic.material = original;
                graphic.color = originalColors[graphic];
            }
            else if (original != null && original.HasProperty(ShaderColor))
            {
                graphic.material = GlowMaterial(original, glow.Value);
                graphic.color = Color.white;
            }
            else
            {
                graphic.color = glow.Value;
            }
        }

        if (rainbow && glow != null)
        {
            rainbows[notification] = notification.StartCoroutine(Rainbow(graphics));
        }
    }

    private const float RainbowSeconds = 3f;

    // One shared material. The hue comes from the clock and every rainbow popup matches.
    private static Material rainbowMaterial;

    // The cycle running on each popup. Stopped when the popup is reused
    private static readonly Dictionary<NotificationBase, Coroutine> rainbows = new();

    private static void StopRainbow(NotificationBase notification)
    {
        if (rainbows.TryGetValue(notification, out var running))
        {
            rainbows.Remove(notification);
            if (running != null)
            {
                notification.StopCoroutine(running);
            }
        }
    }

    // Unscaled time, a popup can be up while paused. Ends when the popup is disabled.
    private static IEnumerator Rainbow(Graphic[] graphics)
    {
        while (true)
        {
            var hue = Time.unscaledTime / RainbowSeconds % 1f;
            var color = Color.HSVToRGB(hue, 0.7f, 0.95f);

            foreach (var graphic in graphics)
            {
                var original = graphic != null && originalMaterials.TryGetValue(graphic, out var m)
                    ? m
                    : null;

                if (original == null || !original.HasProperty(ShaderColor))
                {
                    continue;
                }

                if (rainbowMaterial == null)
                {
                    rainbowMaterial = new Material(original) { name = "ArchipelagoRainbow" };
                }

                graphic.material = rainbowMaterial;
                graphic.color = Color.white;
            }

            if (rainbowMaterial != null)
            {
                rainbowMaterial.SetColor(ShaderColor, color);
            }

            yield return null;
        }
    }

    private static Material GlowMaterial(Material source, Color glow)
    {
        var c = (Color32)glow;
        var key = (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a;

        if (!glowMaterials.TryGetValue(key, out var material) || material == null)
        {
            material = new Material(source) { name = $"ArchipelagoGlow {key:X8}" };
            material.SetColor(ShaderColor, glow);
            glowMaterials[key] = material;
        }

        return material;
    }
}
