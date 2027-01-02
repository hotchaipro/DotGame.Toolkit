// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Numerics;
using System.Text;
using DotGame.Framework;
using DotGame.Framework.Graphics;

namespace DotGame.Toolkit.Fonts;

/// <summary>
/// Draws text in a sprite batch, the way <see cref="SpriteBatch.Draw"/> draws a sprite.
/// </summary>
/// <remarks>
/// Text draws with its font's <see cref="SpriteFont.Shader"/>, whichever the batch is using, and the
/// batch goes back to its shader after it.
/// </remarks>
public static class SpriteBatchTextExtensions
{
    /// <summary>Draws text in this font.</summary>
    public static void DrawString(
        this SpriteBatch spriteBatch,
        SpriteFont font,
        ReadOnlySpan<char> text,
        Vector2 position,
        Color color,
        float opacity = 1,
        Angle rotation = default,
        Vector2 origin = default,
        Vector2? scale = null,
        float tracking = 0,
        TextEffects? effects = null,
        TextLayers layers = TextLayers.All)
    {
        ArgumentNullException.ThrowIfNull(font);

        font.DrawString(spriteBatch, text, position, color, opacity, rotation, origin, scale, tracking, effects, layers);
    }

    /// <summary>Draws text in this font.</summary>
    public static void DrawString(
        this SpriteBatch spriteBatch,
        SpriteFont font,
        StringBuilder text,
        Vector2 position,
        Color color,
        float opacity = 1,
        Angle rotation = default,
        Vector2 origin = default,
        Vector2? scale = null,
        float tracking = 0,
        TextEffects? effects = null,
        TextLayers layers = TextLayers.All)
    {
        ArgumentNullException.ThrowIfNull(font);

        font.DrawString(spriteBatch, text, position, color, opacity, rotation, origin, scale, tracking, effects, layers);
    }

    /// <summary>
    /// Draws text in this font, each character with the attributes given for it: a color, a move or a
    /// turn of its own.
    /// </summary>
    /// <param name="spriteBatch">The batch to draw into.</param>
    /// <param name="font">The font to draw it in.</param>
    /// <param name="text">The text.</param>
    /// <param name="position">The position of <paramref name="origin"/> on the screen.</param>
    /// <param name="color">The color of the text's face, for the characters that have none of their own.</param>
    /// <param name="characterAttributes">
    /// The attributes of the individual characters. Make them a <c>struct</c> to draw without allocating.
    /// </param>
    /// <param name="opacity">How much to fade the text and its effects: 1 draws them in their own colors.</param>
    /// <param name="rotation">The rotation of the text around <paramref name="origin"/>.</param>
    /// <param name="origin">
    /// The point of the text, in pixels of the font's native size from the top-left corner of the first
    /// line, that's drawn at <paramref name="position"/>.
    /// </param>
    /// <param name="scale">The scale of the text, or <c>null</c> for none.</param>
    /// <param name="tracking">The additional spacing after each character, in pixels of the font's native size.</param>
    /// <param name="effects">The text's effects, or <c>null</c> for none.</param>
    /// <param name="layers">Which layers to draw: all of them by default.</param>
    /// <param name="cursorOffset">
    /// Where <paramref name="text"/> starts within the text that <paramref name="characterAttributes"/>
    /// describes, for a longer text drawn in pieces, such as one wrapped line at a time. Its start,
    /// <see cref="CharacterCursor.Start"/>, by default.
    /// </param>
    public static void DrawString<TCharacterAttributes>(
        this SpriteBatch spriteBatch,
        SpriteFont font,
        ReadOnlySpan<char> text,
        Vector2 position,
        Color color,
        TCharacterAttributes characterAttributes,
        float opacity = 1,
        Angle rotation = default,
        Vector2 origin = default,
        Vector2? scale = null,
        float tracking = 0,
        TextEffects? effects = null,
        TextLayers layers = TextLayers.All,
        in CharacterCursor cursorOffset = default)
        where TCharacterAttributes : ICharacterAttributes
    {
        ArgumentNullException.ThrowIfNull(font);

        // NOTE: Built in place rather than by a helper, so the drawing is reached by reference
        // from a generic instance (see TextDrawArgs)
        var args = new TextDrawArgs
        {
            Position = position,
            Color = color,
            Opacity = opacity,
            Rotation = rotation,
            Origin = origin,
            Scale = scale ?? Vector2.One,
            Tracking = tracking,
            Effects = effects,
            Layers = layers,
        };

        font.DrawString(spriteBatch, text, characterAttributes, in cursorOffset, in args);
    }

    /// <inheritdoc cref="DrawString{TCharacterAttributes}(SpriteBatch, SpriteFont, ReadOnlySpan{char}, Vector2, Color, TCharacterAttributes, float, Angle, Vector2, Nullable{Vector2}, float, TextEffects, TextLayers, in CharacterCursor)"/>
    public static void DrawString<TCharacterAttributes>(
        this SpriteBatch spriteBatch,
        SpriteFont font,
        StringBuilder text,
        Vector2 position,
        Color color,
        TCharacterAttributes characterAttributes,
        float opacity = 1,
        Angle rotation = default,
        Vector2 origin = default,
        Vector2? scale = null,
        float tracking = 0,
        TextEffects? effects = null,
        TextLayers layers = TextLayers.All,
        in CharacterCursor cursorOffset = default)
        where TCharacterAttributes : ICharacterAttributes
    {
        ArgumentNullException.ThrowIfNull(font);

        // NOTE: Built in place rather than by a helper, so the drawing is reached by reference
        // from a generic instance (see TextDrawArgs)
        var args = new TextDrawArgs
        {
            Position = position,
            Color = color,
            Opacity = opacity,
            Rotation = rotation,
            Origin = origin,
            Scale = scale ?? Vector2.One,
            Tracking = tracking,
            Effects = effects,
            Layers = layers,
        };

        font.DrawString(spriteBatch, text, characterAttributes, in cursorOffset, in args);
    }
}
