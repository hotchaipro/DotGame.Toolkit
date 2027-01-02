// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

namespace DotGame.Toolkit.Particles;

/// <summary>How particles combine with what's behind them.</summary>
/// <remarks>
/// It isn't the framework's <see cref="DotGame.Framework.Graphics.BlendMode"/>, as particles draw in
/// whatever batch they're given, in its blend mode. These two differ only in the alpha of the
/// particles' premultiplied colors, so both can be drawn in one <c>Alpha</c> batch without ending its
/// run of sprites. The other blend modes need a batch of their own, which an effect can't give them.
/// </remarks>
public enum ParticleBlend
{
    /// <summary>
    /// Particles cover what's behind them by their opacity.
    /// </summary>
    Alpha,

    /// <summary>
    /// Particles add their color to what's behind them, so overlapping particles glow.
    /// </summary>
    Additive,
}
