// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System.Numerics;
using DotGame.Framework;

namespace DotGame.Toolkit.Fonts;

/// <summary>
/// Supplies the drawing attributes for each character of a string.
/// </summary>
/// <remarks>
/// <para>
/// An implementation behaves like a cursor: <see cref="MoveTo"/> positions it on a
/// character of the original text, and the attribute members then describe that character.
/// Positioning once and reading many attributes keeps the (potentially non-trivial) lookup
/// out of each individual attribute.
/// </para>
/// <para>
/// The cursor is absolute (see <see cref="CharacterCursor"/>), so text that is drawn in
/// several pieces shares one instance: no attribute splitting is required, characters that
/// are never drawn simply are never visited, and a drawing pass can be repeated in any
/// order. Implementations that cache their position must therefore tolerate a cursor that
/// moves backwards.
/// </para>
/// <para>
/// Implementations are consumed through a generic constraint rather than as a boxed
/// interface, so the per-character members are devirtualized and inlined, and a <c>struct</c>
/// isn't boxed. A <c>struct</c> must implement every member itself, including the ones that
/// have a default here and it doesn't change, because calling a default implementation boxes
/// the value on every call.
/// </para>
/// <para>
/// This interface gains no members, as one added with a default implementation would box every
/// <c>struct</c> written before it. An attribute added later is a separate, optional interface
/// (<c>ICharacterScale</c>, say) that the drawing checks for.
/// </para>
/// </remarks>
public interface ICharacterAttributes
{
    /// <summary>
    /// Positions the cursor on the specified character of the original text.
    /// </summary>
    /// <param name="cursor">The position of the character within the original text.</param>
    /// <remarks>
    /// This is called once for each glyph that is drawn rather than once for each character
    /// of the text, so a character that draws nothing is skipped.
    /// </remarks>
    void MoveTo(
        in CharacterCursor cursor);

    /// <summary>
    /// Gets the color that replaces the color passed to the draw method for the current
    /// character, or <c>null</c> to draw it in that color.
    /// </summary>
    /// <remarks>
    /// The color of the text belongs to the caller of the draw method, so an implementation
    /// that describes something other than color (a per-glyph translation, for example)
    /// leaves this alone and the text keeps the color it was drawn with.
    /// </remarks>
    Color? Color
    {
        get
        {
            return null;
        }
    }

    /// <summary>
    /// Gets how far the current character is moved from where the text puts it, in pixels of
    /// the font's native size, in the text's own space (before the text's scale and rotation).
    /// </summary>
    /// <remarks>
    /// Geometry, unlike color, applies to every layer: a character's shadow, glow, outline and
    /// face move as one. It takes no part in layout: text is measured and wrapped from the
    /// font's metrics alone, so a character moved far enough is outside the bounds measured
    /// for the text.
    /// </remarks>
    Vector2 Translation
    {
        get
        {
            return Vector2.Zero;
        }
    }

    /// <summary>
    /// Gets how far the current character is turned, about the middle of its advance on the
    /// baseline (see <see cref="CharacterCursor.X"/>). With <see cref="Translation"/> this is
    /// what sets text along a curve: each character moved onto the curve and turned to its slope.
    /// </summary>
    Angle Rotation
    {
        get
        {
            return default;
        }
    }
}
