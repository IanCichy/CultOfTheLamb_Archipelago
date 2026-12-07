using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Archipelago.CultOfTheLamb;

// Assets are embedded resources because r2modman flattens plugin folders, making relative paths
// unreliable. PNG rather than WebP, since Texture2D.LoadImage only decodes PNG and JPG.
internal static class ApAssets
{
    // RootNamespace + folder path + filename
    private const string CardResourceName = "Archipelago.CultOfTheLamb.Assets.APTarotCard.png";
    private const string IconResourceName = "Archipelago.CultOfTheLamb.Assets.ap_icon.png";

    // Failures are memoized as null, so a bad resource name costs one manifest lookup, not one
    // per call.
    private static readonly Dictionary<string, Texture2D> textures = new();

    private static Sprite iconSprite;

    // Per size and pivot, keyed on hundredths of a world unit
    private static readonly Dictionary<string, Sprite> cardSprites = new();

    // The pivot is chosen so the center lands on the original's. A plain centered pivot sinks
    // base-anchored art into the shop counter. Null if the texture couldn't be loaded.
    internal static Sprite TarotCardSprite(Bounds original)
    {
        var texture = CardTexture();
        if (texture == null)
        {
            return null;
        }

        var heightAtFullWidth = original.size.x > 0f
            ? original.size.x * texture.height / texture.width
            : 0f;

        var height = original.size.y > 0f && heightAtFullWidth > 0f
            ? Mathf.Min(original.size.y, heightAtFullWidth)
            : Mathf.Max(original.size.y, heightAtFullWidth);
        if (height <= 0f)
        {
            height = 1f;
        }

        var width = height * texture.width / texture.height;

        // A sprite's local bounds sit centered at size * (0.5 - pivot) from the transform, so
        // this inverts that.
        var pivot = new Vector2(
            0.5f - original.center.x / width,
            0.5f - original.center.y / height);

        return CardSprite(texture, height, pivot);
    }

    private static Sprite CardSprite(Texture2D texture, float worldHeight, Vector2 pivot)
    {
        var key = $"{Mathf.RoundToInt(worldHeight * 100f)}"
            + $"_{Mathf.RoundToInt(pivot.x * 100f)}_{Mathf.RoundToInt(pivot.y * 100f)}";
        if (cardSprites.TryGetValue(key, out var cached) && cached != null)
        {
            return cached;
        }

        var sprite = MakeSprite(texture, pivot, texture.height / worldHeight, $"ArchipelagoTarot_{key}");

        cardSprites[key] = sprite;
        return sprite;
    }

    // For UI Images, where the RectTransform handles size, so it needs no fitting
    internal static Sprite IconSprite()
    {
        if (iconSprite != null)
        {
            return iconSprite;
        }

        var texture = Texture(IconResourceName);
        if (texture == null)
        {
            return null;
        }

        iconSprite = MakeSprite(texture, new Vector2(0.5f, 0.5f), 100f, "ArchipelagoIcon");
        return iconSprite;
    }

    private static Sprite MakeSprite(Texture2D texture, Vector2 pivot, float pixelsPerUnit, string name)
    {
        var sprite = Sprite.Create(
            texture, new Rect(0f, 0f, texture.width, texture.height), pivot, pixelsPerUnit);
        sprite.name = name;
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static Texture2D CardTexture() => Texture(CardResourceName);

    private static Texture2D Texture(string resourceName)
    {
        if (textures.TryGetValue(resourceName, out var cached))
        {
            return cached;
        }

        var texture = LoadTexture(resourceName);
        textures[resourceName] = texture;
        return texture;
    }

    private static Texture2D LoadTexture(string resourceName)
    {
        var bytes = ReadResource(resourceName);
        if (bytes == null)
        {
            return null;
        }

        // LoadImage resizes the texture to the decoded image
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            // Without this Unity destroys it on scene load as scene content. MakeSprite does the same.
            hideFlags = HideFlags.HideAndDontSave,
        };

        if (!texture.LoadImage(bytes))
        {
            Log.LogWarning($"[AP] Could not decode {resourceName} - falling back to vanilla art.");
            Object.Destroy(texture);
            return null;
        }

        Log.LogInfo($"[AP] Loaded {resourceName} ({texture.width}x{texture.height}).");
        return texture;
    }

    private static byte[] ReadResource(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();

        using var stream = assembly.GetManifestResourceStream(name);
        if (stream == null)
        {
            // Almost always a csproj EmbeddedResource mismatch, so list what is embedded
            Log.LogWarning($"[AP] Embedded resource '{name}' not found. Available: "
                + string.Join(", ", assembly.GetManifestResourceNames()));
            return null;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
