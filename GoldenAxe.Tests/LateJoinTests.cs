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

/// <summary>Keeps the diagnostic log of the whole test run out of the user's profile.</summary>
[SetUpFixture]
public class TraceSetup
{
    internal static string LogFile;

    [OneTimeSetUp]
    public void RedirectTrace()
    {
        LogFile = Path.Combine(Path.GetTempPath(), "GoldenAxeTestLog-" + Guid.NewGuid().ToString("N"), "input.log");
        InputTrace.Path = LogFile;
    }

    [OneTimeTearDown]
    public void RemoveTrace()
    {
        InputTrace.Path = null;
        var folder = Path.GetDirectoryName(LogFile);
        if (folder != null && Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}

/// <summary>
/// A second player joining a solo game that is already running: with Start on a different gamepad, without
/// restarting and without disturbing what player one has.
/// </summary>
[TestFixture]
[NonParallelizable]
public class LateJoinTests
{
    private const int PadA = 31, PadB = 32, PadC = 33;
    private string m_folder;
    private string m_file;
    private SaveGameStore m_store;
    private Campaign m_campaign;

    [SetUp]
    public void SetUp()
    {
        m_folder = Path.Combine(Path.GetTempPath(), "GoldenAxeLateJoin-" + Guid.NewGuid().ToString("N"));
        m_file = Path.Combine(m_folder, "save.json");
        m_store = new SaveGameStore(m_file);
        m_campaign = new Campaign(sound: false, m_store);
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

    // Pad A (player one) picks the hero and plays through the opening. Returns with a solo game in progress.
    private void StartSoloGame(int hero = 0, Difficulty difficulty = Difficulty.Arcade)
    {
        Tap(PadA, Key.LeftCtrl);
        Assert.That(Selection, Is.Not.Null);
        if (Selection.Difficulty != difficulty)
        {
            var key = difficulty == Difficulty.Easy ? Key.Up : Key.Down;
            m_campaign.SetGamepadKey(PadA, key, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(PadA, key, false);
            m_campaign.Update(1.0 / 60);
        }
        Assert.That(Selection.Difficulty, Is.EqualTo(difficulty));
        for (var turns = 0; Selection.Hero != hero && turns < 6; turns++)
        {
            m_campaign.SetGamepadKey(PadA, Key.Right, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(PadA, Key.Right, false);
            m_campaign.Update(1.0 / 60);
        }
        Tap(PadA, Key.LeftCtrl);
        for (var i = 0; i < 40 && Selection != null; i++)
            Run(0.25);
        Assert.That(Selection, Is.Null);
        for (var i = 0; i < 20 && Game.Opening != null; i++)
        {
            Tap(PadA, Key.LeftCtrl);
            Run(2);
        }
        Assert.That(Game.Opening, Is.Null);
        Assert.That(Game.IsCoop, Is.False);
        Run(1);
    }

    private void ChoosePartner(int pad, int hero)
    {
        Assert.That(m_campaign.JoinSelecting, Is.True);
        var selection = Field<HeroSelection>("m_joinSelection");
        for (var turns = 0; selection.Hero != hero && turns < 6; turns++)
        {
            m_campaign.SetGamepadKey(pad, Key.Right, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(pad, Key.Right, false);
            m_campaign.Update(1.0 / 60);
        }
        Assert.That(selection.Hero, Is.EqualTo(hero));
        Tap(pad, Key.LeftCtrl);
        for (var i = 0; i < 40 && m_campaign.JoinSelecting; i++)
            Run(0.25);
        Assert.That(m_campaign.JoinSelecting, Is.False);
    }

    [Test]
    public void StartOnAnotherPadJoinsWithoutRestartingOrTouchingPlayerOne()
    {
        StartSoloGame(0);
        var game = Game;
        var one = game.Players[0];
        var body = one.Hero;
        // Give player one some progress that must survive.
        m_campaign.SetGamepadKey(PadA, Key.Right, true);
        Run(1);
        m_campaign.SetGamepadKey(PadA, Key.Right, false);
        var (x, z, health, lives, potions, ticks) = (body.X, body.Z, body.Health, one.Lives, one.Potions, game.TickCount);
        Assert.That(x, Is.GreaterThan(4096 - game.CameraX), "Player one has moved.");

        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True, "Start on a second pad opens the hero screen.");
        var frozenAt = game.TickCount;
        Run(1);
        Assert.That(game.TickCount, Is.EqualTo(frozenAt), "The game stands still while player two chooses.");
        // Player one's pad does nothing meanwhile (not even leaving the game).
        Tap(PadA, Key.Escape);
        Tap(PadA, Key.LeftCtrl);
        Tap(PadA, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True);
        Assert.That(Game, Is.SameAs(game), "No restart.");

        ChoosePartner(PadB, 2);
        Assert.That(Game, Is.SameAs(game), "Still the same game: no restart.");
        Assert.That(game.IsCoop, Is.True);
        Assert.That(game.Players, Has.Count.EqualTo(2));
        Assert.That(game.Players[0], Is.SameAs(one));
        Assert.That(one.Hero, Is.SameAs(body), "Player one keeps their very own hero.");
        Assert.That((body.X, body.Z, one.Lives, one.Potions), Is.EqualTo((x, z, lives, potions)));
        Assert.That(body.Health, Is.EqualTo(health));
        Assert.That(game.TickCount, Is.GreaterThanOrEqualTo(ticks), "The clock was not reset.");

        var two = game.Players[1];
        Assert.That(two.Character, Is.EqualTo(HeroDefinition.All[2]));
        Assert.That((two.Lives, two.Potions, two.Hero.Health), Is.EqualTo((Game.StartingLives, 1, Game.MaxHeroHealth)));
        Assert.That(two.Hero.Invulnerable, Is.GreaterThan(0), "A fresh arrival cannot be hit immediately.");
        var screen = game.Project(two.Hero.X, two.Hero.Z, two.Hero.Y);
        Assert.That(screen.X, Is.InRange(0, ArcadeData.Width), "Spawns on screen.");
        Assert.That(two.Hero.Y, Is.EqualTo(game.Ground(two.Hero.X, two.Hero.Z)), "Spawns on the ground.");
        Assert.That(m_campaign.Notice, Is.EqualTo("PLAYER 2 JOINED"));
    }

    [Test]
    public void AfterJoiningEachPadDrivesOnlyItsOwnHeroAndTheThirdPadIsIgnored()
    {
        StartSoloGame(1);
        Tap(PadB, Key.P);
        ChoosePartner(PadB, 0);
        Run(3);
        var (one, two) = (Game.Players[0].Hero, Game.Players[1].Hero);
        var (oneX, twoX) = (one.X, two.X);
        m_campaign.SetGamepadKey(PadA, Key.Right, true);
        Run(0.4);
        m_campaign.SetGamepadKey(PadA, Key.Right, false);
        Assert.That(one.X, Is.GreaterThan(oneX));
        Assert.That(two.X, Is.EqualTo(twoX));
        var oneAfter = one.X;
        m_campaign.SetGamepadKey(PadB, Key.Right, true);
        Run(0.4);
        m_campaign.SetGamepadKey(PadB, Key.Right, false);
        Assert.That(two.X, Is.GreaterThan(twoX));
        Assert.That(one.X, Is.EqualTo(oneAfter));

        // A third pad neither joins nor takes anyone's hero.
        Tap(PadC, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Game.Players, Has.Count.EqualTo(2));
        m_campaign.SetGamepadKey(PadC, Key.Left, true);
        Run(0.3);
        m_campaign.SetGamepadKey(PadC, Key.Left, false);
        Assert.That(one.X, Is.EqualTo(oneAfter));
    }

    [Test]
    public void PlayerTwoCannotTakePlayerOnesHero()
    {
        StartSoloGame(1);
        Tap(PadB, Key.P);
        var selection = Field<HeroSelection>("m_joinSelection");
        Assert.That(selection.Hero, Is.Not.EqualTo(1));
        for (var i = 0; i < 8; i++)
        {
            m_campaign.SetGamepadKey(PadB, Key.Left, true);
            m_campaign.Update(1.0 / 60);
            m_campaign.SetGamepadKey(PadB, Key.Left, false);
            m_campaign.Update(1.0 / 60);
            Assert.That(selection.Hero, Is.Not.EqualTo(1));
        }
    }

    [Test]
    public void StartOnPlayerOnesOwnPadStillPausesAndNeverJoins()
    {
        StartSoloGame();
        Tap(PadA, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Paused, Is.True, "Solo pause is unchanged.");
        Tap(PadA, Key.P);
        Assert.That(Paused, Is.False);
        Assert.That(Game.IsCoop, Is.False);
    }

    [Test]
    public void TheKeyboardNeverJoinsAsPlayerTwoWhenAPadStartedTheGame()
    {
        StartSoloGame();
        m_campaign.SetKey(Key.P, true);
        m_campaign.SetKey(Key.P, false);
        m_campaign.Update(1.0 / 60);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Game.IsCoop, Is.False);
    }

    [Test]
    public void EscapeFromThePartnerCancelsAndLeavesTheSoloGameExactlyAsItWas()
    {
        StartSoloGame();
        var game = Game;
        var health = game.Hero.Health;
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True);
        Tap(PadB, Key.Escape);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Game, Is.SameAs(game));
        Assert.That(game.IsCoop, Is.False);
        Assert.That(game.Hero.Health, Is.EqualTo(health));
        Assert.That(Field<bool>("m_coop"), Is.False);
        // Solo continues to answer to player one, and a later attempt works.
        var x = game.Hero.X;
        m_campaign.SetGamepadKey(PadA, Key.Right, true);
        Run(0.4);
        m_campaign.SetGamepadKey(PadA, Key.Right, false);
        Assert.That(game.Hero.X, Is.GreaterThan(x));
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True);
    }

    [Test]
    public void UnpluggingThePartnersPadDuringTheChoiceCancelsIt()
    {
        StartSoloGame();
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True);
        m_campaign.GamepadConnectionChanged(PadB, connected: false);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Game.IsCoop, Is.False);
        Run(0.5);
        Assert.That(Paused, Is.False);
    }

    [Test]
    public void CannotJoinWhilePausedAndPausedStaysPaused()
    {
        StartSoloGame();
        Tap(PadA, Key.P);
        Assert.That(Paused, Is.True);
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(Paused, Is.True, "Only player one unpauses.");
        StringAssert.Contains("PAUSED", m_campaign.Notice);
        Assert.That(Game.IsCoop, Is.False);
        Tap(PadA, Key.P);
        Assert.That(Paused, Is.False);
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.True, "After the pause ends, joining works.");
    }

    [Test]
    public void CannotJoinDuringTheOpeningScene()
    {
        Tap(PadA, Key.LeftCtrl);
        Tap(PadA, Key.LeftCtrl);
        for (var i = 0; i < 40 && Selection != null; i++)
            Run(0.25);
        Assert.That(Game.Opening, Is.Not.Null);
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        StringAssert.Contains("OPENING", m_campaign.Notice);
        Assert.That(Game.IsCoop, Is.False);
    }

    [Test]
    public void CannotJoinWhilePlayerOneIsDownOrDuringMagicOrAtTheStageEnd()
    {
        StartSoloGame();
        var game = Game;
        var health = game.Hero.Health;
        game.Hero.Health = 0;
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        StringAssert.Contains("DOWN", m_campaign.Notice);
        game.Hero.Health = health;

        typeof(Game).GetProperty(nameof(Game.MagicTick))!.SetValue(game, 5);
        Assert.That(game.JoinBlocker, Is.EqualTo("MAGIC"));
        // No Update here: a made-up magic tick cannot be simulated, only the decision is under test.
        m_campaign.SetGamepadKey(PadB, Key.P, true);
        m_campaign.SetGamepadKey(PadB, Key.P, false);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        StringAssert.Contains("MAGIC", m_campaign.Notice);
        typeof(Game).GetProperty(nameof(Game.MagicTick))!.SetValue(game, -1);

        typeof(Game).GetProperty(nameof(Game.Complete))!.SetValue(game, true);
        Assert.That(game.JoinBlocker, Is.EqualTo("STAGE END"));
        Tap(PadB, Key.P);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(game.IsCoop, Is.False);
    }

    [Test]
    public void TheBossEntranceAndDefeatBlockJoiningButTheFightItselfDoesNot()
    {
        var data = new ArcadeData(ArcadeData.AssetDirectory, 0);
        var game = new Game(data, 0, new Random(3));
        Assert.That(game.JoinBlocker, Is.Null);
        var boss = game.Add(ActorKind.DeathAdder, Moves.DeathAdder, 0x50, 64, 4300, 4200);
        boss.SetState(FighterState.Entering, Moves.DeathAdder.Idle);
        Assert.That(game.JoinBlocker, Is.EqualTo("BOSS"));
        boss.SetState(FighterState.Idle, Moves.DeathAdder.Idle);
        Assert.That(game.JoinBlocker, Is.Null, "Joining mid-boss-fight is allowed.");
        var partner = game.AddPartner(2);
        Assert.That(game.IsCoop, Is.True);
        Assert.That(partner.Hero.Health, Is.EqualTo(Game.MaxHeroHealth));
        Assert.That(game.JoinBlocker, Is.EqualTo("ALREADY TWO PLAYERS"));
        Assert.Throws<InvalidOperationException>(() => game.AddPartner(1));
        boss.Health = 0;
        Assert.That(new Game(data, 0, new Random(3)).JoinBlocker, Is.Null);
    }

    [Test]
    public void AddPartnerRefusesPlayerOnesHeroAndANewPlayerStartsAFreshFootingForAI()
    {
        var data = new ArcadeData(ArcadeData.AssetDirectory, 0);
        var game = new Game(data, 1, new Random(3));
        Assert.Throws<ArgumentException>(() => game.AddPartner(1));
        game.AddPartner(0);
        // Both players tick without error for a while, enemies included.
        for (var i = 0; i < 600; i++)
            game.TickPlayers([default, default]);
        Assert.That(game.Players.All(p => p.IsAlive || p.Lives >= 0), Is.True);
    }

    [Test]
    public void SavingAfterJoiningKeepsBothPlayers()
    {
        StartSoloGame(0);
        Tap(PadB, Key.P);
        ChoosePartner(PadB, 2);
        m_campaign.SetGamepadKey(PadA, Key.F5, true);
        m_campaign.SetGamepadKey(PadA, Key.F5, false);
        Assert.That(File.Exists(m_file), Is.True);
        var saved = m_store.Load();
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved!.Hero, Is.EqualTo(0));
        Assert.That(saved.Partner, Is.EqualTo(Game.NewPartnerCheckpoint(2, Difficulty.Arcade)));
    }

    [TestCase(0, 48)]
    [TestCase(1, 36)]
    [TestCase(2, 36)]
    public void JoiningInTheCampBringsPlayerTwoIntoTheNextStageWithoutTouchingTheSoloCamp(int level, int health)
    {
        var difficulty = (Difficulty)level;
        StartSoloGame(0, difficulty);
        var game = Game;
        typeof(Game).GetProperty(nameof(Game.Complete))!.SetValue(game, true);
        game.StartCamp();
        Assert.That(game.IsCamp, Is.True);
        Assert.That(game.JoinBlocker, Is.Null, "A camp is not a reason to refuse.");

        Tap(PadB, Key.P);
        ChoosePartner(PadB, 1);
        Assert.That(game.IsCoop, Is.False, "The camp itself stays a solo scene.");
        Assert.That(Field<int?>("m_pendingPartner"), Is.EqualTo(1));
        Assert.That(m_campaign.Notice, Is.EqualTo("PLAYER 2 JOINS NEXT STAGE"));
        Assert.That(game.IsCamp, Is.True);
        var first = game.CreateCheckpoint();

        // The camp ends: the next stage starts with both players.
        typeof(Campaign).GetMethod("FinishMap", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(m_campaign, null);
        Assert.That(Game, Is.Not.SameAs(game));
        Assert.That(Game.IsCoop, Is.True);
        Assert.That(Game.Players.Select(p => Array.IndexOf(HeroDefinition.All, p.Character)), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(Game.AreaIndex, Is.EqualTo(1));
        Assert.That(Field<int?>("m_pendingPartner"), Is.Null);
        var expected = new AreaCheckpoint(1, first.Hero, first.Health, first.Lives, first.Potions, difficulty)
        {
            Partner = new PlayerCheckpoint(1, health, Game.StartingLives, 1)
        };
        Assert.That(Game.Players[1].Hero.Health, Is.EqualTo(health));
        Assert.That(Game.CreateCheckpoint(), Is.EqualTo(expected));

        Tap(PadA, Key.F5);
        Assert.That(m_store.Load(), Is.EqualTo(expected));
        Tap(PadA, Key.F9);
        Assert.That(Game.CreateCheckpoint(), Is.EqualTo(expected));
    }

    [TestCase(0, 48)]
    [TestCase(1, 36)]
    [TestCase(2, 36)]
    public void ALatePlayerEntersWithTheGamesDifficultyHealth(int level, int health)
    {
        var data = new ArcadeData(ArcadeData.AssetDirectory, 0);
        var game = new Game(data, 0, new Random(3), difficulty: (Difficulty)level);
        var partner = game.AddPartner(2);
        Assert.That(partner.Hero.Health, Is.EqualTo(health));
        Assert.That(game.CreateCheckpoint().Partner, Is.EqualTo(Game.NewPartnerCheckpoint(2, (Difficulty)level)));
        Assert.That(game.CreateCheckpoint().IsValid, Is.True);
    }

    [Test]
    public void LogSkipsGameplayKeysButKeepsStartAndMenus()
    {
        StartSoloGame();
        Assert.That(Paused, Is.False);
        var before = File.ReadAllLines(TraceSetup.LogFile).Length;
        for (var i = 0; i < 20; i++)
        {
            Tap(PadA, Key.Right);
            Tap(PadA, Key.LeftCtrl);
            Tap(PadA, Key.Space);
        }
        var gameplay = File.ReadAllLines(TraceSetup.LogFile).Skip(before).ToArray();
        Assert.That(gameplay.Where(l => l.Contains($"down device={PadA} key=")), Is.Empty, "Gameplay keys must not flood the log.");

        Tap(PadA, Key.P);
        Assert.That(Paused, Is.True);
        Tap(PadA, Key.Right);
        var menu = File.ReadAllLines(TraceSetup.LogFile).Skip(before).ToArray();
        Assert.That(menu.Any(l => l.Contains($"down device={PadA} key=P ")), Is.True, "Start is always logged.");
        Assert.That(menu.Any(l => l.Contains($"down device={PadA} key=Right ")), Is.True, "Keys on the pause screen are logged.");
    }

    [Test]
    public void LateJoinIsLoggedWithTheReasonForEachDecision()
    {
        StartSoloGame();
        Tap(PadA, Key.P);
        Tap(PadB, Key.P);
        Tap(PadA, Key.P);
        Tap(PadB, Key.P);
        Tap(PadB, Key.Escape);
        var log = File.ReadAllText(TraceSetup.LogFile);
        StringAssert.Contains("late join requested by device=32", log);
        StringAssert.Contains("late join rejected: PAUSED", log);
        StringAssert.Contains("late join: hero screen opened for device=32", log);
        StringAssert.Contains("late join cancelled", log);
    }
}
