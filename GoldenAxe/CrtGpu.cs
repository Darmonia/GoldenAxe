// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
// If you modify the code, please retain this copyright header.
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace GoldenAxe;

/// <summary>One arcade frame handed to the render thread. It outlives the UI thread's next frame, so it is reference counted.</summary>
internal sealed class CrtFrame : IDisposable
{
    private int m_references = 1;
    internal SKBitmap Bitmap { get; }
    /// <summary>The size of the picture on screen, in physical pixels.</summary>
    internal int Width { get; }
    internal int Height { get; }

    internal CrtFrame(int[] frame, int width, int height)
    {
        Width = width;
        Height = height;
        Bitmap = new SKBitmap(ArcadeData.Width, ArcadeData.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        Marshal.Copy(frame, 0, Bitmap.GetPixels(), ArcadeData.Width * ArcadeData.Height);
    }

    internal CrtFrame Retain()
    {
        Interlocked.Increment(ref m_references);
        return this;
    }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref m_references) == 0)
            Bitmap.Dispose();
    }
}

/// <summary>
/// Whether the television shader can run here. Skia crashes the process if a runtime effect is drawn on a
/// software canvas, so the shader is only used once a GPU context has been seen.
/// </summary>
internal static class CrtGpu
{
    private static int s_state; // 0 unknown, 1 working, 2 unavailable
    private static SKRuntimeEffect s_effect;

    internal static bool Unavailable => Volatile.Read(ref s_state) == 2;
    internal static bool Working => Volatile.Read(ref s_state) == 1;

    internal static void MarkUnavailable(string why)
    {
        if (Interlocked.Exchange(ref s_state, 2) != 2)
            InputTrace.Write($"crt: GPU shader unavailable ({why}); using the software filter");
    }

    private static SKRuntimeEffect Effect()
    {
        if (s_effect != null)
            return s_effect;
        s_effect = SKRuntimeEffect.Create(CrtShader.Source, out var errors);
        if (s_effect == null)
            MarkUnavailable("shader did not compile: " + errors?.Replace('\n', ' '));
        return s_effect;
    }

    /// <summary>Draws the frame through the shader, in device pixels. Returns false if it could not.</summary>
    internal static bool Draw(SKCanvas canvas, GRContext context, CrtFrame frame, SKRect local)
    {
        if (context == null)
        {
            MarkUnavailable("canvas is not GPU-backed");
            return false;
        }
        var effect = Effect();
        if (effect == null)
            return false;
        try
        {
            var device = canvas.TotalMatrix.MapRect(local);
            var left = (float)Math.Round(device.Left);
            var top = (float)Math.Round(device.Top);
            var uniforms = new SKRuntimeEffectUniforms(effect)
            {
                ["outSize"] = new float[] { frame.Width, frame.Height },
                ["srcSize"] = new float[] { ArcadeData.Width, ArcadeData.Height },
                ["curve"] = CrtShader.Curve, ["hsig"] = CrtShader.HorizontalSigma,
                ["beamMin"] = CrtShader.BeamMin, ["beamMax"] = CrtShader.BeamMax,
                ["maskType"] = 3f, ["maskStr"] = CrtShader.MaskStrength(frame.Height), ["pitch"] = CrtShader.MaskPitch(frame.Height),
                ["bloom"] = CrtShader.Bloom, ["vign"] = CrtShader.Vignette, ["bright"] = CrtShader.Brightness,
                ["contrast"] = CrtShader.Contrast, ["maskDark"] = CrtShader.MaskInDark,
                ["tint"] = CrtShader.WhitePoint
            };
            using var image = SKImage.FromBitmap(frame.Bitmap);
            using var source = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            var children = new SKRuntimeEffectChildren(effect) { ["src"] = source };
            using var shader = effect.ToShader(true, uniforms, children, SKMatrix.CreateTranslation(left, top));
            using var paint = new SKPaint { Shader = shader };
            canvas.Save();
            canvas.ResetMatrix();
            canvas.DrawRect(left, top, frame.Width, frame.Height, paint);
            canvas.Restore();
            if (Interlocked.CompareExchange(ref s_state, 1, 0) == 0)
                InputTrace.Write($"crt: GPU shader working ({frame.Width}x{frame.Height})");
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            MarkUnavailable(e.GetType().Name);
            return false;
        }
    }
}

/// <summary>Hands the shader a Skia canvas from Avalonia's render thread.</summary>
internal sealed class CrtDrawOperation(CrtFrame frame, Rect picture) : ICustomDrawOperation
{
    private readonly CrtFrame m_frame = frame.Retain();

    public Rect Bounds => picture;

    public bool HitTest(Point p) => false;

    public bool Equals(ICustomDrawOperation other) => ReferenceEquals(this, other);

    public void Render(ImmediateDrawingContext context)
    {
        var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
        if (lease == null)
        {
            CrtGpu.MarkUnavailable("no Skia API lease");
            return;
        }
        using (lease)
            CrtGpu.Draw(lease.SkCanvas, lease.GrContext, m_frame,
                new SKRect((float)picture.Left, (float)picture.Top, (float)picture.Right, (float)picture.Bottom));
    }

    public void Dispose() => m_frame.Dispose();
}
