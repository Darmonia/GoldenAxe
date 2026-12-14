// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
//
// If you modify the code, please retain this copyright header,
// and consider contributing back to the repository or letting us know
// about your modifications. Your contributions are valued!
//
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia.Input;
using NUnit.Framework;

namespace GoldenAxe.Tests;

/// <summary>
/// The co-op flow around the game: joining on the hero screen, routing each device to its player,
/// pulling a controller out mid-game, and saving a two-player checkpoint.
/// </summary>
[TestFixture]
[NonParallelizable]
public class CoopCampaignTests
{
    private const int PadA = 11, PadB = 12, PadC = 13;
    private string m_folder;
    private string m_file;
    private SaveGameStore m_store;
    private Campaign m_campaign;

    [SetUp]
    public void SetUp()
    {
        m_folder = Path.Combine(Path.GetTempPath(), "GoldenAxeCoopTests-" + Guid.NewGuid().ToString("N"));
        m_file = Path.Combine(m_folder, "save.json");
        m_store = new SaveGameStore(m_file);
        m_campaign = new Campaign(sound: false, m_store);
        // Skip the studio intro, leaving the title screen waiting for a key.
        for (var i = 0; i <= Campaign.IntroDurationTicks / 6; i++)
            m_campaign.Update(0.1);
    }

    [TearDown]
    public void TearDown()
    {
        m_campaign.Dispose();
        if (Directory.Exists(m_folder))
            Directory.Delete(m_folder, recursive: true);
    }

    private T Field<T>(string name) => (T)typeof(Campaign).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(m_campaign);
    private Game Game => Field<Game>("m_game");
    private HeroSelection Selection => Field<HeroSelection>("m_selection");

    private void Tap(int pad, Key key)
    {
        m_campaign.SetGamepadKey(pad, key, true);
        m_campaign.SetGamepadKey(pad, key, false);
        m_campaign.Update(1.0 / 60);
    }

    private void Run(double seconds)
    {
        for (var t = 0.0; t < seconds; t += 1.0 / 60)
            m_campaign.Update(1.0 / 60);
    }

    // Pad A starts the game; pad B joins with Start. Each then confirms a hero. Returns once play begins.
    private void StartTwoPlayerGame(int firstHero = 0, int secondHero = 2)
    {
        Tap(PadA, Key.LeftCtrl);
        Assert.That(Selection, Is.Not.Null);
        Tap(PadB, Key.P);
        ChooseHero(PadA, firstHero);
        Assert.That(Selection, Is.Not.Null, "Player two still has to choose.");
        ChooseHero(PadB, secondHero);
        Run(2);
        Assert.That(Selection, Is.Null);
        Assert.That(Game.IsCoop, Is.True);
        // Play through the forest opening scene.
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            Tap(PadA, Key.LeftCtrl);
            Run(2);
        }
        Assert.That(Game.Opening, Is.Null);
    }

    private void ChooseHero(int pad, int hero)
    {
        for (var turns = 0; Selection.Hero != hero && turns < 6; turns++)
        {
            m_campaign.SetGamepadKey(pad, Key.Right, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(pad, Key.Right, false);
            m_campaign.Update(1.0 / 60);
        }
        Assert.That(Selection.Hero, Is.EqualTo(hero));
        var before = Selection;
        Tap(pad, Key.LeftCtrl);
        // The skull turns, holds and fades before handing over; wait for that rather than guessing.
        for (var i = 0; i < 40 && ReferenceEquals(Selection, before); i++)
            Run(0.25);
    }

    [Test]
    public void SecondDeviceJoinsOnTheHeroScreenAndBothPlayersChooseDifferentHeroes()
    {
        StartTwoPlayerGame(0, 2);
        Assert.That(Game.Players.Select(p => Array.IndexOf(HeroDefinition.All, p.Character)), Is.EqualTo(new[] { 0, 2 }));
    }

    [Test]
    public void SecondPlayerCannotPickTheHeroPlayerOneTook()
    {
        Tap(PadA, Key.LeftCtrl);
        Tap(PadB, Key.P);
        ChooseHero(PadA, 1);
        Assert.That(Selection.Hero, Is.Not.EqualTo(1));
        // Even a move that would land on the taken hero skips over it.
        for (var i = 0; i < 6; i++)
        {
            m_campaign.SetGamepadKey(PadB, Key.Left, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(PadB, Key.Left, false);
            m_campaign.Update(1.0 / 60);
            Assert.That(Selection.Hero, Is.Not.EqualTo(1));
        }
    }

    [Test]
    public void StartPressedOnTheSameDeviceDoesNotAddAPlayer()
    {
        Tap(PadA, Key.LeftCtrl);
        Tap(PadA, Key.P);
        ChooseHero(PadA, 0);
        Run(2);
        Assert.That(Selection, Is.Null);
        Assert.That(Game.IsCoop, Is.False);
        Assert.That(Field<bool>("m_coop"), Is.False);
    }

    [Test]
    public void SoloPlayDriveHeroWithEitherDeviceAsBefore()
    {
        m_campaign.SetKey(Key.LeftCtrl, true);
        m_campaign.SetKey(Key.LeftCtrl, false);
        ChooseHeroSolo();
        Assert.That(Game.IsCoop, Is.False);
        var hero = Game.Hero;
        var x = hero.X;
        m_campaign.SetGamepadKey(PadC, Key.Right, true);
        Run(1);
        m_campaign.SetGamepadKey(PadC, Key.Right, false);
        Assert.That(hero.X, Is.GreaterThan(x), "Any gamepad can drive the solo hero.");
    }

    private void ChooseHeroSolo()
    {
        m_campaign.SetKey(Key.LeftCtrl, true);
        m_campaign.SetKey(Key.LeftCtrl, false);
        m_campaign.Update(1.0 / 60);
        Run(2);
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            m_campaign.SetKey(Key.LeftCtrl, true);
            m_campaign.SetKey(Key.LeftCtrl, false);
            Run(2);
        }
    }

    [Test]
    public void EachControllerDrivesOnlyItsOwnHero()
    {
        StartTwoPlayerGame();
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        var (oneX, twoX) = (one.X, two.X);
        m_campaign.SetGamepadKey(PadA, Key.Right, true);
        Run(0.5);
        m_campaign.SetGamepadKey(PadA, Key.Right, false);
        Assert.That(one.X, Is.GreaterThan(oneX));
        Assert.That(two.X, Is.EqualTo(twoX));

        var (oneAfter, twoZ) = (one.X, two.Z);
        m_campaign.SetGamepadKey(PadB, Key.Down, true);
        Run(0.3);
        m_campaign.SetGamepadKey(PadB, Key.Down, false);
        Assert.That(two.Z, Is.Not.EqualTo(twoZ));
        Assert.That(one.X, Is.EqualTo(oneAfter));
    }

    [Test]
    public void AHeldKeyOnOnePadDoesNotBlockTheSameKeyOnTheOtherPad()
    {
        StartTwoPlayerGame();
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        m_campaign.SetGamepadKey(PadA, Key.Right, true);
        m_campaign.SetGamepadKey(PadB, Key.Right, true);
        var (oneX, twoX) = (one.X, two.X);
        Run(0.3);
        Assert.That(one.X, Is.GreaterThan(oneX));
        Assert.That(two.X, Is.GreaterThan(twoX));
        // Releasing one pad stops only its own hero.
        m_campaign.SetGamepadKey(PadA, Key.Right, false);
        Run(0.1);
        var (oneStopped, twoMoving) = (one.X, two.X);
        Run(0.3);
        Assert.That(one.X, Is.EqualTo(oneStopped));
        Assert.That(two.X, Is.GreaterThan(twoMoving));
        m_campaign.SetGamepadKey(PadB, Key.Right, false);
    }

    [Test]
    public void KeyboardIsIgnoredWhenBothPlayersHaveControllers()
    {
        StartTwoPlayerGame();
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        var (oneX, twoX) = (one.X, two.X);
        m_campaign.SetKey(Key.Right, true);
        Run(0.3);
        m_campaign.SetKey(Key.Right, false);
        Assert.That(one.X, Is.EqualTo(oneX));
        Assert.That(two.X, Is.EqualTo(twoX));
    }

    [Test]
    public void KeyboardAndPadCanPlayTogether()
    {
        // The keyboard starts the game, so it is player one; the pad joins as player two.
        m_campaign.SetKey(Key.LeftCtrl, true);
        m_campaign.SetKey(Key.LeftCtrl, false);
        m_campaign.Update(1.0 / 60);
        Tap(PadB, Key.P);
        Assert.That(Field<bool>("m_coop"), Is.True);
        ChooseWith(() => { m_campaign.SetKey(Key.LeftCtrl, true); m_campaign.SetKey(Key.LeftCtrl, false); });
        ChooseWith(() => Tap(PadB, Key.LeftCtrl));
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            m_campaign.SetKey(Key.LeftCtrl, true);
            m_campaign.SetKey(Key.LeftCtrl, false);
            Run(2);
        }
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        var (oneX, twoX) = (one.X, two.X);
        m_campaign.SetKey(Key.Right, true);
        Run(0.3);
        m_campaign.SetKey(Key.Right, false);
        Assert.That(one.X, Is.GreaterThan(oneX));
        Assert.That(two.X, Is.EqualTo(twoX));
    }

    private void ChooseWith(Action confirm)
    {
        confirm();
        Run(2);
    }

    [Test]
    public void UnpluggingAPadPausesUntilAnotherDeviceTakesOver()
    {
        StartTwoPlayerGame();
        var pause = Field<PauseScreen>("m_pause");
        var two = Game.Players[1].Hero;
        m_campaign.SetGamepadKey(PadB, Key.Right, true);
        m_campaign.GamepadConnectionChanged(PadB, connected: false);
        Run(0.1);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.True, "The game waits for the missing controller.");
        var frozen = two.X;
        Run(0.5);
        Assert.That(two.X, Is.EqualTo(frozen));

        // Player one's pad cannot take over its own partner's slot; a new device can.
        Tap(PadA, Key.LeftCtrl);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.True);
        Tap(PadC, Key.LeftCtrl);
        Run(0.1);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.False);
        // The stale held "right" from the unplugged pad did not stick.
        var resumed = two.X;
        Run(0.5);
        Assert.That(two.X, Is.EqualTo(resumed));
        m_campaign.SetGamepadKey(PadC, Key.Right, true);
        Run(0.3);
        m_campaign.SetGamepadKey(PadC, Key.Right, false);
        Assert.That(two.X, Is.GreaterThan(resumed));
    }

    [Test]
    public void CoopCheckpointSurvivesSaveAndLoadAndWaitsForTheSecondController()
    {
        StartTwoPlayerGame(1, 2);
        m_campaign.SetGamepadKey(PadA, Key.F5, true);
        m_campaign.SetGamepadKey(PadA, Key.F5, false);
        Assert.That(File.Exists(m_file), Is.True);
        var saved = m_store.Load()!;
        Assert.That(saved.Partner, Is.Not.Null);
        // Pretend the second hero arrived in this area carrying more.
        Assert.That(m_store.Save(saved with { Partner = new PlayerCheckpoint(2, 30, 1, 3) }), Is.True);

        // Player two's pad is gone when F9 restores both players: that slot waits for a controller.
        m_campaign.GamepadConnectionChanged(PadB, connected: false);
        m_campaign.SetGamepadKey(PadA, Key.F9, true);
        m_campaign.SetGamepadKey(PadA, Key.F9, false);
        m_campaign.Update(1.0 / 60);
        Assert.That(Game.IsCoop, Is.True);
        Assert.That(Game.Players.Select(p => p.Character), Is.EqualTo(new[] { HeroDefinition.All[1], HeroDefinition.All[2] }));
        Assert.That(Game.Players[1].Potions, Is.EqualTo(3));
        Run(0.1);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.True);
        Tap(PadC, Key.LeftCtrl);
        Run(0.1);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.False);
    }

    [Test]
    public void LoadingASaveKeepsTheOtherPlayersController()
    {
        // The pad starts the game as player one; the keyboard joins as player two.
        Tap(PadA, Key.LeftCtrl);
        m_campaign.SetKey(Key.P, true);
        m_campaign.SetKey(Key.P, false);
        Assert.That(Field<bool>("m_coop"), Is.True);
        Assert.That(m_store.Save(new AreaCheckpoint(0, 0, Game.MaxHeroHealth, 2, 1) { Partner = new PlayerCheckpoint(2, Game.MaxHeroHealth, 2, 1) }), Is.True);
        m_campaign.GamepadConnectionChanged(PadA, connected: false);
        m_campaign.SetKey(Key.F9, true);
        m_campaign.SetKey(Key.F9, false);
        m_campaign.Update(1.0 / 60);
        Assert.That(Game.IsCoop, Is.True);
        Run(0.1);
        Assert.That(Field<PauseScreen>("m_pause").Paused, Is.True, "Player one's slot is empty.");
        Tap(PadC, Key.LeftCtrl);
        Run(2);
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            Tap(PadC, Key.LeftCtrl);
            Run(2);
        }
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        var (oneX, twoX) = (one.X, two.X);
        m_campaign.SetKey(Key.Right, true);
        Run(0.4);
        m_campaign.SetKey(Key.Right, false);
        Assert.That(two.X, Is.GreaterThan(twoX), "The keyboard is still player two.");
        Assert.That(one.X, Is.EqualTo(oneX));
    }

    [Test]
    public void APlayerWhoIsOutSitsOutTheCamp()
    {
        var data = new ArcadeData(ArcadeData.AssetDirectory, 0);
        var game = new Game(data, 0, new Random(5), partner: 1);
        var (one, two) = (game.Players[0], game.Players[1]);
        two.Out = true;
        two.Hero.Health = 0;
        typeof(Game).GetProperty(nameof(Game.Complete))!.SetValue(game, true);
        game.StartCamp();
        Assert.That(game.IsCamp, Is.True);
        Assert.That(one.Hero.State, Is.EqualTo(FighterState.Sleeping));
        Assert.That(two.Hero.State, Is.Not.EqualTo(FighterState.Sleeping));
        for (var i = 0; i < 500; i++)
            game.TickPlayers([default, new GameInput(X: 1, Attack: true)]);
        Assert.That(two.Hero.State, Is.Not.EqualTo(FighterState.GettingUp));
        Assert.That(two.Hero.Health, Is.Zero);
    }

    [Test]
    public void SoloSavesStayInTheOriginalFormatAndCoopSavesAreVersionTwo()
    {
        var solo = new AreaCheckpoint(1, 2, 30, 1, 3);
        Assert.That(m_store.Save(solo), Is.True);
        StringAssert.Contains("\"Version\":1", File.ReadAllText(m_file));
        StringAssert.DoesNotContain("Partner", File.ReadAllText(m_file));
        Assert.That(m_store.Load(), Is.EqualTo(solo));

        var pair = new AreaCheckpoint(2, 0, Game.MaxHeroHealth, 2, 1) { Partner = new PlayerCheckpoint(2, 12, 0, 2) };
        Assert.That(m_store.Save(pair), Is.True);
        StringAssert.Contains("\"Version\":2", File.ReadAllText(m_file));
        var loaded = m_store.Load();
        Assert.That(loaded, Is.EqualTo(pair));
        Assert.That(loaded!.Partner, Is.EqualTo(pair.Partner));
    }

    [Test]
    public void CoopSavesKeepTheDifficultyAndItsLargerEasyHealthBars()
    {
        var easy = new AreaCheckpoint(1, 0, 48, 2, 1, Difficulty.Easy) { Partner = new PlayerCheckpoint(2, 48, 2, 1) };
        Assert.That(m_store.Save(easy), Is.True);
        Assert.That(m_store.Load(), Is.EqualTo(easy));
        Assert.That(m_store.Load()!.Partner, Is.EqualTo(easy.Partner));

        var hard = new AreaCheckpoint(1, 0, 20, 2, 1, Difficulty.Hard) { Partner = new PlayerCheckpoint(1, 12, 1, 1) };
        Assert.That(m_store.Save(hard), Is.True);
        Assert.That(m_store.Load(), Is.EqualTo(hard));

        // A hard (or arcade) save cannot claim an easy-sized health bar for either player.
        File.WriteAllText(m_file, "{\"Version\":2,\"Area\":0,\"Hero\":0,\"Health\":48,\"Lives\":2,\"Potions\":1,\"Partner\":{\"Hero\":2,\"Health\":12,\"Lives\":2,\"Potions\":1},\"Difficulty\":2}");
        Assert.That(m_store.Load(), Is.Null);
        File.WriteAllText(m_file, "{\"Version\":2,\"Area\":0,\"Hero\":0,\"Health\":12,\"Lives\":2,\"Potions\":1,\"Partner\":{\"Hero\":2,\"Health\":48,\"Lives\":2,\"Potions\":1}}");
        Assert.That(m_store.Load(), Is.Null);
    }

    [TestCase("{\"Version\":2,\"Area\":0,\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1}")]
    [TestCase("{\"Version\":2,\"Area\":0,\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1,\"Partner\":{\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1}}")]
    [TestCase("{\"Version\":2,\"Area\":0,\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1,\"Partner\":{\"Hero\":9,\"Health\":36,\"Lives\":2,\"Potions\":1}}")]
    [TestCase("{\"Version\":3,\"Area\":0,\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1}")]
    [TestCase("{\"Version\":2147483648,\"Area\":0,\"Hero\":0,\"Health\":36,\"Lives\":2,\"Potions\":1}")]
    [TestCase("{\"Version\":99999999999999999999999999,\"Area\":0}")]
    [TestCase("{\"Version\":[]}")]
    [TestCase("{\"Version\":\"2\"}")]
    [TestCase("[]")]
    public void DamagedOrDuplicatedCoopSavesAreRejectedWithoutThrowing(string json)
    {
        Directory.CreateDirectory(m_folder);
        File.WriteAllText(m_file, json);
        Assert.That(m_store.Load(), Is.Null);
    }
}
