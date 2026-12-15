using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using SkiaSharp;

namespace GoldenAxe;

internal sealed class InbetweenSprites
{
    private static readonly Lazy<ArcadeData> s_areaZero = new(() => new ArcadeData(ArcadeData.AssetDirectory, 0));
    private static readonly Lazy<InbetweenSprites> s_default = new(() => new(LoadSource(DefaultDirectories()), () => s_areaZero.Value));
    private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly Dictionary<(int Address, int Hero, int Step), Tween> m_tweens = new();

    internal static bool Enabled { get; set; } = true;

    internal sealed record Tween(int Left, int Top, int Width, TweenPixel[] Pixels);
    internal readonly record struct TweenPixel(int X, int Y, byte Pen);
    private sealed record SourceTween(int Left, int Top, int Width, SKColor[] Pixels);

    private InbetweenSprites(Dictionary<(int Address, int Hero, int Step), SourceTween> source, Func<ArcadeData> getAreaZero)
    {
        if (source.Count == 0)
            return;

        var data = getAreaZero();
        var skipped = 0;
        foreach (var (key, image) in source)
        {
            var colors = ReversePalette(data, key.Address, key.Hero, key.Step);
            var pixels = new List<TweenPixel>();
            for (var offset = 0; offset < image.Pixels.Length; offset++)
            {
                var color = image.Pixels[offset];
                if (color.Alpha != 255)
                    continue;
                if (colors.TryGetValue(color, out var pen))
                    pixels.Add(new TweenPixel(offset % image.Width, offset / image.Width, pen));
                else
                    skipped++;
            }
            if (pixels.Count != 0)
                m_tweens.Add(key, new Tween(image.Left, image.Top, image.Width, pixels.ToArray()));
        }
        if (skipped > 0)
            InputTrace.Write($"inbetween: {skipped} pixels skipped (unknown colour)");
    }

    internal static InbetweenSprites LoadDefault() => s_default.Value;

    internal static InbetweenSprites Load(ArcadeData areaZero, params string[] directories) =>
        new(LoadSource(directories), () => areaZero);

    internal bool TryGet(int address, int hero, int stepIndex, out Tween tween) =>
        m_tweens.TryGetValue((address, hero, stepIndex), out tween);

    internal bool TryGet(Animation animation, int hero, out Tween tween)
    {
        var duration = animation.Current.Duration;
        if (Enabled && duration >= 2 && duration != 255 && animation.StepTicks >= (duration + 1) / 2)
            return TryGet(animation.Address, hero, animation.Index, out tween);
        tween = null;
        return false;
    }

    private static Dictionary<SKColor, byte> ReversePalette(ArcadeData data, int address, int hero, int step)
    {
        Span<int> counts = stackalloc int[16];
        counts.Clear();
        if (data.Animations.TryGetValue(address, out var steps) && step < steps.Length)
        {
            CountFramePens(data, steps[step].Frame, counts);
            CountFramePens(data, steps[(step + 1) % steps.Length].Frame, counts);
        }

        var spritePalette = data.SpritePalette[HeroDefinition.All[hero].Palette];
        var colors = new Dictionary<SKColor, byte>();
        for (byte pen = 1; pen <= 14; pen++)
        {
            var color = data.Palette[spritePalette[pen]];
            var rgb = new SKColor(color.R, color.G, color.B);
            if (!colors.TryGetValue(rgb, out var previous) || counts[pen] > counts[previous])
                colors[rgb] = pen;
        }
        return colors;
    }

    private static void CountFramePens(ArcadeData data, int frameIndex, Span<int> counts)
    {
        if ((uint)frameIndex >= data.Frames.Length)
            return;

        var frame = data.Frames[frameIndex];
        for (var y = 0; y < frame.Height; y++)
        {
            var offset = (frame.Y + y) * data.SpriteStride + frame.X;
            for (var x = 0; x < frame.Width; x++)
                counts[data.SpritePens[offset + x]]++;
        }
    }

    private static IEnumerable<string> DefaultDirectories()
    {
        yield return Path.Combine(ArcadeData.AssetDirectory, "inbetween");
        yield return Path.Combine(ArcadeData.LocalAssetDirectory, "inbetween");
    }

    private static Dictionary<(int Address, int Hero, int Step), SourceTween> LoadSource(IEnumerable<string> directories)
    {
        try
        {
            foreach (var directory in directories)
            {
                var path = Path.Combine(directory, "inbetween.json");
                if (!File.Exists(path))
                    continue;

                var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), s_json);
                if (manifest?.Version != 1 || manifest.Animations == null)
                    throw new JsonException();

                var source = new Dictionary<(int, int, int), SourceTween>();
                foreach (var entry in manifest.Animations)
                {
                    if (entry == null || !TryParseAddress(entry.Address, out var address) ||
                        (uint)entry.Hero >= HeroDefinition.All.Length || entry.CanvasWidth <= 0 || entry.CanvasHeight <= 0 || entry.Tweens == null)
                        throw new JsonException();

                    foreach (var tween in entry.Tweens)
                    {
                        if (tween?.File == null || tween.AfterStep < 0 || tween.File.IndexOfAny(['/', '\\', ':']) >= 0 ||
                            !string.Equals(Path.GetExtension(tween.File), ".png", StringComparison.OrdinalIgnoreCase))
                            throw new JsonException();

                        var imagePath = Path.Combine(directory, tween.File);
                        if (!File.Exists(imagePath))
                            return Off("missing PNG");
                        using var bitmap = SKBitmap.Decode(imagePath);
                        if (bitmap == null || bitmap.Width != entry.CanvasWidth || bitmap.Height != entry.CanvasHeight)
                            return Off("invalid PNG or canvas size");

                        if (!source.TryAdd((address, entry.Hero, tween.AfterStep),
                                new SourceTween(entry.CanvasLeft, entry.CanvasTop, bitmap.Width, bitmap.Pixels)))
                            throw new JsonException();
                    }
                }

                if (source.Count == 0)
                    return Off("no tweens");
                InputTrace.Write($"inbetween: loaded {source.Count} tweens");
                return source;
            }
            return Off("no manifest");
        }
        catch (JsonException)
        {
            return Off("malformed manifest");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return Off("assets unreadable");
        }
    }

    private static bool TryParseAddress(string value, out int address)
    {
        var hex = value.AsSpan();
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            hex = hex[2..];
        return int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address) && address > 0;
    }

    private static Dictionary<(int Address, int Hero, int Step), SourceTween> Off(string reason)
    {
        InputTrace.Write($"inbetween: off ({reason})");
        return new();
    }

    private sealed class Manifest
    {
        public required int Version { get; init; }
        public required ManifestAnimation[] Animations { get; init; }
    }

    private sealed class ManifestAnimation
    {
        public required string Address { get; init; }
        public required int Hero { get; init; }
        public required int CanvasLeft { get; init; }
        public required int CanvasTop { get; init; }
        public required int CanvasWidth { get; init; }
        public required int CanvasHeight { get; init; }
        public required ManifestTween[] Tweens { get; init; }
    }

    private sealed class ManifestTween
    {
        public required int AfterStep { get; init; }
        public required string File { get; init; }
    }
}
