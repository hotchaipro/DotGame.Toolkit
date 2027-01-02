// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace DotGame.Toolkit.ContentPipeline.BuildTool.Graphics;

/// <summary>
/// An atlas's metadata file (a TextureAtlasContent item's <c>AtlasMetadata</c>, or the
/// <c>atlas.json</c> beside its images): what each sprite says about itself, by its name or a
/// pattern of names.
/// </summary>
/// <remarks>
/// <code>
/// {
///   "sprites": {
///     "*":          { "density": 2 },
///     "panel":      { "borders": 48, "outset": { "left": 6, "top": 0, "right": 6, "bottom": 12 } },
///     "hero_*":     { "pivot": { "x": 0.5, "y": 1 } }
///   }
/// }
/// </code>
/// The sprites are inside <c>sprites</c>, so that settings for the whole atlas can go beside it
/// later: until then, any other key there but <c>$schema</c>, for editors, is an error. A key in
/// it is a sprite's name or a pattern with <c>*</c> (any run of characters) and <c>?</c> (any one),
/// matched without regard to case. Each property is taken from the most specific entry that has it:
/// an exact name, then the pattern with the most characters that aren't wildcards,
/// then the longer pattern, then the later one in the file. An exact name that names no sprite
/// is an error, so a renamed picture doesn't lose its metadata unnoticed.
/// </remarks>
internal sealed class AtlasMetadata
{
    private readonly List<Entry> _entries;

    private AtlasMetadata(
        string path,
        List<Entry> entries)
    {
        this.Path = path;
        this._entries = entries;
    }

    /// <summary>The file it was read from.</summary>
    public string Path { get; }

    /// <summary>Reads a metadata file, failing the build on anything it can't take.</summary>
    public static AtlasMetadata Load(
        string path)
    {
        if (!File.Exists(path))
        {
            throw new ContentBuildException($"Atlas metadata file not found: '{path}'");
        }

        var reader = new Utf8JsonReader(
            File.ReadAllBytes(path),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            if (!reader.Read() || (reader.TokenType != JsonTokenType.StartObject))
            {
                throw new ContentBuildException($"Atlas metadata '{path}' must be an object, with the sprites in \"sprites\".");
            }

            var entries = new List<Entry>();
            bool hasSprites = false;
            while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
            {
                string key = reader.GetString()!;
                reader.Read();
                switch (key)
                {
                    // (For editors, which complete and check the file by it)
                    case "$schema":
                        reader.Skip();
                        break;

                    case "sprites":
                        if (hasSprites)
                        {
                            throw new ContentBuildException($"Atlas metadata '{path}' has \"sprites\" more than once.");
                        }

                        hasSprites = true;
                        ReadSprites(ref reader, path, entries);
                        break;

                    default:
                        throw new ContentBuildException($"Atlas metadata '{path}' has '{key}' at its top level, which takes only \"sprites\" and \"$schema\". If it's a sprite's name or a pattern, move it, with the others, into \"sprites\": {{ \"sprites\": {{ \"{key}\": {{ ... }} }} }}.");
                }
            }

            // (nothing may follow the object: the reader throws on anything but the end)
            reader.Read();
            return new AtlasMetadata(path, entries);
        }
        catch (JsonException exception)
        {
            throw new ContentBuildException($"Atlas metadata '{path}' isn't valid JSON: {exception.Message}");
        }
    }

    /// <summary>What a sprite's metadata comes to, each property from its most specific entry.</summary>
    public SpriteMetadata Resolve(
        string spriteName)
    {
        Entry? density = null, pivot = null, borders = null, outset = null;
        foreach (Entry entry in this._entries)
        {
            if (!entry.Matches(spriteName))
            {
                continue;
            }

            entry.Matched = true;
            if (entry.Density.HasValue && entry.IsMoreSpecificThan(density))
            {
                density = entry;
            }

            if (entry.Pivot.HasValue && entry.IsMoreSpecificThan(pivot))
            {
                pivot = entry;
            }

            if (entry.Borders.HasValue && entry.IsMoreSpecificThan(borders))
            {
                borders = entry;
            }

            if (entry.Outset.HasValue && entry.IsMoreSpecificThan(outset))
            {
                outset = entry;
            }
        }

        return new SpriteMetadata(density?.Density, pivot?.Pivot, borders?.Borders, outset?.Outset);
    }

    /// <summary>Fails the build on an exact name that matched no sprite.</summary>
    public void ThrowIfUnmatchedNames()
    {
        var unmatched = this._entries.Where(e => !e.IsPattern && !e.Matched).Select(e => e.Key).ToList();
        if (unmatched.Count > 0)
        {
            throw new ContentBuildException($"Atlas metadata '{this.Path}' names sprites the atlas doesn't have: {string.Join(", ", unmatched)}");
        }
    }

    // Reads the sprites' entries, the reader on the first token of their object, leaving it on the last
    private static void ReadSprites(
        ref Utf8JsonReader reader,
        string path,
        List<Entry> entries)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new ContentBuildException($"Atlas metadata '{path}': \"sprites\" must be an object of sprite names or patterns.");
        }

        while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
        {
            string key = reader.GetString()!;
            reader.Read();
            entries.Add(ReadEntry(ref reader, path, key, entries.Count));
        }
    }

    // Reads a sprite's entry, the reader on its value's first token, leaving it on the last
    private static Entry ReadEntry(
        ref Utf8JsonReader reader,
        string path,
        string key,
        int order)
    {
        if (key.Length == 0)
        {
            throw new ContentBuildException($"Atlas metadata '{path}' has an empty sprite name.");
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new ContentBuildException($"Atlas metadata '{path}': '{key}' must be an object of properties.");
        }

        var entry = new Entry(key, order);
        string where = $"Atlas metadata '{path}': '{key}'";
        while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
        {
            string name = reader.GetString()!;
            reader.Read();
            switch (name)
            {
                case "density":
                    if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetSingle(out float density) || !float.IsFinite(density) || (density <= 0))
                    {
                        throw new ContentBuildException($"{where} has a density that isn't a positive number.");
                    }

                    entry.Density = density;
                    break;

                case "pivot":
                    entry.Pivot = ReadPivot(ref reader, where);
                    break;

                case "borders":
                    entry.Borders = ReadSides(ref reader, where, "borders");
                    break;

                case "outset":
                    entry.Outset = ReadSides(ref reader, where, "outset");
                    break;

                default:
                    throw new ContentBuildException($"{where} has a property the atlas doesn't know: '{name}' (density, pivot, borders and outset are).");
            }
        }

        return entry;
    }

    // { "x": number, "y": number }, both required and nothing else
    private static (float X, float Y) ReadPivot(
        ref Utf8JsonReader reader,
        string where)
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            float? x = null;
            float? y = null;
            int count = 0;
            while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
            {
                string name = reader.GetString()!;
                reader.Read();
                count++;
                if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetSingle(out float value) || !float.IsFinite(value))
                {
                    break;
                }

                if (name == "x")
                {
                    x = value;
                }
                else if (name == "y")
                {
                    y = value;
                }
                else
                {
                    break;
                }
            }

            if ((reader.TokenType == JsonTokenType.EndObject) && (count == 2) && (x is { } px) && (y is { } py))
            {
                return (px, py);
            }
        }

        throw new ContentBuildException($"{where} has a pivot that isn't {{ \"x\": number, \"y\": number }}.");
    }

    // One whole number for all four sides, or { "left", "top", "right", "bottom" } (a side left
    // out is 0); none negative
    private static (int Left, int Top, int Right, int Bottom) ReadSides(
        ref Utf8JsonReader reader,
        string where,
        string property)
    {
        if ((reader.TokenType == JsonTokenType.Number) && reader.TryGetInt32(out int all) && (all >= 0))
        {
            return (all, all, all, all);
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            int left = 0, top = 0, right = 0, bottom = 0;
            while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
            {
                string name = reader.GetString()!;
                reader.Read();
                if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetInt32(out int pixels) || (pixels < 0))
                {
                    throw new ContentBuildException($"{where} has {property} whose '{name}' isn't a whole number of pixels, 0 or more.");
                }

                switch (name)
                {
                    case "left": left = pixels; break;
                    case "top": top = pixels; break;
                    case "right": right = pixels; break;
                    case "bottom": bottom = pixels; break;
                    default:
                        throw new ContentBuildException($"{where} has {property} with a side the atlas doesn't know: '{name}' (left, top, right and bottom are).");
                }
            }

            return (left, top, right, bottom);
        }

        throw new ContentBuildException($"{where} has {property} that aren't a whole number of pixels or {{ \"left\", \"top\", \"right\", \"bottom\" }}.");
    }

    private sealed class Entry
    {
        private readonly Regex? _pattern;

        public Entry(
            string key,
            int order)
        {
            this.Key = key;
            this.Order = order;
            this.IsPattern = (key.Contains('*') || key.Contains('?'));
            if (this.IsPattern)
            {
                string regex = "^" + Regex.Escape(key).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                this._pattern = new Regex(regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                this.LiteralLength = key.Count(c => (c != '*') && (c != '?'));
            }
            else
            {
                this.LiteralLength = key.Length;
            }
        }

        public string Key { get; }

        public int Order { get; }

        public bool IsPattern { get; }

        public int LiteralLength { get; }

        public bool Matched { get; set; }

        public float? Density { get; set; }

        public (float X, float Y)? Pivot { get; set; }

        public (int Left, int Top, int Right, int Bottom)? Borders { get; set; }

        public (int Left, int Top, int Right, int Bottom)? Outset { get; set; }

        public bool Matches(
            string spriteName) => this.IsPattern
            ? this._pattern!.IsMatch(spriteName)
            : string.Equals(this.Key, spriteName, StringComparison.OrdinalIgnoreCase);

        // An exact name over a pattern, then more literal characters, then a longer pattern, then
        // later in the file
        public bool IsMoreSpecificThan(
            Entry? other)
        {
            if (other is null)
            {
                return true;
            }

            if (this.IsPattern != other.IsPattern)
            {
                return !this.IsPattern;
            }

            if (this.LiteralLength != other.LiteralLength)
            {
                return this.LiteralLength > other.LiteralLength;
            }

            if (this.Key.Length != other.Key.Length)
            {
                return this.Key.Length > other.Key.Length;
            }

            return this.Order > other.Order;
        }
    }
}

/// <summary>What one sprite's metadata comes to; a property not set is <c>null</c>.</summary>
internal readonly record struct SpriteMetadata(
    float? Density,
    (float X, float Y)? Pivot,
    (int Left, int Top, int Right, int Bottom)? Borders,
    (int Left, int Top, int Right, int Bottom)? Outset)
{
    public bool IsEmpty => !this.Density.HasValue && !this.Pivot.HasValue && !this.Borders.HasValue && !this.Outset.HasValue;
}
