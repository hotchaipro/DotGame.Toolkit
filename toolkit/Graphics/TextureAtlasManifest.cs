// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using DotGame.Framework;
using DotGame.Toolkit.IO;
using Vector2 = System.Numerics.Vector2;

namespace DotGame.Toolkit.Graphics;

internal sealed class TextureAtlasManifest
{
    /// <summary>
    /// The texture entries declared by the manifest, in file order. Each entry
    /// references a base texture by name and owns the regions packed into it.
    /// </summary>
    public List<TextureAtlasTextureEntry> Textures { get; } = new();

    internal static async Task<TextureAtlasManifest> ReadAsync(
        Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var data = await stream.ReadAllBytesAsync().ConfigureAwait(false);
        var reader = new Utf8JsonReader(data.Span);

        var manifest = new TextureAtlasManifest();

        // Expect start object
        ReadToken(ref reader, JsonTokenType.StartObject);

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var propertyName = reader.GetString();

            if (string.Equals(propertyName, "textures", StringComparison.OrdinalIgnoreCase))
            {
                ReadTextures(ref reader, manifest.Textures);
            }
            else
            {
                // Skip unknown property value
                reader.Read();
                reader.Skip();
            }
        }

        return manifest;
    }

    // Schema: "textures" is an array of texture entries. Each entry carries a
    // "name" referencing a base texture and a "regions" dictionary of sprites
    // packed into it. Additional per-texture metadata can be added as purely
    // additive fields without breaking the schema.
    private static void ReadTextures(
        ref Utf8JsonReader reader,
        List<TextureAtlasTextureEntry> textures)
    {
        ReadToken(ref reader, JsonTokenType.StartArray);

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException(
                    $"Expected {JsonTokenType.StartObject} but found {reader.TokenType}.");
            }

            textures.Add(ReadTextureEntry(ref reader));
        }
    }

    private static TextureAtlasTextureEntry ReadTextureEntry(
        ref Utf8JsonReader reader)
    {
        string? name = null;
        var regions = new Dictionary<string, TextureAtlasRegion>(StringComparer.OrdinalIgnoreCase);

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var propertyName = reader.GetString();

            if (string.Equals(propertyName, "name", StringComparison.OrdinalIgnoreCase))
            {
                reader.Read();
                name = reader.GetString();
            }
            else if (string.Equals(propertyName, "regions", StringComparison.OrdinalIgnoreCase))
            {
                ReadRegions(ref reader, regions);
            }
            else
            {
                // Skip unknown property value (forward-compat for future fields).
                reader.Read();
                reader.Skip();
            }
        }

        if (string.IsNullOrEmpty(name))
        {
            throw new JsonException("Texture entry is missing required 'name' property.");
        }

        return new TextureAtlasTextureEntry(name, regions);
    }

    private static void ReadRegions(
        ref Utf8JsonReader reader,
        Dictionary<string, TextureAtlasRegion> regions)
    {
        ReadToken(ref reader, JsonTokenType.StartObject);

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString()
                ?? throw new JsonException("Expected region name.");

            var region = ReadRegion(ref reader);
            regions.Add(name, region);
        }
    }

    // Schema of a region:
    //   frame:   { x, y, w, h }   trimmed pixels in atlas-page coordinates
    //   source:  { x, y, w, h }   untrimmed sprite bounds in the *same*
    //                             atlas-page coordinate space; omitted when
    //                             equal to frame (i.e. not trimmed)
    //   borders: { left, top, right, bottom }   optional: a nine-patch's
    //                             borders, the parts that don't stretch, in
    //                             the untrimmed sprite's pixels
    //   outset:  { left, top, right, bottom }   optional: how far the
    //                             untrimmed sprite reaches past its layout
    //                             bounds (a baked-in drop shadow, say)
    //   pivot:   { x, y }         optional: its pivot, as shares of its
    //                             untrimmed size from its top-left corner
    //   density: number           optional: how many of its pixels make a
    //                             unit (1 if omitted)
    private static TextureAtlasRegion ReadRegion(
        ref Utf8JsonReader reader)
    {
        int frameX = 0;
        int frameY = 0;
        int frameWidth = 0;
        int frameHeight = 0;

        bool haveSource = false;
        int sourceX = 0;
        int sourceY = 0;
        int sourceWidth = 0;
        int sourceHeight = 0;

        ThicknessInt? borders = null;
        ThicknessInt? outset = null;
        Vector2? pivot = null;
        float density = 1f;

        ReadToken(ref reader, JsonTokenType.StartObject);

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var propertyName = reader.GetString();

            reader.Read();

            if (string.Equals(propertyName, "frame", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.StartObject)
            {
                ReadXYWHObject(ref reader, out frameX, out frameY, out frameWidth, out frameHeight);
            }
            else if (string.Equals(propertyName, "source", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.StartObject)
            {
                ReadXYWHObject(ref reader, out sourceX, out sourceY, out sourceWidth, out sourceHeight);
                haveSource = true;
            }
            else if (string.Equals(propertyName, "borders", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.StartObject)
            {
                borders = ReadSides(ref reader, "borders");
            }
            else if (string.Equals(propertyName, "outset", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.StartObject)
            {
                outset = ReadSides(ref reader, "outset");
            }
            else if (string.Equals(propertyName, "pivot", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.StartObject)
            {
                pivot = ReadXYObject(ref reader);
            }
            else if (string.Equals(propertyName, "density", StringComparison.OrdinalIgnoreCase)
                && reader.TokenType == JsonTokenType.Number)
            {
                density = reader.GetSingle();
                if (!float.IsFinite(density) || (density <= 0))
                {
                    throw new JsonException("Region 'density' must be a positive number.");
                }
            }
            else
            {
                reader.Skip();
            }
        }

        // When 'source' is omitted the sprite was not trimmed and
        // source == frame.
        if (!haveSource)
        {
            sourceX = frameX;
            sourceY = frameY;
            sourceWidth = frameWidth;
            sourceHeight = frameHeight;
        }

        // Borders and an outset must leave the sprite some size between them
        if (borders is { } b && ((b.Horizontal > sourceWidth) || (b.Vertical > sourceHeight)))
        {
            throw new JsonException("Region 'borders' must fit within the sprite.");
        }

        if (outset is { } o && ((o.Horizontal >= sourceWidth) || (o.Vertical >= sourceHeight)))
        {
            throw new JsonException("Region 'outset' must leave the sprite a positive layout size.");
        }

        return new TextureAtlasRegion(
            new RectangleInt(frameX, frameY, frameWidth, frameHeight),
            new RectangleInt(sourceX, sourceY, sourceWidth, sourceHeight),
            borders,
            outset,
            density,
            pivot);
    }

    // Reads a { left, top, right, bottom } object of whole, non-negative pixels (a side left out is
    // 0) into a thickness.
    private static ThicknessInt ReadSides(
        ref Utf8JsonReader reader,
        string property)
    {
        int left = 0;
        int top = 0;
        int right = 0;
        int bottom = 0;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();
            int value = reader.GetInt32();
            if (value < 0)
            {
                throw new JsonException($"Region '{property}' must not be negative.");
            }

            if (string.Equals(name, "left", StringComparison.OrdinalIgnoreCase))
            {
                left = value;
            }
            else if (string.Equals(name, "top", StringComparison.OrdinalIgnoreCase))
            {
                top = value;
            }
            else if (string.Equals(name, "right", StringComparison.OrdinalIgnoreCase))
            {
                right = value;
            }
            else if (string.Equals(name, "bottom", StringComparison.OrdinalIgnoreCase))
            {
                bottom = value;
            }
        }

        return new ThicknessInt(left, top, right, bottom);
    }

    // Reads an { x, y } object of numbers into a vector.
    private static Vector2 ReadXYObject(
        ref Utf8JsonReader reader)
    {
        float x = 0;
        float y = 0;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();

            if (string.Equals(name, "x", StringComparison.OrdinalIgnoreCase))
            {
                x = reader.GetSingle();
            }
            else if (string.Equals(name, "y", StringComparison.OrdinalIgnoreCase))
            {
                y = reader.GetSingle();
            }
            else
            {
                reader.Skip();
            }
        }

        return new Vector2(x, y);
    }

    // Reads a TexturePacker { x, y, w, h } object into four integers.
    private static void ReadXYWHObject(
        ref Utf8JsonReader reader,
        out int x,
        out int y,
        out int w,
        out int h)
    {
        x = 0;
        y = 0;
        w = 0;
        h = 0;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();

            if (string.Equals(name, "x", StringComparison.OrdinalIgnoreCase))
            {
                x = reader.GetInt32();
            }
            else if (string.Equals(name, "y", StringComparison.OrdinalIgnoreCase))
            {
                y = reader.GetInt32();
            }
            else if (string.Equals(name, "w", StringComparison.OrdinalIgnoreCase))
            {
                w = reader.GetInt32();
            }
            else if (string.Equals(name, "h", StringComparison.OrdinalIgnoreCase))
            {
                h = reader.GetInt32();
            }
            else
            {
                reader.Skip();
            }
        }
    }

    private static void ReadToken(
        ref Utf8JsonReader reader,
        JsonTokenType expectedToken)
    {
        if (!reader.Read() || reader.TokenType != expectedToken)
        {
            throw new JsonException(
                $"Expected {expectedToken} but found {reader.TokenType}.");
        }
    }

    internal readonly struct TextureAtlasRegion(
        RectangleInt frame,
        RectangleInt source,
        ThicknessInt? borders,
        ThicknessInt? outset,
        float density,
        Vector2? pivot)
    {
        /// <summary>
        /// The trimmed pixels in atlas-page coordinates
        /// (TexturePacker's <c>frame</c>).
        /// </summary>
        public RectangleInt Frame { get; } = frame;

        /// <summary>
        /// The untrimmed (logical) sprite bounds, in the same atlas-page
        /// coordinate space as <see cref="Frame"/>. Equals <see cref="Frame"/>
        /// for non-trimmed regions; otherwise <see cref="Frame"/> sits
        /// strictly inside it.
        /// </summary>
        public RectangleInt Source { get; } = source;

        /// <summary>
        /// A nine-patch's borders in untrimmed-sprite pixels (the manifest's <c>borders</c>), or
        /// <c>null</c> when the region isn't one.
        /// </summary>
        public ThicknessInt? Borders { get; } = borders;

        /// <summary>
        /// The outset in untrimmed-sprite pixels (the manifest's <c>outset</c>), or <c>null</c>.
        /// </summary>
        public ThicknessInt? Outset { get; } = outset;

        /// <summary>How many of the region's pixels make a unit (the manifest's <c>density</c>).</summary>
        public float Density { get; } = density;

        /// <summary>The region's pivot (the manifest's <c>pivot</c>), or <c>null</c>.</summary>
        public Vector2? Pivot { get; } = pivot;

        public bool IsTrimmed => this.Source != this.Frame;
    }

    internal sealed class TextureAtlasTextureEntry
    {
        public TextureAtlasTextureEntry(
            string name,
            Dictionary<string, TextureAtlasRegion> regions)
        {
            this.Name = name;
            this.Regions = regions;
        }

        /// <summary>
        /// Content name of the base texture that backs this entry. Resolved by
        /// the loader relative to the manifest's content directory.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Regions packed into this base texture, keyed by sprite name.
        /// </summary>
        public Dictionary<string, TextureAtlasRegion> Regions { get; }
    }
}
