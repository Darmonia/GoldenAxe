using System;
using System.IO;
using System.Linq;
using DTC.Core;
using NUnit.Framework;
using SkiaSharp;

namespace GoldenAxe.Tests;

[TestFixture, NonParallelizable]
public class InbetweenTests
{
    private const int TestAddress = 0x123456;
    private const int CanvasLeft = 24, CanvasTop = -55, CanvasWidth = 4, CanvasHeight = 2;
    private static readonly int s_axWalk = HeroDefinition.All[0].Moves.Walk;
    private ArcadeData m_data;
    private string m_folder, m_log, m_previousLog;
    private bool m_previousEnabled;

    [OneTimeSetUp]
    public void LoadArea() => m_data = new ArcadeData(ArcadeData.AssetDirectory, 0);

    [SetUp]
    public void SetUp()
    {
        m_folder = Directory.CreateTempSubdirectory("GoldenAxeInbetween-").FullName;
        m_log = Path.Combine(m_folder, "input.log");
        m_previousLog = InputTrace.Path;
        InputTrace.Path = m_log;
        m_previousEnabled = InbetweenSprites.Enabled;
        InbetweenSprites.Enabled = true;
    }

    [TearDown]
    public void TearDown()
    {
        m_data.Animations.Remove(TestAddress);
        InbetweenSprites.Enabled = m_previousEnabled;
        InputTrace.Path = m_previousLog;
        Directory.Delete(m_folder, recursive: true);
    }

    [Test]
    public void LoadsTheFirstManifestAndMatchesAllThreeLookupKeys()
    {
        var fallback = Directory.CreateDirectory(Path.Combine(m_folder, "fallback")).FullName;
        WriteAssets(fallback, TestAddress + 1);
        WriteAssets(m_folder, TestAddress);

        var sprites = Load(m_folder, fallback);

        Assert.That(sprites.TryGet(TestAddress, 0, 0, out var tween), Is.True);
        Assert.That((tween.Left, tween.Top, tween.Width), Is.EqualTo((CanvasLeft, CanvasTop, CanvasWidth)));
        Assert.That(sprites.TryGet(TestAddress, 1, 0, out _), Is.False);
        Assert.That(sprites.TryGet(TestAddress, 0, 1, out _), Is.False);
        Assert.That(sprites.TryGet(TestAddress + 1, 0, 0, out _), Is.False);
        AssertLog("inbetween: loaded 1 tweens");
    }

    [Test]
    public void SearchesTheNextDirectoryWhenTheFirstHasNoManifest()
    {
        WriteAssets(m_folder, TestAddress);
        var empty = Directory.CreateDirectory(Path.Combine(m_folder, "empty")).FullName;
        var sprites = Load(Path.Combine(m_folder, "absent"), empty, m_folder);
        Assert.That(sprites.TryGet(TestAddress, 0, 0, out _), Is.True);
        AssertLog("inbetween: loaded 1 tweens");
    }

    [Test]
    public void MissingManifestDisablesTheFeature()
    {
        Assert.That(Load(m_folder).TryGet(TestAddress, 0, 0, out _), Is.False);
        AssertLog("inbetween: off (no manifest)");
    }

    [Test]
    public void MissingPngDiscardsTheEntireManifest()
    {
        WriteAssets(m_folder, TestAddress, entries: """
            { "afterStep": 0, "file": "pose.png" }, { "afterStep": 1, "file": "missing.png" }
            """);
        Assert.That(Load(m_folder).TryGet(TestAddress, 0, 0, out _), Is.False);
        AssertLog("inbetween: off (missing PNG)");
    }

    [TestCase("{")]
    [TestCase("{\"version\":1,\"animations\":[{\"address\":\"0x123456\"}]}")]
    public void MalformedManifestDisablesTheFeatureWithOneDiagnostic(string json)
    {
        File.WriteAllText(Path.Combine(m_folder, "inbetween.json"), json);
        Assert.That(Load(m_folder).TryGet(TestAddress, 0, 0, out _), Is.False);
        AssertLog("inbetween: off (malformed manifest)");
    }

    [Test]
    public void DecodingFailureDisablesTheFeature()
    {
        WriteAssets(m_folder, TestAddress);
        File.WriteAllText(Path.Combine(m_folder, "pose.png"), "invalid PNG");
        Assert.That(Load(m_folder).TryGet(TestAddress, 0, 0, out _), Is.False);
        AssertLog("inbetween: off (invalid PNG or canvas size)");
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(5)]
    [TestCase(6)]
    [TestCase(255)]
    public void OnlyEligibleSecondHalfTicksSelectTheTween(int duration)
    {
        var game = GameWithTestStep(duration);
        WriteAssets(m_folder, TestAddress);
        var sprites = Load(m_folder);
        var animation = game.Hero.Animation;

        for (var tick = 0; tick < duration; tick++)
        {
            Assert.That(sprites.TryGet(animation, 0, out _),
                Is.EqualTo(duration != 255 && tick >= (duration + 1) / 2), $"step tick {tick}");
            animation.Tick();
        }
        Assert.That(sprites.TryGet(animation, 0, out _), Is.False);
    }

    [TestCase(false, 1)]
    [TestCase(true, 3)]
    public void ReversePaletteSelectsTheMostUsedPenAcrossBothSourceFramesAndSkipsUnknownColors(bool hasSources, int expectedPen)
    {
        var data = new ArcadeData(ArcadeData.AssetDirectory, 0);
        data.Palette[1] = data.Palette[2] = new Rgb(42, 17, 99);
        data.Palette[3] = new Rgb(27, 92, 156);
        data.Palette[4] = new Rgb(11, 21, 31);
        data.SpritePalette[HeroDefinition.All[0].Palette] = [4, 2, 1, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 4];
        if (hasSources)
        {
            data.Frames[0] = new SpriteFrame(0, 0, 5, 1, 0, 0);
            data.Frames[1] = new SpriteFrame(5, 0, 5, 1, 0, 0);
            byte[] atlas = [2, 2, 2, 3, 3, 1, 1, 1, 3, 3];
            atlas.CopyTo(data.SpritePens, 0);
            var step = data.Animations[s_axWalk][0];
            data.Animations[TestAddress] = [step with { Frame = 0 }, step with { Frame = 1 }];
        }
        WriteAssets(m_folder, TestAddress, entries: """{ "afterStep": 1, "file": "pose.png" }""", pixels:
        [
            new(42, 17, 99), new(27, 92, 156), new(11, 21, 31), new(42, 17, 99, 0),
            new(250, 251, 252), new(27, 92, 156, 128)
        ]);

        var sprites = InbetweenSprites.Load(data, m_folder);
        Assert.That(sprites.TryGet(TestAddress, 0, 1, out var tween), Is.True);
        Assert.That(tween.Pixels, Is.EqualTo(new InbetweenSprites.TweenPixel[] { new(0, 0, (byte)expectedPen), new(1, 0, 4) }));
        Assert.That(File.ReadLines(m_log).Count(line => line.EndsWith("inbetween: 2 pixels skipped (unknown colour)")), Is.EqualTo(1));
    }

    [Test]
    public void AreaZeroTweenUsesAreaThreeSpritePalette()
    {
        var areaThree = new ArcadeData(ArcadeData.AssetDirectory, 3);
        var palette = HeroDefinition.All[0].Palette;
        var source = m_data.SpritePalette[palette];
        var target = areaThree.SpritePalette[palette];
        var pen = Enumerable.Range(1, 14)
            .Where(p => source[p] != target[p])
            .First(p => source[1..15].Count(index => ToColor(index) == ToColor(source[p])) == 1);
        WriteAssets(m_folder, TestAddress, pixels: [ToColor(source[pen])]);
        var sprites = Load(m_folder);
        Assert.That(sprites.TryGet(TestAddress, 0, 0, out var tween), Is.True);
        Assert.That(tween.Pixels.Single().Pen, Is.EqualTo(pen));

        var game = GameWithTestStep(2, data: areaThree);
        var hero = game.Hero;
        hero.Facing = 1;
        hero.Animation.Tick();
        var screen = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, areaThree.Palette);
        new ArcadeRenderer(areaThree, sprites).Draw(screen, game, effects: false);

        var point = game.ProjectView(hero.X, hero.Z, hero.Y);
        var x = ArcadeRenderer.SnapSpriteCoordinate(point.X + CanvasLeft);
        var y = ArcadeRenderer.SnapSpriteCoordinate(point.Y + CanvasTop);
        Assert.That(screen.Pixels[y * screen.Width + x], Is.EqualTo(target[pen]));
    }

    [TestCase(1, 0)]
    [TestCase(-1, 0)]
    [TestCase(1, 1)]
    [TestCase(-1, 1)]
    public void HeroBodyUsesTweenAtTheMidpointWithTheRealFacingAndFrameFlip(int facing, int flags)
    {
        var game = GameWithTestStep(5, flags);
        var hero = game.Hero;
        hero.Facing = facing;
        WriteAssets(m_folder, TestAddress);
        var renderer = new ArcadeRenderer(m_data, Load(m_folder));
        var screen = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, m_data.Palette);

        hero.Animation.Tick();
        hero.Animation.Tick();
        renderer.Draw(screen, game, effects: false);
        var firstHalf = (byte[])screen.Pixels.Clone();
        InbetweenSprites.Enabled = false;
        renderer.Draw(screen, game, effects: false);
        Assert.That(screen.Pixels, Is.EqualTo(firstHalf));

        hero.Animation.Tick();
        renderer.Draw(screen, game, effects: false);
        var original = (byte[])screen.Pixels.Clone();
        InbetweenSprites.Enabled = true;
        renderer.Draw(screen, game, effects: false);

        var point = game.ProjectView(hero.X, hero.Z, hero.Y);
        var step = hero.Animation.Current;
        var flip = (flags != 0) ^ (facing < 0);
        var x = ArcadeRenderer.SnapSpriteCoordinate(point.X + step.Dx * facing + (flip ? -(CanvasLeft - step.Dx) - 1 : CanvasLeft - step.Dx));
        var y = ArcadeRenderer.SnapSpriteCoordinate(point.Y + CanvasTop);
        var offset = y * screen.Width + x;
        var direction = flip ? -1 : 1;
        var (first, second) = Ink();
        Assert.That(screen.Pixels[offset], Is.EqualTo(first));
        Assert.That(screen.Pixels[offset + 2 * direction], Is.EqualTo(second));
        Assert.That(screen.Pixels[offset + direction], Is.EqualTo(original[offset + direction]), "A transparent pixel leaves the background visible.");
        Assert.That(screen.Pixels.SequenceEqual(original), Is.False);

        hero.Flash = 1;
        renderer.Draw(screen, game, effects: false);
        var flashed = (byte[])screen.Pixels.Clone();
        InbetweenSprites.Enabled = false;
        renderer.Draw(screen, game, effects: false);
        Assert.That(screen.Pixels, Is.EqualTo(flashed), "The flash still uses the real frame.");
    }

    [Test]
    public void TwoMinutesOfScriptedSimulationAreByteIdenticalWithTweensOnAndOff()
    {
        WriteAssets(m_folder, s_axWalk);
        var sprites = Load(m_folder);
        const int ticks = 2 * 60 * 60;
        var disabled = Run(false);
        var enabled = Run(true);

        Assert.That(enabled.TickCount, Is.EqualTo(ticks));
        Assert.That(enabled.EnemySeen, Is.True);
        Assert.That(enabled.WalkFrame, Is.Not.Null);
        Assert.That(disabled.WalkFrame, Is.Not.Null);
        Assert.That(enabled.WalkFrame.SequenceEqual(disabled.WalkFrame), Is.False, "The run must actually display a tween.");
        Assert.That(enabled.Simulation.SequenceEqual(disabled.Simulation), Is.True,
            "Tick count, hero X/Z/health and enemy health sums must match byte for byte at every tick.");

        (int TickCount, bool EnemySeen, byte[] WalkFrame, byte[] Simulation) Run(bool useTweens)
        {
            InbetweenSprites.Enabled = useTweens;
            var game = new Game(m_data, random: new Random(297), difficulty: Difficulty.Easy);
            var renderer = new ArcadeRenderer(m_data, sprites);
            var screen = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, m_data.Palette);
            using var stream = new MemoryStream();
            using var states = new BinaryWriter(stream);
            byte[] walkFrame = null;
            var enemySeen = false;
            for (var tick = 0; tick < ticks; tick++)
            {
                var input = tick < ticks - 600
                    ? new GameInput(X: tick % 80 < 40 ? 1 : -1)
                    : new GameInput(X: 1, Attack: tick % 20 == 0, Jump: tick % 53 == 0, Magic: tick == ticks - 90);
                game.Tick(input);
                var hero = game.Hero;
                var enemyHealth = game.Actors.Where(actor => actor.IsEnemy).Sum(actor => actor.Health);
                enemySeen |= enemyHealth > 0;
                states.Write(game.TickCount);
                states.Write(hero.X);
                states.Write(hero.Z);
                states.Write(hero.Health);
                states.Write(enemyHealth);

                var animation = hero.Animation;
                var capture = walkFrame == null && animation.Address == s_axWalk && animation.Index == 0 &&
                    animation.StepTicks >= (animation.Current.Duration + 1) / 2;
                if (capture || tick % 60 == 0)
                    renderer.Draw(screen, game);
                if (capture)
                    walkFrame = (byte[])screen.Pixels.Clone();
            }
            return (game.TickCount, enemySeen, walkFrame, stream.ToArray());
        }
    }

    private Game GameWithTestStep(int duration, int flags = 0, ArcadeData data = null)
    {
        data ??= m_data;
        var step = data.Animations[s_axWalk][0] with { Duration = duration, Dx = 6, Dy = -5, Flags = flags };
        data.Animations[TestAddress] = [step];
        var game = new Game(data, random: new Random(1));
        game.Hero.Animation.Play(TestAddress);
        return game;
    }

    private InbetweenSprites Load(params string[] directories) => InbetweenSprites.Load(m_data, directories);

    private (byte First, byte Second) Ink()
    {
        var colors = m_data.SpritePalette[HeroDefinition.All[0].Palette][1..15].Distinct().Take(2).ToArray();
        return (colors[0], colors[1]);
    }

    private void WriteAssets(string directory, int address, string entries = """{ "afterStep": 0, "file": "pose.png" }""", SKColor[] pixels = null)
    {
        var (first, second) = Ink();
        pixels ??= [ToColor(first), SKColors.Transparent, ToColor(second)];
        using var image = new SKBitmap(CanvasWidth, CanvasHeight);
        image.Erase(SKColors.Transparent);
        for (var i = 0; i < pixels.Length; i++)
            image.SetPixel(i % CanvasWidth, i / CanvasWidth, pixels[i]);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        using (var file = File.Create(Path.Combine(directory, "pose.png")))
            png.SaveTo(file);
        File.WriteAllText(Path.Combine(directory, "inbetween.json"), $$"""
            { "version": 1, "animations": [{
              "address": "0x{{address:x}}", "hero": 0,
              "canvasLeft": {{CanvasLeft}}, "canvasTop": {{CanvasTop}}, "canvasWidth": {{CanvasWidth}}, "canvasHeight": {{CanvasHeight}},
              "tweens": [{{entries}}]
            }] }
            """);
    }

    private SKColor ToColor(byte index)
    {
        var rgb = m_data.Palette[index];
        return new SKColor(rgb.R, rgb.G, rgb.B);
    }

    private void AssertLog(string message)
    {
        var lines = File.ReadLines(m_log).Where(line => line.Contains("inbetween:")).ToArray();
        Assert.That(lines, Has.Length.EqualTo(1));
        Assert.That(lines[0], Does.EndWith(message));
    }
}
