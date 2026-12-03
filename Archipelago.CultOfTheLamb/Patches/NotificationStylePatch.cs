using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Makes Archipelago's own popups stay up longer and glow in the mod's colours, so a check reads
// as a multiworld event rather than something the game did. Done in Configure because
// PlayGenericNotification only starts a coroutine: Configure is the first point the popup exists
// with its loc key in scope.
[HarmonyPatch]
internal static class NotificationStylePatch
{
    // Vanilla shows a popup for 3s, too short to read a check name mid-crusade. The game itself
    // overrides it to 10s for Winter flair.
    private const float OnScreenSeconds = 12f;

    // What a message glows when it didn't ask for anything specific: the info colour, since
    // every other colour means a send or an item type.
    private static readonly Color DefaultGlow = ApColors.Info;

    // Popups are pooled, so one we tint is reused for the game's own messages later. Keeping the
    // original colour lets it go back as we found it.
    private static readonly Dictionary<Graphic, Color> originalColours = new();

    // What graphic.color can't do. The flair is an Image on the COTL/FX_ParticleMaster_A_UI
    // material, Image.color multiplies, and that shader's own _Color is a teal with almost no red,
    // so every warm colour came out as nothing. The glow is written into the shader instead.
    private static readonly int ShaderColour = Shader.PropertyToID("_Color");

    // Our copies of the flair material, one per colour, since two popups can be up at once. The
    // prefab's own is shared with the game's other notifications, so it is never written to.
    private static readonly Dictionary<int, Material> glowMaterials = new();

    // Same reason as originalColours: a pooled popup goes back to the game as we found it.
    private static readonly Dictionary<Graphic, Material> originalMaterials = new();

    private static readonly AccessTools.FieldRef<NotificationBase, GameObject> PositiveFlair =
        AccessTools.FieldRefAccess<NotificationBase, GameObject>("_positiveFlair");

    private static bool loggedFlairContents;

    [HarmonyPatch(typeof(NotificationGeneric), nameof(NotificationGeneric.Configure),
        new[] { typeof(string), typeof(NotificationBase.Flair) })]
    [HarmonyPostfix]
    private static void Configure_Postfix(NotificationGeneric __instance, string locKey)
    {
        // Every Archipelago message is registered under this prefix and nothing else uses it,
        // so it's an exact test, and the only one available, since Configure is handed the loc
        // key rather than the display text.
        var mine = locKey != null
            && locKey.StartsWith(ApNotification.TermPrefix, StringComparison.Ordinal);

        // A postfix specifically: NotificationBase.Configure resets _overrideScreenDuration to
        // -1f as its first statement, so setting the override any earlier would be thrown away.
        // Non-AP popups are left on that reset value, which is the vanilla 3s path.
        if (mine)
        {
            __instance.SetOverrideShowDuration(OnScreenSeconds);
        }

        // The colour the message asked for, or the default (Info pink) when it didn't. Carried on
        // a side table keyed by loc key, because Configure is handed the key and nothing else.
        Recolour(__instance, mine ? ApNotification.GlowFor(locKey) ?? DefaultGlow : null,
            mine && ApNotification.IsRainbow(locKey));
    }

    // Recolours the flair behind a Positive popup, or restores the original when glow is null,
    // which is what the caches are for.
    private static void Recolour(NotificationBase notification, Color? glow, bool rainbow = false)
    {
        // First, whichever way this goes. A pooled popup reused for the game's own message must
        // not keep the previous one's rainbow.
        StopRainbow(notification);

        GameObject flair;
        try
        {
            flair = PositiveFlair(notification);
        }
        catch (Exception e)
        {
            // A prefab variant without the field would otherwise throw once per notification.
            Log.LogWarning($"[AP] Couldn't reach the notification's positive flair: {e.Message}");
            return;
        }

        if (flair == null)
        {
            return;
        }

        // Notifications are spawned with SpawnUI into the notification container, so the glow is
        // uGUI (Image, or a TMP label) rather than a SpriteRenderer. Inactive included because
        // Configure toggles the flair on for Positive only, and the ordering isn't guaranteed.
        var graphics = flair.GetComponentsInChildren<Graphic>(includeInactive: true);

        // The one thing the decompile can't tell us is what _positiveFlair actually contains -
        // it's a serialized prefab reference. Logged once so the first run says what we hit
        // rather than leaving it to a second round of guessing.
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

            if (!originalColours.ContainsKey(graphic))
            {
                originalColours[graphic] = graphic.color;
                originalMaterials[graphic] = graphic.material;
            }

            var original = originalMaterials[graphic];
            if (glow == null)
            {
                graphic.material = original;
                graphic.color = originalColours[graphic];
            }
            else if (original != null && original.HasProperty(ShaderColour))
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

    // Seconds for the glow to go once round every hue
    private const float RainbowSeconds = 3f;

    // One material for every rainbow popup. The hue comes from the clock, so two on screen at
    // once are always the same colour anyway.
    private static Material rainbowMaterial;

    // The cycle running on each popup, so a reused one can be stopped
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

    // Unscaled time, since a popup can be up while the game is paused and a frozen glow would
    // look hung. Ends on its own when the popup is hidden and disabled.
    private static IEnumerator Rainbow(Graphic[] graphics)
    {
        while (true)
        {
            var hue = Time.unscaledTime / RainbowSeconds % 1f;
            var colour = Color.HSVToRGB(hue, 0.7f, 0.95f);

            foreach (var graphic in graphics)
            {
                var original = graphic != null && originalMaterials.TryGetValue(graphic, out var m)
                    ? m
                    : null;

                if (original == null || !original.HasProperty(ShaderColour))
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
                rainbowMaterial.SetColor(ShaderColour, colour);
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
            material.SetColor(ShaderColour, glow);
            glowMaterials[key] = material;
        }

        return material;
    }
}
