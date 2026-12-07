// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using DotGame.Framework;
using DotGame.Framework.Graphics;
using Vector2 = System.Numerics.Vector2;

namespace DotGame.Toolkit.Graphics;

/// <summary>
/// Describes something that can be drawn as a textured rectangle: either a
/// whole <see cref="Texture"/> or a sub-rectangle of one (such as a sprite
/// packed into a texture atlas).
/// </summary>
/// <remarks>
/// <para>
/// This is the contract the toolkit's rendering path speaks in. Any type
/// that can be rendered &#8212; a plain <see cref="Texture"/> (via
/// <c>AsSource()</c>), a toolkit-defined texture region, a render target,
/// etc. &#8212; implements this interface. The toolkit's
/// <c>SpriteBatch.Draw</c> extension methods accept it and translate it
/// into the framework's <see cref="Texture"/>-plus-rectangle primitive so
/// the renderer itself never needs to branch on concrete types.
/// </para>
/// <para>
/// <see cref="Bounds"/> is what the caller "sees" &#8212; the
/// sprite's untrimmed bounds in the underlying texture's coordinate space,
/// from a layout / positioning point of view. <see cref="PackedFrame"/> is the
/// sub-rectangle of <see cref="Texture"/> that actually contains the
/// sampleable pixels. For a whole texture the two are equal; for a trimmed
/// atlas region <see cref="PackedFrame"/> is inset into <see cref="Bounds"/>
/// by however many fully-transparent border pixels were removed during
/// packing.
/// </para>
/// <para>
/// A source also says how it's drawn: its <see cref="Density"/> (how many of its pixels make a
/// unit: every toolkit draw of it is at 1 / density, so it comes out at its <see cref="Size"/>) and
/// its <see cref="Pivot"/> (the origin a draw that gives none uses). An atlas's regions take them
/// from its metadata.
/// </para>
/// </remarks>
public interface ITextureSource
{
    /// <summary>
    /// The underlying GPU-backed texture to sample from.
    /// </summary>
    Texture Texture { get; }

    /// <summary>
    /// The rectangle within <see cref="Texture"/> that contains the
    /// sampleable pixels (TexturePacker's <c>frame</c>).
    /// </summary>
    RectangleInt PackedFrame { get; }

    /// <summary>
    /// The logical (untrimmed) rectangle within <see cref="Texture"/> that
    /// this source occupies from the caller's point of view (TexturePacker's
    /// <c>sourceSize</c>/<c>spriteSourceSize</c>). Equal to <see cref="PackedFrame"/>
    /// for non-trimmed sources.
    /// </summary>
    RectangleInt Bounds { get; }

    /// <summary>
    /// How many of its pixels make one unit: 1 for a picture drawn at its own size, 2 for one kept
    /// at twice the size it's shown. Every toolkit draw of it is at 1 / density.
    /// </summary>
    float Density { get; }

    /// <summary>
    /// Its pivot, as shares of its logical size from its top-left corner (0.5, 1 is the middle of
    /// its foot; (0, 0), its top-left corner, by default): the origin a draw that gives none uses.
    /// </summary>
    Vector2 Pivot { get; }

    /// <summary>
    /// Its logical (untrimmed) size in its pixels: <see cref="Bounds"/>'s width and height.
    /// </summary>
    Vector2Int PixelSize { get; }

    /// <summary>
    /// The size it's drawn at: <see cref="PixelSize"/> / <see cref="Density"/>, as every draw of it
    /// is. An implementation computes or stores it as suits it, but must keep to that.
    /// </summary>
    Vector2 Size { get; }
}
