// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using System;

namespace GoldenAxe;

/// <summary>One world-space patch of char per blue dragon breath.</summary>
internal sealed class ScorchMark(int flameId, double worldX, double z, double ground)
{
    public const int Limit = 5;
    public const int FadeTicks = 120;
    public int FlameId { get; } = flameId;
    public int? FadeStart { get; set; }

    private readonly byte[,] m_mask = CreateMask(flameId);

    public double Opacity(int tick) =>
        FadeStart is int start ? Math.Max(0, 1 - (tick - start) / (double)FadeTicks) : 1;

    private static byte[,] CreateMask(int seed)
    {
        // Overlapping soot patches give each edge a ragged silhouette.
        // Separate randomness keeps combat deterministic and the texture stable.
        var random = new Random(seed);
        var mask = new byte[17, 65];
        for (var patch = 0; patch < 24; patch++)
        {
            var cx = 32 + random.Next(-23, 24);
            var cy = 8 + random.Next(-4, 5);
            var radius = random.Next(4, 12);
            for (var y = 0; y < mask.GetLength(0); y++)
            for (var x = 0; x < mask.GetLength(1); x++)
            {
                var dx = x - cx;
                var dy = (y - cy) * 2.5;
                var density = 1 - (dx * dx + dy * dy) / (radius * radius);
                if (density > 0)
                    mask[y, x] = Math.Max(mask[y, x], (byte)(density * random.Next(75, 160)));
            }
        }
        return mask;
    }

    public void Draw(PixelScreenData screen, Game game, byte effectOpacity)
    {
        var point = game.ProjectView(worldX, z, ground);
        var left = ArcadeRenderer.SnapSpriteCoordinate(point.X) - 32;
        var top = ArcadeRenderer.SnapSpriteCoordinate(point.Y) - 10;
        var scale = Opacity(game.TickCount) * effectOpacity / 255;
        for (var y = Math.Max(0, -top); y < Math.Min(m_mask.GetLength(0), screen.Height - top); y++)
        for (var x = Math.Max(0, -left); x < Math.Min(m_mask.GetLength(1), screen.Width - left); x++)
        {
            var shade = (byte)(m_mask[y, x] * scale);
            if (shade > 0)
                screen.ShadePixel((top + y) * screen.Width + left + x, shade);
        }
    }
}
