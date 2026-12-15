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
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace GoldenAxe.Tests;

/// <summary>
/// Local two-player co-op: two heroes, two independent input streams, one shared world.
/// </summary>
[TestFixture]
public class CoopGameTests
{
    private ArcadeData[] m_areas;

    [OneTimeSetUp]
    public void LoadAreas() => m_areas = Enumerable.Range(0, ArcadeData.AreaCount).Select(i => new ArcadeData(ArcadeData.AssetDirectory, i)).ToArray();

    private Game NewCoop(int first = 0, int second = 2, int area = 0) => new(m_areas[area], first, new Random(1), partner: second);

    private static void Tick(Game game, GameInput first = default, GameInput second = default, int count = 1)
    {
        for (var i = 0; i < count; i++)
            game.TickPlayers([first, second]);
    }

    private static void Kill(Game game, Player player)
    {
        player.Hero.Health = 0;
        typeof(Game).GetMethod("Die", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(game, [player.Hero]);
    }

    [Test]
    public void SoloGameHasOneHeroAndTwoPlayerGameHasTwoDistinctHeroes()
    {
        var solo = new Game(m_areas[0]);
        Assert.That(solo.Players, Has.Count.EqualTo(1));
        Assert.That(solo.IsCoop, Is.False);

        var coop = NewCoop(1, 2);
        Assert.That(coop.Players, Has.Count.EqualTo(2));
        Assert.That(coop.Players[0].Character, Is.SameAs(HeroDefinition.All[1]));
        Assert.That(coop.Players[1].Character, Is.SameAs(HeroDefinition.All[2]));
        Assert.That(coop.Players[0].Hero, Is.Not.SameAs(coop.Players[1].Hero));
        Assert.That(coop.Actors.Count(a => a.Kind == ActorKind.Hero), Is.EqualTo(2));
        Assert.That(coop.Players[1].Hero.Player, Is.SameAs(coop.Players[1]));
        Assert.That(coop.Players[0].Hero.Palette, Is.Not.EqualTo(coop.Players[1].Hero.Palette));
    }

    [Test]
    public void EachPlayerReadsOnlyTheirOwnInput()
    {
        var game = NewCoop();
        var (one, two) = (game.Players[0].Hero, game.Players[1].Hero);
        var (oneX, twoX, twoZ) = (one.X, two.X, two.Z);

        Tick(game, first: new GameInput(X: 1), count: 20);
        Assert.That(one.X, Is.GreaterThan(oneX));
        Assert.That(two.X, Is.EqualTo(twoX));

        var oneAfter = one.X;
        Tick(game, second: new GameInput(Z: 1), count: 10);
        Assert.That(two.Z, Is.GreaterThan(twoZ));
        Assert.That(one.X, Is.EqualTo(oneAfter));
    }

    [Test]
    public void AttackFromOnePlayerDoesNotMakeTheOtherSwing()
    {
        var game = NewCoop();
        var (one, two) = (game.Players[0].Hero, game.Players[1].Hero);
        Tick(game, second: new GameInput(Attack: true));
        Assert.That(two.State, Is.EqualTo(FighterState.Attacking));
        Assert.That(one.State, Is.Not.EqualTo(FighterState.Attacking));
    }

    [Test]
    public void EnemiesChaseTheNearestLivingPlayer()
    {
        var game = NewCoop();
        var (one, two) = (game.Players[0].Hero, game.Players[1].Hero);
        // Park player two well ahead of player one and put the soldier beside player two.
        two.X = one.X + 120;
        two.Z = one.Z;
        var soldier = game.Add(ActorKind.Heninger, Moves.Heninger, 0x18, 16, two.X + 70, two.Z);
        Assert.That(game.NearestTarget(soldier), Is.SameAs(two));
        Tick(game, count: 40);
        Assert.That(Math.Abs(soldier.X - two.X), Is.LessThan(70));

        // When player two falls, the soldier turns to player one.
        Kill(game, game.Players[1]);
        Assert.That(game.NearestTarget(soldier), Is.SameAs(one));
    }

    [Test]
    public void DeadPlayerRespawnsWithTheirOwnLifeWhileTheOtherKeepsPlaying()
    {
        var game = NewCoop();
        var (p1, p2) = (game.Players[0], game.Players[1]);
        Kill(game, p2);
        Tick(game, count: 100);
        Assert.That(p2.Lives, Is.EqualTo(Game.StartingLives - 1));
        Assert.That(p2.Hero.Health, Is.EqualTo(Game.MaxHeroHealth));
        Assert.That(p1.Lives, Is.EqualTo(Game.StartingLives));
        Assert.That(game.GameOver, Is.False);
    }

    [Test]
    public void GameEndsOnlyWhenBothPlayersAreOut()
    {
        var game = NewCoop();
        var (p1, p2) = (game.Players[0], game.Players[1]);
        p2.Lives = 0;
        Kill(game, p2);
        Tick(game, count: 100);
        Assert.That(p2.Out, Is.True);
        Assert.That(game.GameOver, Is.False, "Player one is still alive.");
        Assert.That(game.NearestTarget(game.Actors.First(a => a.Kind == ActorKind.Hero && a.Player == p2)), Is.SameAs(p1.Hero));

        p1.Lives = 0;
        Kill(game, p1);
        Tick(game, count: 100);
        Assert.That(game.GameOver, Is.True);
    }

    [Test]
    public void CameraFollowsTheLeaderAndKeepsBothHeroesOnScreen()
    {
        var game = NewCoop();
        var (one, two) = (game.Players[0].Hero, game.Players[1].Hero);
        var startProgress = game.Progress;
        // Player two runs ahead; player one stands still.
        Tick(game, second: new GameInput(X: 1), count: 400);
        Assert.That(game.CameraSubject, Is.SameAs(two));
        Assert.That(game.Progress, Is.GreaterThan(startProgress));
        foreach (var hero in new[] { one, two })
        {
            Assert.That(hero.X, Is.GreaterThanOrEqualTo(game.Progress + 12));
            Assert.That(hero.X, Is.LessThanOrEqualTo(game.Progress + 305));
        }
    }

    [Test]
    public void ASpellIsCastByOnePlayerUsingOnlyTheirPotions()
    {
        var game = NewCoop(0, 2);
        var (p1, p2) = (game.Players[0], game.Players[1]);
        p1.Potions = 3;
        p2.Potions = 2;
        Tick(game, second: new GameInput(Magic: true));
        Assert.That(game.MagicTick, Is.GreaterThanOrEqualTo(0));
        Assert.That(game.MagicCaster, Is.SameAs(p2));
        Assert.That(game.MagicCharacter, Is.SameAs(p2.Character));
        Assert.That(p2.Potions, Is.Zero);
        Assert.That(p1.Potions, Is.EqualTo(3));
        Assert.That(p2.Hero.State, Is.EqualTo(FighterState.Magic));

        // The second player cannot interrupt a spell that is already running.
        Tick(game, first: new GameInput(Magic: true));
        Assert.That(game.MagicCaster, Is.SameAs(p2));
        Assert.That(p1.Potions, Is.EqualTo(3));
        Tick(game, count: game.MagicDuration + 2);
        Assert.That(game.MagicTick, Is.EqualTo(-1));
    }

    [Test]
    public void SimultaneousMagicKeepsTheFirstSpellAndTheOtherPlayersPotions()
    {
        var game = NewCoop();
        var (p1, p2) = (game.Players[0], game.Players[1]);
        p1.Potions = 3;
        p2.Potions = 1;
        var firstEffects = m_areas[0].Magic[p1.Character.MagicKey][p1.Potions - 1];
        var magic = new GameInput(Magic: true);

        Tick(game, first: magic, second: magic);

        Assert.That(game.MagicTick, Is.Zero);
        Assert.That(game.MagicCaster, Is.SameAs(p1));
        Assert.That(game.ActiveMagicEffects, Is.SameAs(firstEffects));
        Assert.That(game.MagicLevel, Is.EqualTo(2));
        Assert.That(p1.Potions, Is.Zero);
        Assert.That(p1.Hero.State, Is.EqualTo(FighterState.Magic));
        Assert.That(p2.Potions, Is.EqualTo(1));
        Assert.That(p2.Hero.State, Is.Not.EqualTo(FighterState.Magic));

        Tick(game, count: game.MagicDuration);
        Assert.That(game.MagicTick, Is.EqualTo(-1));
        Assert.That(p1.Hero.State, Is.EqualTo(FighterState.Idle));
        Tick(game, second: magic);
        Assert.That(game.MagicCaster, Is.SameAs(p2));
        Assert.That(p2.Potions, Is.Zero);
    }

    [Test]
    public void PlayerWithoutPotionsCannotCast()
    {
        var game = NewCoop();
        game.Players[1].Potions = 0;
        Tick(game, second: new GameInput(Magic: true));
        Assert.That(game.MagicTick, Is.EqualTo(-1));
    }

    [Test]
    public void PickupsGoToThePlayerWhoWalksOverThem()
    {
        var game = NewCoop();
        var (p1, p2) = (game.Players[0], game.Players[1]);
        p2.Hero.X = p1.Hero.X + 100;
        var potion = game.Add(ActorKind.Potion, Moves.Thief, 0x4a, 1, p2.Hero.X, p2.Hero.Z);
        potion.Animation.Play(0x1870a);
        var (before1, before2) = (p1.Potions, p2.Potions);
        Tick(game, count: 5);
        Assert.That(p2.Potions, Is.EqualTo(before2 + 1));
        Assert.That(p1.Potions, Is.EqualTo(before1));
        Assert.That(game.PotionPickups.Single().Player, Is.EqualTo(1));
    }

    [Test]
    public void FoodHealsOnlyTheCollector()
    {
        var game = NewCoop();
        var (p1, p2) = (game.Players[0], game.Players[1]);
        p1.Hero.Health = 20;
        p2.Hero.Health = 20;
        p2.Hero.X = p1.Hero.X + 100;
        var food = game.Add(ActorKind.Food, Moves.Thief, 0x7f, 1, p1.Hero.X, p1.Hero.Z);
        food.Animation.Play(0x18722);
        Tick(game, count: 5);
        Assert.That(p1.Hero.Health, Is.GreaterThan(20));
        Assert.That(p2.Hero.Health, Is.EqualTo(20));
    }

    [Test]
    public void CheckpointKeepsBothPlayersAndRestoresThemInANewArea()
    {
        var game = NewCoop(1, 0);
        game.Players[0].Hero.Health = 30;
        game.Players[0].Lives = 1;
        game.Players[0].Potions = 2;
        game.Players[1].Hero.Health = 33;
        game.Players[1].Lives = 0;
        game.Players[1].Potions = 3;
        var checkpoint = game.CreateCheckpoint();
        Assert.That(checkpoint.Partner, Is.EqualTo(new PlayerCheckpoint(0, 33, 0, 3)));
        Assert.That(checkpoint.IsValid, Is.True);

        var restored = Game.StartFrom(checkpoint, m_areas[1]);
        Assert.That(restored.Players, Has.Count.EqualTo(2));
        Assert.That(restored.Players.Select(p => p.Hero.Health), Is.EqualTo(new[] { 30, 33 }));
        Assert.That(restored.Players.Select(p => p.Lives), Is.EqualTo(new[] { 1, 0 }));
        Assert.That(restored.Players.Select(p => p.Potions), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(restored.Players.Select(p => p.Character), Is.EqualTo(new[] { HeroDefinition.All[1], HeroDefinition.All[0] }));
    }

    [Test]
    public void SoloCheckpointHasNoPartnerAndTwoIdenticalHeroesAreInvalid()
    {
        Assert.That(new Game(m_areas[0]).CreateCheckpoint().Partner, Is.Null);
        var duplicate = new AreaCheckpoint(0, 1, Game.MaxHeroHealth, 2, 1) { Partner = new PlayerCheckpoint(1, Game.MaxHeroHealth, 2, 1) };
        Assert.That(duplicate.IsValid, Is.False);
    }

    [Test]
    public void BothHeroesSleepInCamp()
    {
        var game = new Game(m_areas[0], 0, new Random(3), startInCamp: true, partner: 1);
        Assert.That(game.IsCamp, Is.True);
        Assert.That(game.Players.Select(p => p.Hero.State), Is.All.EqualTo(FighterState.Sleeping));
        Assert.That(game.Players[0].Hero.X, Is.Not.EqualTo(game.Players[1].Hero.X));
        Tick(game, count: 500);
        Assert.That(game.Players.Select(p => p.Hero.State), Is.All.Not.EqualTo(FighterState.Sleeping), "Both wake together.");
    }

    [Test]
    public void OpeningScenePlacesBothHeroes()
    {
        var game = new Game(m_areas[0], 0, new Random(2), playOpening: true, partner: 2);
        Assert.That(game.Opening, Is.Not.Null);
        Tick(game, count: 400);
        Assert.That(game.Players[0].Hero.X, Is.Not.EqualTo(game.Players[1].Hero.X));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void TwoPlayersRandomlyBrawlingThroughAnAreaNeverBreakTheSimulation(int area)
    {
        var random = new Random(area * 7 + 1);
        var game = NewCoop(area % 3, (area + 1) % 3, area);
        var pixels = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, m_areas[area].Palette);
        var renderer = new ArcadeRenderer(m_areas[area]);
        GameInput Roll() => new(random.Next(-1, 2), random.Next(-1, 2), random.Next(8) == 0, random.Next(40) == 0,
            random.Next(300) == 0, random.Next(30) == 0, random.Next(50) == 0);
        for (var tick = 0; tick < 5000 && !game.GameOver; tick++)
        {
            game.TickPlayers([Roll(), Roll()]);
            if (tick % 250 == 0)
                renderer.Draw(pixels, game, effectOpacity: 255);
            foreach (var player in game.Players)
            {
                Assert.That(player.Hero.Health, Is.InRange(0, Game.MaxHeroHealth));
                Assert.That(player.Potions, Is.InRange(0, player.Character.PotionCapacity));
                Assert.That(player.Lives, Is.InRange(0, Game.StartingLives));
                if (player.IsAlive && !game.IsCamp)
                    Assert.That(player.Body.X, Is.InRange(game.Progress + 12 - 1, game.Progress + 305 + 1));
            }
        }
    }

    [Test]
    public void HealthBarsAndMeterOfBothPlayersAreDrawnWithoutOverlap()
    {
        foreach (var capacity in new[] { 6, 9 })
            Assert.That(ArcadeRenderer.MagicMeterLeft(capacity, 0) + capacity * 10 + 1,
                Is.LessThan(ArcadeRenderer.MagicMeterLeft(capacity, 1)));
        var game = NewCoop();
        var pixels = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, m_areas[0].Palette);
        var renderer = new ArcadeRenderer(m_areas[0]);
        Assert.DoesNotThrow(() => renderer.Draw(pixels, game, effectOpacity: 255));
    }

    [TestCase(0, 48)]
    [TestCase(1, 36)]
    [TestCase(2, 36)]
    public void BothHeroesStartWithTheDifficultysHealthAndKeepItThroughACheckpoint(int level, int health)
    {
        var difficulty = (Difficulty)level;
        var game = new Game(m_areas[0], 0, new Random(1), partner: 2, difficulty: difficulty);
        Assert.That(game.Players.Select(p => p.Hero.Health), Is.EqualTo(new[] { health, health }));
        var checkpoint = game.CreateCheckpoint();
        Assert.That(checkpoint.Difficulty, Is.EqualTo(difficulty));
        Assert.That(checkpoint.IsValid, Is.True);
        var restored = Game.StartFrom(checkpoint, m_areas[1]);
        Assert.That(restored.Difficulty, Is.EqualTo(difficulty));
        Assert.That(restored.Players.Select(p => p.Hero.Health), Is.EqualTo(new[] { health, health }));
        Assert.That(Game.NewPartnerCheckpoint(1, difficulty).Health, Is.EqualTo(health));
    }

    [Test]
    public void PlayerTwosHeroScreenCannotChangeTheDifficultyPlayerOneChose()
    {
        var one = HeroSelection.Load(m_areas[0], 0, false);
        one.Tick(new GameInput(Z: -1));
        Assert.That(one.Difficulty, Is.EqualTo(Difficulty.Easy));
        var two = HeroSelection.Load(m_areas[0], 1, false, difficulty: one.Difficulty, excluded: 0);
        two.Tick(new GameInput(Z: 1));
        two.Tick(default);
        two.Tick(new GameInput(Z: -1));
        Assert.That(two.Difficulty, Is.EqualTo(Difficulty.Easy), "Only player one picks the difficulty.");
    }
}
