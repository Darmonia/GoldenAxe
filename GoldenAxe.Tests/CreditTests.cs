// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
// If you modify the code, please retain this copyright header.
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia.Input;
using NUnit.Framework;

namespace GoldenAxe.Tests;

/// <summary>Coins: insert with 5 / the right bumper; Start from an eliminated player (or after a game over) spends one.</summary>
[TestFixture]
[NonParallelizable]
public class CreditTests
{
    private const int PadA = 41, PadB = 42;
    private string m_folder;
    private Campaign m_campaign;

    [SetUp]
    public void SetUp()
    {
        m_folder = Path.Combine(Path.GetTempPath(), "GoldenAxeCredits-" + Guid.NewGuid().ToString("N"));
        m_campaign = new Campaign(sound: false, new SaveGameStore(Path.Combine(m_folder, "save.json")));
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
    private bool OnTitle => Field<double?>("m_titleSeconds").HasValue;
    private bool Paused => Field<PauseScreen>("m_pause").Paused;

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

    private void StartSoloGame()
    {
        Tap(PadA, Key.LeftCtrl);
        Assert.That(Selection, Is.Not.Null);
        Tap(PadA, Key.LeftCtrl);
        for (var i = 0; i < 40 && Selection != null; i++)
            Run(0.25);
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            Tap(PadA, Key.LeftCtrl);
            Run(2);
        }
        Assert.That(Game.Opening, Is.Null);
        Run(1);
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
        var before = Selection;
        Tap(pad, Key.LeftCtrl);
        for (var i = 0; i < 40 && ReferenceEquals(Selection, before); i++)
            Run(0.25);
    }

    // Pad A starts the game; pad B joins with Start. Each then confirms a hero.
    private void StartCoopGame()
    {
        Tap(PadA, Key.LeftCtrl);
        Tap(PadB, Key.P);
        ChooseHero(PadA, 0);
        ChooseHero(PadB, 2);
        Run(2);
        Assert.That(Game.IsCoop, Is.True);
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            Tap(PadA, Key.LeftCtrl);
            Run(2);
        }
        Assert.That(Game.Opening, Is.Null);
        Run(1);
    }

    private void Eliminate(Player player)
    {
        player.Lives = 0;
        player.Hero.Health = 0;
        typeof(Game).GetMethod("Die", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Game, [player.Hero]);
    }

    [Test]
    public void TheCreditKeyAddsCoinsUpToNineAndDoesNothingElse()
    {
        StartSoloGame();
        var ticks = Game.TickCount;
        for (var i = 0; i < 12; i++)
            Tap(PadA, Campaign.CreditKey);
        Assert.That(m_campaign.Credits, Is.EqualTo(Campaign.MaxCredits));
        Assert.That(Paused, Is.False, "A coin is not a pause.");
        Assert.That(Game.TickCount, Is.GreaterThan(ticks), "The game keeps running.");
        Assert.That(Game.Players, Has.Count.EqualTo(1));
        Assert.That(m_campaign.Notice, Does.Contain("MAX"));
    }

    [Test]
    public void AHeldCreditButtonCountsOnce()
    {
        StartSoloGame();
        m_campaign.SetGamepadKey(PadA, Campaign.CreditKey, true);
        m_campaign.SetGamepadKey(PadA, Campaign.CreditKey, true);
        m_campaign.SetGamepadKey(PadA, Campaign.CreditKey, true);
        m_campaign.SetGamepadKey(PadA, Campaign.CreditKey, false);
        Assert.That(m_campaign.Credits, Is.EqualTo(1));
    }

    [Test]
    public void ACoinOnTheTitleScreenDoesNotStartTheGame()
    {
        Assert.That(OnTitle, Is.True);
        m_campaign.SetKey(Campaign.CreditKey, true);
        m_campaign.SetKey(Campaign.CreditKey, false);
        m_campaign.Update(1.0 / 60);
        Assert.That(m_campaign.Credits, Is.EqualTo(1));
        Assert.That(OnTitle, Is.True, "Only a real button starts the game.");
        Assert.That(Selection, Is.Null);
    }

    [Test]
    public void WithoutCreditsAGameOverGoesBackToTheTitleAsBefore()
    {
        StartSoloGame();
        var game = Game;
        Eliminate(game.Players[0]);
        Run(2);
        Assert.That(game.GameOver, Is.True);
        Run(5);
        Assert.That(OnTitle || Selection != null, Is.True);
        Assert.That(Game, Is.Not.SameAs(game));
    }

    [Test]
    public void ACreditAndStartContinueTheGameInPlaceWithFullHealthAndLives()
    {
        StartSoloGame();
        var game = Game;
        Tap(PadA, Campaign.CreditKey);
        var one = game.Players[0];
        Eliminate(one);
        Run(2);
        Assert.That(game.GameOver, Is.True);
        Run(8);
        Assert.That(Game, Is.SameAs(game), "With a credit the game over waits for a continue.");
        Assert.That(game.GameOver, Is.True);

        Tap(PadA, Key.P);
        Assert.That(m_campaign.Credits, Is.Zero);
        Assert.That(Game, Is.SameAs(game));
        Assert.That(game.GameOver, Is.False);
        Assert.That(one.Out, Is.False);
        Assert.That(one.Lives, Is.EqualTo(Game.StartingLives));
        Assert.That(one.Hero.Health, Is.EqualTo(game.HeroHealthLimit));
        Assert.That(one.Hero.Invulnerable, Is.GreaterThan(0));
        Assert.That(Paused, Is.False, "Start continues; it does not pause.");
        Run(2);
        Assert.That(game.GameOver, Is.False);
        Assert.That(one.Hero.Health, Is.GreaterThan(0));
    }

    [Test]
    public void TheContinueScreenTimesOutAfterTenSecondsAndKeepsTheCredit()
    {
        StartSoloGame();
        var game = Game;
        Tap(PadA, Campaign.CreditKey);
        Eliminate(game.Players[0]);
        Run(2);
        Run(12);
        Assert.That(Game, Is.Not.SameAs(game));
        Assert.That(OnTitle || Selection != null, Is.True);
        Assert.That(m_campaign.Credits, Is.EqualTo(1), "An unused coin stays in the machine.");
    }

    [Test]
    public void InCoopOnlyTheEliminatedPlayersOwnPadSpendsTheCredit()
    {
        StartCoopGame();
        var game = Game;
        var (one, two) = (game.Players[0], game.Players[1]);
        Tap(PadA, Campaign.CreditKey);
        Eliminate(two);
        Run(3);
        Assert.That(two.Out, Is.True);
        Assert.That(game.GameOver, Is.False, "Player one is still fighting.");

        Tap(PadA, Key.P);
        Assert.That(m_campaign.Credits, Is.EqualTo(1), "Player one's Start is only a pause.");
        Assert.That(two.Out, Is.True);
        Tap(PadA, Key.P);
        Assert.That(Paused, Is.False);

        Tap(PadB, Key.P);
        Assert.That(m_campaign.Credits, Is.Zero);
        Assert.That(two.Out, Is.False);
        Assert.That(two.Lives, Is.EqualTo(Game.StartingLives));
        Assert.That(one.Out, Is.False);
        Assert.That(Game, Is.SameAs(game));
    }

    [Test]
    public void StartFromAnEliminatedPlayerWithoutCreditsStillJustPauses()
    {
        StartCoopGame();
        Eliminate(Game.Players[1]);
        Run(3);
        Tap(PadB, Key.P);
        Assert.That(Game.Players[1].Out, Is.True);
        Assert.That(Paused, Is.True);
    }

    [Test]
    public void GameRefusesToContinueSomeoneWhoIsStillInTheFight()
    {
        var game = new Game(new ArcadeData(ArcadeData.AssetDirectory, 0), 0, new Random(1), partner: 2);
        Assert.That(game.CanContinue(game.Players[0]), Is.False);
        Assert.Throws<InvalidOperationException>(() => game.Continue(game.Players[0]));
    }
}
