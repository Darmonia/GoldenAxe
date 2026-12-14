namespace GoldenAxe;

/// <summary>
/// Describes what the second player of a local co-op game carried into an area.
/// </summary>
internal sealed record PlayerCheckpoint(int Hero, int Health, int Lives, int Potions)
{
    public bool IsValid => IsValidFor(Difficulty.Arcade);

    /// <summary>Easy heroes have a longer health bar, so what is valid depends on the game's difficulty.</summary>
    public bool IsValidFor(Difficulty difficulty) =>
        Hero >= 0 && Hero < HeroDefinition.All.Length &&
        Health >= 0 && Health <= Game.HealthLimitFor(difficulty) &&
        Lives is >= 0 and <= Game.StartingLives &&
        Potions >= 0 && Potions <= HeroDefinition.All[Hero].PotionCapacity;
}

/// <summary>
/// Describes the start of one area: the hero (or heroes) and what they carried into it.
/// </summary>
internal sealed record AreaCheckpoint(int Area, int Hero, int Health, int Lives, int Potions, Difficulty Difficulty = Difficulty.Arcade)
{
    /// <summary>The second player of a local co-op game; null when playing solo.</summary>
    public PlayerCheckpoint Partner { get; init; }

    // Zero health is possible: the hero can clear an area while dying.
    public bool IsValid =>
        Area is >= 0 and < ArcadeData.AreaCount &&
        Hero >= 0 && Hero < HeroDefinition.All.Length &&
        Difficulty is >= Difficulty.Easy and <= Difficulty.Hard &&
        Health >= 0 && Health <= (Difficulty == Difficulty.Easy ? 4 : Game.HealthSlots) * Game.HealthPerSlot &&
        Lives is >= 0 and <= Game.StartingLives &&
        Potions >= 0 && Potions <= HeroDefinition.All[Hero].PotionCapacity &&
        (Partner == null || Partner.IsValidFor(Difficulty) && Partner.Hero != Hero);
}
