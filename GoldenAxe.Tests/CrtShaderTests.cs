// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
// If you modify the code, please retain this copyright header.
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using NUnit.Framework;

namespace GoldenAxe.Tests;

public class CrtShaderTests
{
    [TestCase(360, 1f)]
    [TestCase(672, 2f)]
    [TestCase(1080, 3f)]
    [TestCase(1440, 4f)]
    [TestCase(2160, 6f)]
    public void PhosphorPitchGrowsWithTheScreen(int height, float pitch) =>
        Assert.That(CrtShader.MaskPitch(height), Is.EqualTo(pitch));

    [Test]
    public void TheMaskFadesOutInSmallWindowsAndReachesFullStrengthAt1080p()
    {
        Assert.That(CrtShader.MaskStrength(448), Is.Zero);
        Assert.That(CrtShader.MaskStrength(540), Is.Zero);
        Assert.That(CrtShader.MaskStrength(672), Is.GreaterThan(0).And.LessThan(CrtShader.MaskStrengthMax));
        Assert.That(CrtShader.MaskStrength(1080), Is.EqualTo(CrtShader.MaskStrengthMax));
        Assert.That(CrtShader.MaskStrength(2160), Is.EqualTo(CrtShader.MaskStrengthMax));
    }

    [Test]
    public void CurvatureIsGentle() => Assert.That(CrtShader.Curve, Is.EqualTo(0.055f), "Half of the first prototype's curvature, as chosen by the player.");

    [Test]
    public void TheShaderDeclaresEveryUniformTheRendererFills()
    {
        foreach (var name in new[] { "outSize", "srcSize", "curve", "hsig", "beamMin", "beamMax", "maskType", "maskStr", "pitch", "bloom", "contrast", "maskDark", "vign", "bright", "tint" })
            StringAssert.Contains($" {name};", CrtShader.Source);
        StringAssert.Contains("in shader src;", CrtShader.Source);
        StringAssert.Contains("half4 main(float2 fc)", CrtShader.Source);
    }

    [Test]
    public void AFrameIsReleasedOnlyAfterEveryoneLetGoOfIt()
    {
        var frame = new CrtFrame(new int[ArcadeData.Width * ArcadeData.Height], 960, 672);
        var held = frame.Retain();
        frame.Dispose();
        Assert.That(held.Bitmap.Handle, Is.Not.EqualTo(System.IntPtr.Zero), "Still held by the render thread.");
        Assert.That(held.Bitmap.Width, Is.EqualTo(ArcadeData.Width));
        held.Dispose();
    }
}
