// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Numerics;
using DotGame.Framework;
using DotGame.Toolkit.Fonts;

namespace DotGame.TextDesigner;

/// <summary>
/// A line set along a circle: each character moved from where it would be on the straight line to the
/// same distance along the arc, and turned with it. A positive radius arches up, a negative one down.
/// </summary>
internal sealed class Arch : ICharacterAttributes
{
    private float _angle;

    /// <summary>Where along the line its middle is, in pixels of the font's native size.</summary>
    public float Middle { get; set; }

    /// <summary>The circle's radius, in pixels of the font's native size.</summary>
    public float Radius { get; set; } = 1000;

    public void MoveTo(
        in CharacterCursor cursor)
    {
        this._angle = (cursor.X - this.Middle) / this.Radius;
    }

    public Vector2 Translation
    {
        get
        {
            float along = this.Radius * this._angle;
            return new Vector2((this.Radius * MathF.Sin(this._angle)) - along, this.Radius * (1 - MathF.Cos(this._angle)));
        }
    }

    public Angle Rotation => Angle.FromRadians(this._angle);
}
