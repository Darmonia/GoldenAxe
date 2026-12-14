// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
// If you modify the code, please retain this copyright header.
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using System;
using NUnit.Framework;

namespace GoldenAxe.Tests;

public class CrtMaskTests
{
    [TestCase(449)]
    [TestCase(720)]
    [TestCase(1080)]
    [TestCase(1344)]
    public unsafe void GreyKeepsItsAverageBrightnessAcrossScales(int height)
    {
        var width = (int)Math.Round(height * (double)ArcadeData.Width / ArcadeData.Height);
        var frame = new int[ArcadeData.Width * ArcadeData.Height];
        Array.Fill(frame, 0x808080);
        var output = new int[width * height];
        fixed (int* pixels = output)
            new CrtMask(width, height).Draw(frame, (IntPtr)pixels, width * sizeof(int));

        var light = 0.0;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < 3; x++)
            light += Math.Pow((output[y * width + x] & 255) / 128.0, 2.2);

        Assert.That(light / (3 * height), Is.EqualTo(1).Within(0.01));
        Assert.That(output[0] != output[1], Is.EqualTo(height > 449));
        if (height == 449)
            Assert.That(output, Is.All.EqualTo(unchecked((int)0xff808080)));
        else
            Assert.That(output[0], Is.Not.EqualTo(output[width]));
    }

    [Test]
    public unsafe void SingleWhitePixelSoftensHorizontallyAndKeepsItsCentre()
    {
        const int scale = 4;
        var width = ArcadeData.Width * scale;
        var height = ArcadeData.Height * scale;
        var frame = new int[ArcadeData.Width * ArcadeData.Height];
        frame[1] = 0xffffff;
        var output = new int[width * height];
        fixed (int* pixels = output)
            new CrtMask(width, height).Draw(frame, (IntPtr)pixels, width * sizeof(int));

        Assert.That(output[2] & 255, Is.Zero);
        Assert.That(output[3] & 255, Is.InRange(1, 150));
        Assert.That(output[4] & 255, Is.InRange(151, 254));
        Assert.That(output[5] & 0xffffff, Is.EqualTo(0xffffff));
        Assert.That(output[8] & 255, Is.InRange(1, 150));
        Assert.That(output[width * scale + 5] & 0xffffff, Is.Zero);
    }
}
