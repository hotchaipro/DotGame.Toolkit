// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.IO;
using System.Runtime.InteropServices;
using DotGame.Framework;
using DotGame.Framework.Graphics;
using DotGame.Imaging;

namespace DotGame.TextDesigner;

/// <summary>
/// A picture from a file (PNG, JPEG or WebP): its texture, and its pixels, which the eyedropper reads.
/// </summary>
internal sealed class Picture : IDisposable
{
    private readonly Color32[] _pixels;

    private Picture(
        string path,
        int width,
        int height,
        Color32[] pixels,
        Texture texture)
    {
        this.Path = path;
        this.Width = width;
        this.Height = height;
        this._pixels = pixels;
        this.Texture = texture;
    }

    public string Path { get; }

    public int Width { get; }

    public int Height { get; }

    public Texture Texture { get; }

    public static Picture Load(
        string path,
        GraphicsService graphics)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (!ImageDecoder.TryGetDecodedSize(bytes, PixelLayout.Rgba32, out int width, out int height, out _))
        {
            throw new InvalidDataException($"'{System.IO.Path.GetFileName(path)}' isn't a PNG, JPEG or WebP picture.");
        }

        var pixels = new Color32[width * height];
        ImageDecoder.Decode(bytes, MemoryMarshal.AsBytes(pixels.AsSpan()), PixelLayout.Rgba32, premultiplyAlpha: true);
        var texture = graphics.CreateTexture(new Vector2Int(width, height), pixels);
        return new Picture(path, width, height, pixels, texture);
    }

    /// <summary>The color at a pixel, not premultiplied, or null outside the picture.</summary>
    public StyleColor? GetColor(
        int x,
        int y)
    {
        if ((x < 0) || (y < 0) || (x >= this.Width) || (y >= this.Height))
        {
            return null;
        }

        var p = this._pixels[(y * this.Width) + x];
        if (p.A == 0)
        {
            return null;
        }

        float a = p.A / 255f;
        return StyleColor.FromBytes((int)MathF.Round(p.R / a), (int)MathF.Round(p.G / a), (int)MathF.Round(p.B / a));
    }

    public void Dispose() => this.Texture.Dispose();
}
