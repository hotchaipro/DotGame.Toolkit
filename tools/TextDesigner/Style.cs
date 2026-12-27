// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DotGame.Framework;
using DotGame.Toolkit.Fonts;

namespace DotGame.TextDesigner;

/// <summary>A color as a designer gives one: red, green and blue, and an opacity, not premultiplied.</summary>
internal readonly record struct StyleColor(
    uint Rgb,
    float Alpha = 1)
{
    public static StyleColor White => new(0xFFFFFF);

    public static StyleColor Black => new(0x000000);

    public Color ToColor() => Color.FromRgb(this.Rgb, this.Alpha);

    public byte R => (byte)(this.Rgb >> 16);

    public byte G => (byte)(this.Rgb >> 8);

    public byte B => (byte)this.Rgb;

    public static StyleColor FromBytes(int r, int g, int b, float alpha = 1)
        => new((uint)((Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255)), Math.Clamp(alpha, 0, 1));

    /// <summary>#rrggbb, or #rrggbbaa when it isn't opaque.</summary>
    public string ToHex()
    {
        string hex = "#" + this.Rgb.ToString("x6", CultureInfo.InvariantCulture);
        return this.Alpha >= 1 ? hex : hex + ((int)MathF.Round(this.Alpha * 255)).ToString("x2", CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string text, out StyleColor color)
    {
        color = default;
        string s = text.Trim().TrimStart('#');
        if (s.Length == 3)
        {
            s = string.Concat(s[0], s[0], s[1], s[1], s[2], s[2]);
        }

        if (((s.Length != 6) && (s.Length != 8)) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
        {
            return false;
        }

        color = s.Length == 6 ? new StyleColor(value) : new StyleColor(value >> 8, (value & 0xFF) / 255f);
        return true;
    }
}

/// <summary>One underlay, with what the designer adds to it: a name, and whether it's shown.</summary>
internal sealed class Layer
{
    public string Name = "Outline";
    public bool Hidden;
    public StyleColor Color = StyleColor.Black;
    public bool HasGradient;
    public StyleColor GradientTop = StyleColor.Black;
    public StyleColor GradientBottom = StyleColor.Black;
    public float Width = 2;
    public float OffsetX;
    public float OffsetY;
    public float Softness;
    public TextCorners Corners = TextCorners.Round;
    public float MiterLimit = 4;

    public Layer Clone() => (Layer)this.MemberwiseClone();
}

/// <summary>
/// A text style as the designer edits it: the font it's built from, the face, the underlays, how the text
/// is drawn and laid out, and the preview's pictures. Distances are in pixels of the font's native size, as
/// the toolkit takes them.
/// </summary>
internal sealed class Style
{
    // The font
    public string FontPath = "";
    public GlyphFormat FontFormat = GlyphFormat.Mtsdf;
    public float FontSize = 48;
    public float FontPxRange = 24;

    // The text
    public string Text = "Sample Text";
    public float MaxWidth;
    public TextAlignment Alignment = TextAlignment.Center;
    public float LineSpacing = 1;
    public float FitWidth;

    // The drawing
    public StyleColor Color = StyleColor.White;
    public float Opacity = 1;
    public float ScaleX = 1;
    public float ScaleY = 1;
    public float Rotation;
    public float Tracking;
    public float ArchRadius;

    // The face
    public bool HasGradient;
    public StyleColor GradientTop = StyleColor.White;
    public StyleColor GradientBottom = StyleColor.White;
    public float Embolden;
    public float Softness;
    public bool HasSheen;
    public StyleColor SheenColor = StyleColor.White;
    public float SheenPosition = 40;
    public float SheenWidth = 30;
    public float SheenAngle = 30;
    public float SheenStrength = 0.6f;
    public float SheenSoftness = 1;

    // The underlays, nearest the face first
    public List<Layer> Layers = new();

    // The preview
    public string BackgroundPath = "";
    public StyleColor BackgroundColor = new(0x3a4250);
    public string ReferencePath = "";
    public bool ReferenceOver;
    public float ReferenceOpacity = 0.5f;
    public float Zoom = 1;
    public float TextX;
    public float TextY;

    // The code: distances given at this design size, each written through this format
    public float DesignSize;
    public string DistanceFormat = "{0}f";

    public float DesignScale => (this.DesignSize > 0) ? this.DesignSize / this.FontSize : 1;

    public Style Clone()
    {
        var copy = (Style)this.MemberwiseClone();
        copy.Layers = this.Layers.ConvertAll(l => l.Clone());
        return copy;
    }

    /// <summary>The style's effects, as the toolkit draws them.</summary>
    public TextEffects ToEffects()
    {
        var underlays = new List<TextUnderlay>();
        foreach (var layer in this.Layers)
        {
            if (layer.Hidden)
            {
                continue;
            }

            underlays.Add(new TextUnderlay(layer.Color.ToColor(), layer.Width)
            {
                Offset = new System.Numerics.Vector2(layer.OffsetX, layer.OffsetY),
                Softness = layer.Softness,
                Corners = layer.Corners,
                MiterLimit = layer.MiterLimit,
                Gradient = layer.HasGradient ? new TextGradient(layer.GradientTop.ToColor(), layer.GradientBottom.ToColor()) : null,
            });
        }

        return new TextEffects
        {
            Underlays = underlays,
            Gradient = this.HasGradient ? new TextGradient(this.GradientTop.ToColor(), this.GradientBottom.ToColor()) : null,
            Sheen = this.HasSheen
                ? new TextSheen(this.SheenColor.ToColor(), this.SheenPosition, this.SheenWidth, Angle.FromDegrees(this.SheenAngle), this.SheenStrength, this.SheenSoftness)
                : null,
            Embolden = this.Embolden,
            Softness = this.Softness,
        };
    }

    // ----- The file: JSON, the designer's own -----

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["textDesigner"] = 1,
            ["font"] = new JsonObject
            {
                ["path"] = this.FontPath,
                ["format"] = this.FontFormat.ToString(),
                ["size"] = this.FontSize,
                ["pxRange"] = this.FontPxRange,
            },
            ["text"] = new JsonObject
            {
                ["text"] = this.Text,
                ["maxWidth"] = this.MaxWidth,
                ["alignment"] = this.Alignment.ToString(),
                ["lineSpacing"] = this.LineSpacing,
                ["fitWidth"] = this.FitWidth,
            },
            ["drawing"] = new JsonObject
            {
                ["color"] = this.Color.ToHex(),
                ["opacity"] = this.Opacity,
                ["scale"] = new JsonArray(this.ScaleX, this.ScaleY),
                ["rotation"] = this.Rotation,
                ["tracking"] = this.Tracking,
                ["archRadius"] = this.ArchRadius,
            },
            ["face"] = new JsonObject
            {
                ["gradient"] = this.HasGradient ? new JsonArray(this.GradientTop.ToHex(), this.GradientBottom.ToHex()) : null,
                ["embolden"] = this.Embolden,
                ["softness"] = this.Softness,
                ["sheen"] = this.HasSheen
                    ? new JsonObject
                    {
                        ["color"] = this.SheenColor.ToHex(),
                        ["position"] = this.SheenPosition,
                        ["width"] = this.SheenWidth,
                        ["angle"] = this.SheenAngle,
                        ["strength"] = this.SheenStrength,
                        ["softness"] = this.SheenSoftness,
                    }
                    : null,
            },
            ["underlays"] = new JsonArray([.. this.Layers.ConvertAll(LayerToJson)]),
            ["preview"] = new JsonObject
            {
                ["background"] = this.BackgroundPath,
                ["backgroundColor"] = this.BackgroundColor.ToHex(),
                ["reference"] = this.ReferencePath,
                ["referenceOver"] = this.ReferenceOver,
                ["referenceOpacity"] = this.ReferenceOpacity,
                ["zoom"] = this.Zoom,
                ["textPosition"] = new JsonArray(this.TextX, this.TextY),
            },
            ["code"] = new JsonObject
            {
                ["designSize"] = this.DesignSize,
                ["distanceFormat"] = this.DistanceFormat,
            },
        };

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static JsonNode LayerToJson(Layer layer) => new JsonObject
    {
        ["name"] = layer.Name,
        ["hidden"] = layer.Hidden,
        ["color"] = layer.Color.ToHex(),
        ["gradient"] = layer.HasGradient ? new JsonArray(layer.GradientTop.ToHex(), layer.GradientBottom.ToHex()) : null,
        ["width"] = layer.Width,
        ["offset"] = new JsonArray(layer.OffsetX, layer.OffsetY),
        ["softness"] = layer.Softness,
        ["corners"] = layer.Corners.ToString(),
        ["miterLimit"] = layer.MiterLimit,
    };

    public static Style FromJson(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new FormatException("Not a text style.");
        var style = new Style();

        if (root["font"] is JsonObject font)
        {
            style.FontPath = Str(font["path"], style.FontPath);
            style.FontFormat = Enum<GlyphFormat>(font["format"], style.FontFormat);
            style.FontSize = Num(font["size"], style.FontSize);
            style.FontPxRange = Num(font["pxRange"], style.FontPxRange);
        }

        if (root["text"] is JsonObject text)
        {
            style.Text = Str(text["text"], style.Text);
            style.MaxWidth = Num(text["maxWidth"], style.MaxWidth);
            style.Alignment = Enum<TextAlignment>(text["alignment"], style.Alignment);
            style.LineSpacing = Num(text["lineSpacing"], style.LineSpacing);
            style.FitWidth = Num(text["fitWidth"], style.FitWidth);
        }

        if (root["drawing"] is JsonObject drawing)
        {
            style.Color = Col(drawing["color"], style.Color);
            style.Opacity = Num(drawing["opacity"], style.Opacity);
            (style.ScaleX, style.ScaleY) = Pair(drawing["scale"], (style.ScaleX, style.ScaleY));
            style.Rotation = Num(drawing["rotation"], style.Rotation);
            style.Tracking = Num(drawing["tracking"], style.Tracking);
            style.ArchRadius = Num(drawing["archRadius"], style.ArchRadius);
        }

        if (root["face"] is JsonObject face)
        {
            if (face["gradient"] is JsonArray gradient && (gradient.Count == 2))
            {
                style.HasGradient = true;
                style.GradientTop = Col(gradient[0], style.GradientTop);
                style.GradientBottom = Col(gradient[1], style.GradientBottom);
            }

            style.Embolden = Num(face["embolden"], style.Embolden);
            style.Softness = Num(face["softness"], style.Softness);
            if (face["sheen"] is JsonObject sheen)
            {
                style.HasSheen = true;
                style.SheenColor = Col(sheen["color"], style.SheenColor);
                style.SheenPosition = Num(sheen["position"], style.SheenPosition);
                style.SheenWidth = Num(sheen["width"], style.SheenWidth);
                style.SheenAngle = Num(sheen["angle"], style.SheenAngle);
                style.SheenStrength = Num(sheen["strength"], style.SheenStrength);
                style.SheenSoftness = Num(sheen["softness"], style.SheenSoftness);
            }
        }

        if (root["underlays"] is JsonArray underlays)
        {
            foreach (var node in underlays)
            {
                if (node is not JsonObject o)
                {
                    continue;
                }

                var layer = new Layer
                {
                    Name = Str(o["name"], "Layer"),
                    Hidden = Bool(o["hidden"], false),
                    Color = Col(o["color"], StyleColor.Black),
                    Width = Num(o["width"], 0),
                    Softness = Num(o["softness"], 0),
                    Corners = Enum<TextCorners>(o["corners"], TextCorners.Sharp),
                    MiterLimit = Num(o["miterLimit"], 4),
                };
                (layer.OffsetX, layer.OffsetY) = Pair(o["offset"], (0, 0));
                if (o["gradient"] is JsonArray g && (g.Count == 2))
                {
                    layer.HasGradient = true;
                    layer.GradientTop = Col(g[0], layer.Color);
                    layer.GradientBottom = Col(g[1], layer.Color);
                }

                style.Layers.Add(layer);
            }
        }

        if (root["preview"] is JsonObject preview)
        {
            style.BackgroundPath = Str(preview["background"], style.BackgroundPath);
            style.BackgroundColor = Col(preview["backgroundColor"], style.BackgroundColor);
            style.ReferencePath = Str(preview["reference"], style.ReferencePath);
            style.ReferenceOver = Bool(preview["referenceOver"], style.ReferenceOver);
            style.ReferenceOpacity = Num(preview["referenceOpacity"], style.ReferenceOpacity);
            style.Zoom = Num(preview["zoom"], style.Zoom);
            (style.TextX, style.TextY) = Pair(preview["textPosition"], (style.TextX, style.TextY));
        }

        if (root["code"] is JsonObject code)
        {
            style.DesignSize = Num(code["designSize"], style.DesignSize);
            style.DistanceFormat = Str(code["distanceFormat"], style.DistanceFormat);
        }

        return style;
    }

    private static string Str(JsonNode? node, string fallback) => node is JsonValue v && v.TryGetValue(out string? s) ? s : fallback;

    private static float Num(JsonNode? node, float fallback) => node is JsonValue v && v.TryGetValue(out double d) ? (float)d : fallback;

    private static bool Bool(JsonNode? node, bool fallback) => node is JsonValue v && v.TryGetValue(out bool b) ? b : fallback;

    private static StyleColor Col(JsonNode? node, StyleColor fallback) => StyleColor.TryParse(Str(node, ""), out var c) ? c : fallback;

    private static T Enum<T>(JsonNode? node, T fallback)
        where T : struct, System.Enum
        => System.Enum.TryParse(Str(node, ""), true, out T value) ? value : fallback;

    private static (float, float) Pair(JsonNode? node, (float, float) fallback)
        => node is JsonArray a && (a.Count == 2) ? (Num(a[0], fallback.Item1), Num(a[1], fallback.Item2)) : fallback;
}
