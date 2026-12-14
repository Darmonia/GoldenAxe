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

/// <summary>
/// A shadow-mask television: variable-width scanlines, a phosphor triad mask, halation, gentle curvature and vignetting.
/// </summary>
/// <remarks>
/// Runs on the GPU as a Skia runtime effect (SkSL). The code is original; it is not derived from any RetroArch shader.
/// This version of Skia only supports the older SkSL dialect: <c>in shader</c>, <c>sample(child, xy)</c>,
/// <c>half4 main(float2)</c>, and no <c>mod</c> or <c>smoothstep</c>.
/// </remarks>
internal static class CrtShader
{
    // Tuned by eye against a shadow-mask television; curvature is half of the first prototype's.
    internal const float Curve = 0.055f, HorizontalSigma = 0.46f, BeamMin = 0.25f, BeamMax = 0.44f, MaskStrengthMax = 0.50f,
        Bloom = 0.13f, Vignette = 0.40f, Brightness = 1.55f, Contrast = 0.45f, MaskInDark = 0.10f;
    internal static readonly float[] WhitePoint = [1.00f, 0.96f, 0.90f];

    /// <summary>Distance between phosphor stripes in output pixels: 3 at 1080p, 6 at 4K.</summary>
    internal static float MaskPitch(int height) => Math.Max(1, (float)Math.Round(height / 360.0));

    /// <summary>The mask is faint in small windows, where it would only add moire.</summary>
    internal static float MaskStrength(int height) => (float)Math.Clamp((height - 540) / 540.0, 0, 1) * MaskStrengthMax;

    internal const string Source = """

// Golden Axe Coop - CRT look. Original code (not derived from crt-guest-advanced).
// The picture is 320x224 texels; the shader runs once per output pixel.
in shader src;
uniform float2 outSize;   // size of the picture on screen, in pixels
uniform float2 srcSize;   // 320 x 224
uniform float curve;      // screen curvature, 0 = flat
uniform float hsig;       // horizontal beam softness, in texels
uniform float beamMin;    // vertical beam sigma (rows) for dark pixels
uniform float beamMax;    // ... for bright pixels (bright lines swell into the gaps)
uniform float maskType;   // 0 none, 1 aperture grille, 2 slot mask, 3 shadow mask
uniform float maskStr;    // 0..1
uniform float pitch;      // phosphor stripe/dot pitch in output pixels
uniform float bloom;      // halation strength (only bright areas glow)
uniform float contrast;   // 0..1, S-curve on the final picture
uniform float maskDark;   // how much of the mask is left in dark areas, 0..1
uniform float vign;       // corner darkening
uniform float bright;     // overall gain to compensate the mask
uniform float3 tint;      // white point

float fmod2(float x, float y) { return x - y * floor(x / y); }
float smooth2(float e0, float e1, float x) { float t = clamp((x - e0) / (e1 - e0), 0.0, 1.0); return t * t * (3.0 - 2.0 * t); }
float3 toLin(float3 c) { return pow(c, float3(2.4)); }
float3 toSrgb(float3 c) { return pow(clamp(c, 0.0, 1.0), float3(1.0 / 2.4)); }

float3 phosphor(float2 px) {
    if (maskType < 0.5) return float3(1.0);
    float3 sel;
    if (maskType < 1.5) {
        float ph = floor(fmod2(px.x, pitch * 3.0) / pitch);
        sel = float3(ph < 0.5 ? 1.0 : 0.0, (ph > 0.5 && ph < 1.5) ? 1.0 : 0.0, ph > 1.5 ? 1.0 : 0.0);
    } else if (maskType < 2.5) {
        float slotH = pitch * 4.0;
        float cy = floor(px.y / slotH);
        float xo = px.x + fmod2(cy, 2.0) * pitch * 1.5;
        float ph = floor(fmod2(xo, pitch * 3.0) / pitch);
        sel = float3(ph < 0.5 ? 1.0 : 0.0, (ph > 0.5 && ph < 1.5) ? 1.0 : 0.0, ph > 1.5 ? 1.0 : 0.0);
        float inCell = fract(px.y / slotH);
        float gap = (inCell > 0.80 && fmod2(xo, pitch * 3.0) < pitch * 3.0) ? 0.0 : 1.0;
        sel *= gap;
    } else {
        float rowH = pitch * 1.0;
        float ry = floor(px.y / rowH);
        float xo = px.x + fmod2(ry, 2.0) * pitch * 1.5;
        float ph = floor(fmod2(xo, pitch * 3.0) / pitch);
        float2 cell = float2(fract(xo / pitch) - 0.5, fract(px.y / rowH) - 0.5);
        float dm = smooth2(0.62, 0.30, length(cell * float2(1.0, 1.0)));
        sel = float3(ph < 0.5 ? 1.0 : 0.0, (ph > 0.5 && ph < 1.5) ? 1.0 : 0.0, ph > 1.5 ? 1.0 : 0.0) * dm;
    }
    return sel * 3.0;
}

half4 main(float2 fc) {
    float2 uv = fc / outSize;
    float2 p = uv * 2.0 - 1.0;
    float2 q = p;
    q.x *= 1.0 + curve * q.y * q.y;
    q.y *= 1.0 + curve * 0.75 * q.x * q.x;
    float edge = smooth2(1.0, 0.985, max(abs(q.x), abs(q.y)));
    if (edge <= 0.0) return half4(0.0, 0.0, 0.0, 1.0);

    float2 s = (q * 0.5 + 0.5) * srcSize;
    float row = clamp(floor(s.y), 0.0, srcSize.y - 1.0);
    float fy = s.y - floor(s.y) - 0.5;           // -0.5 .. 0.5 from the row centre
    float other = clamp(row + (fy < 0.0 ? -1.0 : 1.0), 0.0, srcSize.y - 1.0);
    float d0 = abs(fy);
    float d1 = 1.0 - d0;

    float3 c0 = float3(0.0);
    float3 c1 = float3(0.0);
    float wsum = 0.0;
    float x0 = floor(s.x - 0.5);
    for (int i = -1; i <= 2; i++) {
        float tx = x0 + float(i);
        float d = (tx + 0.5) - s.x;
        float w = exp(-d * d / (2.0 * hsig * hsig));
        float cx = clamp(tx, 0.0, srcSize.x - 1.0) + 0.5;
        c0 += w * toLin(sample(src, float2(cx, row + 0.5)).rgb);
        c1 += w * toLin(sample(src, float2(cx, other + 0.5)).rgb);
        wsum += w;
    }
    c0 /= wsum;
    c1 /= wsum;
    float l0 = dot(c0, float3(0.2126, 0.7152, 0.0722));
    float l1 = dot(c1, float3(0.2126, 0.7152, 0.0722));
    float s0 = mix(beamMin, beamMax, sqrt(clamp(l0, 0.0, 1.0)));
    float s1 = mix(beamMin, beamMax, sqrt(clamp(l1, 0.0, 1.0)));
    float3 beam = c0 * exp(-d0 * d0 / (2.0 * s0 * s0)) + c1 * exp(-d1 * d1 / (2.0 * s1 * s1));

    // Halation: only the bright parts of the picture glow, and only a little, so sprites do not get a halo.
    float2 b = floor(s);
    float3 glow = float3(0.0);
    for (int k = 0; k < 8; k++) {
        float a = float(k) * 0.7853982;
        float2 o = float2(cos(a), sin(a));
        float2 n1 = clamp(b + floor(o * 2.0 + 0.5), float2(0.0), srcSize - 1.0) + 0.5;
        float2 n2 = clamp(b + floor(o * 5.0 + 0.5), float2(0.0), srcSize - 1.0) + 0.5;
        float3 g1 = toLin(sample(src, n1).rgb);
        float3 g2 = toLin(sample(src, n2).rgb);
        glow += max(g1 - 0.30, 0.0) * 0.10 + max(g2 - 0.30, 0.0) * 0.06;
    }

    // The phosphor pattern shows where the beam is strong. In dark areas it all but disappears, as on a real tube.
    float lum = dot(beam, float3(0.2126, 0.7152, 0.0722));
    float visible = maskDark + (1.0 - maskDark) * smooth2(0.03, 0.55, lum);
    float3 mask = mix(float3(1.0), phosphor(floor(fc)), maskStr * visible);
    float3 col = (beam + bloom * glow) * mask * bright * tint;
    float v = 1.0 - vign * dot(p, p) * 0.5;
    col *= clamp(v, 0.0, 1.0) * edge;
    float3 enc = toSrgb(col);
    enc = mix(enc, enc * enc * (3.0 - 2.0 * enc), contrast);
    return half4(half3(enc), 1.0);
}
""";
}
