// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using DotGame.Framework;
using DotGame.Framework.Graphics;
using Vector2 = System.Numerics.Vector2;

namespace DotGame.Toolkit.Graphics;

/// <summary>
/// A nine-patch (a.k.a. 9-slice) renderer for a textured rectangle.
/// </summary>
/// <remarks>
/// <para>
/// Divides an <see cref="ITextureSource"/> into a 3&#215;3 grid of slices
/// defined by its borders. When drawn at an arbitrary size,
/// the four corner slices are preserved at a fixed size, the four edge
/// slices stretch along one axis, and the center slice stretches along
/// both axes. This is the standard technique used by Android's
/// <c>NinePatchDrawable</c>, Godot's <c>NinePatchRect</c>, Unity's
/// sliced sprites, and iOS's resizable images.
/// </para>
/// <para>
/// Borders are specified in the source's <em>logical</em> (untrimmed)
/// coordinate space. Trimmed atlas regions are handled automatically:
/// the trim padding is subtracted from the effective borders and from
/// the drawn bounds so the visible pixels land in the same place they
/// would if the source had not been trimmed.
/// </para>
/// <para>
/// An optional <see cref="Outset"/> describes how far the texture extends
/// outside the bounds it is drawn into, such as a drop shadow or glow baked
/// into the texture. Layout uses the visual bounds (excluding the outset)
/// and the texture is drawn expanded by the outset, like CSS
/// <c>border-image-outset</c>, Godot's <c>StyleBoxTexture</c> expand margins,
/// or Android's nine-patch layout bounds.
/// </para>
/// </remarks>
public sealed class NinePatch
{
    private readonly ITextureSource _source;
    private readonly ThicknessInt _borders;
    private readonly ThicknessInt _outset;

    // Trim padding in source-local logical coordinates.
    private readonly ThicknessInt _pad;
    private readonly int _logicalWidth;
    private readonly int _logicalHeight;

    // The 9 slices, in the texture's own coordinates, clipped to the source's frame (so no slice
    // samples outside the sprite): worked out once, so a draw hands each straight to the batch,
    // with no lookup of the source's frame or clipping of its own.
    private readonly Rectangle _sliceTopLeft;
    private readonly Rectangle _sliceTop;
    private readonly Rectangle _sliceTopRight;
    private readonly Rectangle _sliceLeft;
    private readonly Rectangle _sliceCenter;
    private readonly Rectangle _sliceRight;
    private readonly Rectangle _sliceBottomLeft;
    private readonly Rectangle _sliceBottom;
    private readonly Rectangle _sliceBottomRight;

    // Precomputed reciprocals of the fixed source extents so the hot Draw
    // path scales with multiplications instead of divisions. A zero
    // reciprocal reproduces the original "0 when the extent is empty" result.
    private readonly float _invCenterW;
    private readonly float _invCenterH;
    private readonly float _invVisualBordersW;
    private readonly float _invVisualBordersH;

    // 1 / the source's density, which every draw is at
    private readonly float _invDensity;

    // Effective border extents, in source-local logical pixels. Cached as ints
    // because the framework Rectangle exposes Width/Height as floats.
    private readonly int _borderL;
    private readonly int _borderR;
    private readonly int _borderT;
    private readonly int _borderB;

    /// <summary>
    /// Creates a <see cref="NinePatch"/> with the specified borders.
    /// </summary>
    /// <remarks>
    /// When <paramref name="source"/> is a <see cref="TextureRegion"/> that
    /// declares an <see cref="TextureRegion.Outset"/>, that outset is used;
    /// otherwise the outset is zero.
    /// </remarks>
    /// <param name="source">The texture source to slice.</param>
    /// <param name="borders">The borders, the parts that don't stretch, in logical pixels.</param>
    public NinePatch(
        ITextureSource source,
        ThicknessInt borders)
        : this(source, borders, (source as TextureRegion)?.Outset ?? ThicknessInt.Zero)
    {
    }

    /// <summary>
    /// Creates a <see cref="NinePatch"/> with the specified borders and
    /// outset.
    /// </summary>
    /// <param name="source">The texture source to slice.</param>
    /// <param name="borders">The borders, the parts that don't stretch, in logical pixels.</param>
    /// <param name="outset">
    /// The amount, in logical pixels, that the texture extends outside the
    /// bounds it is drawn into. Overrides any outset declared by a
    /// <see cref="TextureRegion"/> source. Must not be negative.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="outset"/> has a negative side.
    /// </exception>
    public NinePatch(
        ITextureSource source,
        ThicknessInt borders,
        ThicknessInt outset)
    {
        ArgumentNullException.ThrowIfNull(source);

        if ((outset.Left < 0) || (outset.Top < 0) || (outset.Right < 0) || (outset.Bottom < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(outset), "Outset must not be negative.");
        }

        this._source = source;
        this._borders = borders;
        this._outset = outset;

        var src = source.Bounds;
        var frm = source.PackedFrame;

        // Amount of transparent border trimmed off each side of the logical
        // rectangle during packing. Zero for non-trimmed sources.
        this._pad = new ThicknessInt(
            frm.X - src.X,
            frm.Y - src.Y,
            (src.X + src.Width) - (frm.X + frm.Width),
            (src.Y + src.Height) - (frm.Y + frm.Height));

        // Frame rectangle expressed in source-local logical coordinates.
        int fx = this._pad.Left;
        int fy = this._pad.Top;
        int fw = src.Width - this._pad.Left - this._pad.Right;
        int fh = src.Height - this._pad.Top - this._pad.Bottom;

        // Borders reduced by the portion that fell within the trimmed border,
        // and clamped to the frame so no slice samples outside the sprite
        // (e.g. when the visible pixels lie entirely within one border).
        int effBorderLeft = Math.Clamp(borders.Left - this._pad.Left, 0, fw);
        int effBorderTop = Math.Clamp(borders.Top - this._pad.Top, 0, fh);
        int effBorderRight = Math.Clamp(borders.Right - this._pad.Right, 0, fw - effBorderLeft);
        int effBorderBottom = Math.Clamp(borders.Bottom - this._pad.Bottom, 0, fh - effBorderTop);

        // Borders that fill an untrimmed source leave no center to stretch, so a pixel of the wider
        // border does, rather than a larger patch having a hole. A trim that took the center away
        // is different: nothing is meant to draw there.
        if ((this._pad.Horizontal == 0) && (fw > 0) && ((effBorderLeft + effBorderRight) == fw))
        {
            if (effBorderRight >= effBorderLeft)
            {
                effBorderRight--;
            }
            else
            {
                effBorderLeft--;
            }
        }

        if ((this._pad.Vertical == 0) && (fh > 0) && ((effBorderTop + effBorderBottom) == fh))
        {
            if (effBorderBottom >= effBorderTop)
            {
                effBorderBottom--;
            }
            else
            {
                effBorderTop--;
            }
        }

        // Center rectangle.
        int cx = fx + effBorderLeft;
        int cy = fy + effBorderTop;
        int cw = Math.Max(0, fw - effBorderLeft - effBorderRight);
        int ch = Math.Max(0, fh - effBorderTop - effBorderBottom);

        // In the texture: the logical rectangle's place in it, plus the slice's place in that
        int tx = src.X;
        int ty = src.Y;
        this._sliceTopLeft = new Rectangle(tx + fx, ty + fy, effBorderLeft, effBorderTop);
        this._sliceTop = new Rectangle(tx + cx, ty + fy, cw, effBorderTop);
        this._sliceTopRight = new Rectangle(tx + cx + cw, ty + fy, effBorderRight, effBorderTop);
        this._sliceLeft = new Rectangle(tx + fx, ty + cy, effBorderLeft, ch);
        this._sliceCenter = new Rectangle(tx + cx, ty + cy, cw, ch);
        this._sliceRight = new Rectangle(tx + cx + cw, ty + cy, effBorderRight, ch);
        this._sliceBottomLeft = new Rectangle(tx + fx, ty + cy + ch, effBorderLeft, effBorderBottom);
        this._sliceBottom = new Rectangle(tx + cx, ty + cy + ch, cw, effBorderBottom);
        this._sliceBottomRight = new Rectangle(tx + cx + cw, ty + cy + ch, effBorderRight, effBorderBottom);

        // Precompute the reciprocals the hot Draw path multiplies by.
        this._invCenterW = cw > 0 ? 1f / cw : 0f;
        this._invCenterH = ch > 0 ? 1f / ch : 0f;
        // Borders too large for the bounds shrink by the visual (non-outset) part of the logical borders,
        // since the outset shrinks with them; 0 for borders with none, which never need to.
        int visualBordersW = this._borders.Horizontal - outset.Horizontal;
        int visualBordersH = this._borders.Vertical - outset.Vertical;
        this._invVisualBordersW = visualBordersW > 0 ? 1f / visualBordersW : 0f;
        this._invVisualBordersH = visualBordersH > 0 ? 1f / visualBordersH : 0f;
        this._invDensity = 1f / source.Density;

        this._borderL = effBorderLeft;
        this._borderR = effBorderRight;
        this._borderT = effBorderTop;
        this._borderB = effBorderBottom;
        this._logicalWidth = src.Width;
        this._logicalHeight = src.Height;
    }

    /// <summary>
    /// Creates a <see cref="NinePatch"/> from a <see cref="TextureRegion"/>
    /// that already declares its borders via
    /// <see cref="TextureRegion.Borders"/> (typically from the <c>borders</c> its atlas
    /// declares for it).
    /// </summary>
    /// <remarks>
    /// The region's <see cref="TextureRegion.Outset"/>, if any, is also
    /// applied.
    /// </remarks>
    /// <param name="region">The texture region to slice.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="region"/> is <c>null</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="region"/> does not declare borders. Pass
    /// borders explicitly via <see cref="NinePatch(ITextureSource, ThicknessInt)"/>
    /// in that case.
    /// </exception>
    public static NinePatch FromRegion(
        TextureRegion region)
    {
        ArgumentNullException.ThrowIfNull(region);

        var borders = region.Borders
            ?? throw new InvalidOperationException(
                "The texture region does not declare borders; "
                + "supply borders explicitly via the NinePatch constructor.");

        return new NinePatch(region, borders, region.Outset ?? ThicknessInt.Zero);
    }

    /// <summary>
    /// Gets the texture source backing this nine-patch.
    /// </summary>
    public ITextureSource Source => this._source;

    /// <summary>
    /// Gets the amount, in logical pixels, that the texture extends outside
    /// the bounds it is drawn into, such as a baked-in drop shadow or glow.
    /// </summary>
    public ThicknessInt Outset => this._outset;

    /// <summary>
    /// Draws the nine-patch stretched to fill the specified bounds.
    /// </summary>
    /// <param name="spriteBatch">
    /// An active <see cref="SpriteBatch"/> (within the scope from <see cref="SpriteBatch.Begin()"/>).
    /// </param>
    /// <param name="bounds">
    /// The logical destination rectangle, which need not be whole pixels. The texture is drawn
    /// expanded by <see cref="Outset"/>.
    /// </param>
    public void Draw(
        SpriteBatch spriteBatch,
        Rectangle bounds)
        => this.Draw(spriteBatch, bounds, Color.White);

    /// <summary>
    /// Draws the nine-patch stretched to fill the specified bounds, which need not be whole
    /// pixels, as if drawn at a scale.
    /// </summary>
    /// <remarks>
    /// The borders, and the trim and outset that go with them, are drawn at <paramref name="scale"/>,
    /// and only the parts between them stretch. Borders too large for the bounds at that scale shrink
    /// evenly, both ways, until they fit. Slices meet exactly, so they leave no seam.
    /// </remarks>
    /// <param name="spriteBatch">
    /// An active <see cref="SpriteBatch"/> (within the scope from <see cref="SpriteBatch.Begin()"/>).
    /// </param>
    /// <param name="bounds">
    /// The logical destination rectangle, which need not be whole pixels. The texture is drawn
    /// expanded by <see cref="Outset"/>, at the same scale as the borders.
    /// </param>
    /// <param name="color">Tint color, multiplied with the sampled pixels.</param>
    /// <param name="scale">
    /// The scale the borders are drawn at, on top of 1 / the source's
    /// <see cref="ITextureSource.Density"/>: 1 for its size.
    /// </param>
    public void Draw(
        SpriteBatch spriteBatch,
        Rectangle bounds,
        Color color,
        float scale = 1f)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);

        if ((bounds.Width <= 0) || (bounds.Height <= 0))
        {
            return;
        }

        scale *= this._invDensity;

        // Borders that wouldn't fit shrink evenly until they do
        if (this._invVisualBordersW > 0)
        {
            scale = MathF.Min(scale, bounds.Width * this._invVisualBordersW);
        }

        if (this._invVisualBordersH > 0)
        {
            scale = MathF.Min(scale, bounds.Height * this._invVisualBordersH);
        }

        // In the source's pixels: the outset grows the bounds
        float invScale = 1f / scale;
        float logicalW = (bounds.Width * invScale) + this._outset.Horizontal;
        float logicalH = (bounds.Height * invScale) + this._outset.Vertical;

        // Where the frame lands in the destination: the part of the source each edge is in
        // decides how far it moves
        float left = ToDestination(this._pad.Left, this._borders.Left, this._borders.Right, this._logicalWidth, logicalW);
        float top = ToDestination(this._pad.Top, this._borders.Top, this._borders.Bottom, this._logicalHeight, logicalH);
        float right = ToDestination(this._logicalWidth - this._pad.Right, this._borders.Left, this._borders.Right, this._logicalWidth, logicalW);
        float bottom = ToDestination(this._logicalHeight - this._pad.Bottom, this._borders.Top, this._borders.Bottom, this._logicalHeight, logicalH);

        float centerW = MathF.Max(0, right - left - this._borderL - this._borderR);
        float centerH = MathF.Max(0, bottom - top - this._borderT - this._borderB);
        float stretchX = centerW * this._invCenterW * scale;
        float stretchY = centerH * this._invCenterH * scale;

        // Each slice starts where the one before it ends, so they meet exactly
        float x0 = bounds.X + ((left - this._outset.Left) * scale);
        float y0 = bounds.Y + ((top - this._outset.Top) * scale);
        float x1 = x0 + (this._borderL * scale);
        float y1 = y0 + (this._borderT * scale);
        float x2 = x1 + (centerW * scale);
        float y2 = y1 + (centerH * scale);

        // The texture, looked up once (a source can be a view that finds it when drawn)
        var texture = this._source.Texture;
        var corner = new Vector2(scale, scale);
        DrawSlice(spriteBatch, texture, new Vector2(x0, y0), this._sliceTopLeft, color, corner);
        DrawSlice(spriteBatch, texture, new Vector2(x1, y0), this._sliceTop, color, new Vector2(stretchX, scale));
        DrawSlice(spriteBatch, texture, new Vector2(x2, y0), this._sliceTopRight, color, corner);
        DrawSlice(spriteBatch, texture, new Vector2(x0, y1), this._sliceLeft, color, new Vector2(scale, stretchY));
        DrawSlice(spriteBatch, texture, new Vector2(x1, y1), this._sliceCenter, color, new Vector2(stretchX, stretchY));
        DrawSlice(spriteBatch, texture, new Vector2(x2, y1), this._sliceRight, color, new Vector2(scale, stretchY));
        DrawSlice(spriteBatch, texture, new Vector2(x0, y2), this._sliceBottomLeft, color, corner);
        DrawSlice(spriteBatch, texture, new Vector2(x1, y2), this._sliceBottom, color, new Vector2(stretchX, scale));
        DrawSlice(spriteBatch, texture, new Vector2(x2, y2), this._sliceBottomRight, color, corner);
    }

    // Where a position in the logical source lands in the logical destination: borders keep their
    // size, and the center stretches.
    private static float ToDestination(
        float position,
        int borderStart,
        int borderEnd,
        int sourceLength,
        float destinationLength)
    {
        if (position <= borderStart)
        {
            return position;
        }

        if (position >= (sourceLength - borderEnd))
        {
            return destinationLength - (sourceLength - position);
        }

        float stretch = (destinationLength - borderStart - borderEnd) / (sourceLength - borderStart - borderEnd);
        return borderStart + ((position - borderStart) * stretch);
    }

    private static void DrawSlice(
        SpriteBatch spriteBatch,
        Texture texture,
        Vector2 position,
        Rectangle slice,
        Color color,
        Vector2 scale)
    {
        if ((slice.Width <= 0) || (slice.Height <= 0))
        {
            return;
        }

        spriteBatch.Draw(texture, position, color, Angle.Zero, Vector2.Zero, scale, slice);
    }
}
