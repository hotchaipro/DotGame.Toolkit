// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using DotGame.Toolkit.Fonts;

namespace DotGame.TextDesigner;

/// <summary>
/// A style as C#, to paste into a game: the <see cref="TextEffects"/>, and how the text is drawn as a
/// comment, every distance written at the style's design size through its format (as <c>Px(3.6f)</c>).
/// </summary>
internal static class CSharpExport
{
    public static string Write(
        Style style)
    {
        var s = new StringBuilder();
        string font = string.IsNullOrEmpty(style.FontPath) ? "(no font)" : Path.GetFileName(style.FontPath);
        s.AppendLine($"// Text Designer: {font}, {style.FontFormat}, size {N(style.FontSize)}, PxRange {N(style.FontPxRange)}");
        s.AppendLine($"// Drawn with: {Drawing(style)}");
        s.AppendLine("new TextEffects");
        s.AppendLine("{");

        if (style.HasGradient)
        {
            s.AppendLine($"    Gradient = new TextGradient({C(style.GradientTop)}, {C(style.GradientBottom)}),");
        }

        if (style.Embolden != 0)
        {
            s.AppendLine($"    Embolden = {D(style, style.Embolden)},");
        }

        if (style.Softness != 0)
        {
            s.AppendLine($"    Softness = {D(style, style.Softness)},");
        }

        if (style.HasSheen)
        {
            s.AppendLine($"    Sheen = new TextSheen({C(style.SheenColor)}, {D(style, style.SheenPosition)}, {D(style, style.SheenWidth)}, Angle.FromDegrees({F(style.SheenAngle)}), {F(style.SheenStrength)}, {F(style.SheenSoftness)}),");
        }

        bool any = false;
        foreach (var layer in style.Layers)
        {
            any |= !layer.Hidden;
        }

        if (any)
        {
            s.AppendLine("    Underlays =");
            s.AppendLine("    [");
            foreach (var layer in style.Layers)
            {
                if (layer.Hidden)
                {
                    continue;
                }

                s.AppendLine($"        // {layer.Name}");
                s.Append($"        new TextUnderlay({C(layer.Color)}, {D(style, layer.Width)})");
                var with = new StringBuilder();
                void Add(string member)
                {
                    with.Append(with.Length == 0 ? " { " : ", ").Append(member);
                }

                if ((layer.OffsetX != 0) || (layer.OffsetY != 0))
                {
                    Add($"Offset = new Vector2({D(style, layer.OffsetX)}, {D(style, layer.OffsetY)})");
                }

                if (layer.Softness != 0)
                {
                    Add($"Softness = {D(style, layer.Softness)}");
                }

                if (layer.Corners != TextCorners.Sharp)
                {
                    Add($"Corners = TextCorners.{layer.Corners}");
                }
                else if (layer.MiterLimit != 4)
                {
                    Add($"MiterLimit = {F(layer.MiterLimit)}");
                }

                if (layer.HasGradient)
                {
                    Add($"Gradient = new TextGradient({C(layer.GradientTop)}, {C(layer.GradientBottom)})");
                }

                s.Append(with.Length == 0 ? "" : with.Append(" }").ToString());
                s.AppendLine(",");
            }

            s.AppendLine("    ],");
        }

        s.AppendLine("}");
        return s.ToString();
    }

    private static string Drawing(
        Style style)
    {
        var parts = new System.Collections.Generic.List<string>
        {
            $"color {style.Color.ToHex()}",
        };
        if (style.Opacity != 1)
        {
            parts.Add($"opacity {F(style.Opacity)}");
        }

        if (style.FitWidth > 0)
        {
            parts.Add($"fitted to {N(style.FitWidth)} wide");
        }

        if ((style.ScaleX != 1) || (style.ScaleY != 1))
        {
            parts.Add($"scale ({F(style.ScaleX)}, {F(style.ScaleY)})");
        }

        if (style.Rotation != 0)
        {
            parts.Add($"rotation {F(style.Rotation)}°");
        }

        if (style.Tracking != 0)
        {
            parts.Add($"tracking {D(style, style.Tracking)}");
        }

        if (style.ArchRadius != 0)
        {
            parts.Add($"an arch of radius {N(style.ArchRadius)} (preview pixels)");
        }

        if (style.LineSpacing != 1)
        {
            parts.Add($"line spacing {F(style.LineSpacing)}");
        }

        return string.Join(", ", parts);
    }

    private static string C(
        StyleColor color)
    {
        string rgb = "0x" + color.Rgb.ToString("x6", CultureInfo.InvariantCulture);
        return color.Alpha >= 1 ? $"Color.FromRgb({rgb})" : $"Color.FromRgb({rgb}, {F(color.Alpha)})";
    }

    /// <summary>A distance, at the design size and through the style's format.</summary>
    private static string D(
        Style style,
        float nativePixels)
    {
        string value = N(nativePixels * style.DesignScale);
        string format = string.IsNullOrWhiteSpace(style.DistanceFormat) ? "{0}f" : style.DistanceFormat;
        return format.Replace("{0}", value, StringComparison.Ordinal);
    }

    private static string F(
        float value) => N(value) + "f";

    private static string N(
        float value) => MathF.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
}
