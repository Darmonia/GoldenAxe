namespace GoldenAxe;

/// <summary>
/// Describes the start of one area: the hero and what they carried into it.
/// </summary>
internal sealed record AreaCheckpoint(int Area, int Hero, int Health, int Lives, int Potions, Difficulty Difficulty = Difficulty.Arcade)
{
    // Zero health is possible: the hero can clear an area while dying.
    public bool IsValid =>
        Area is >= 0 and < ArcadeData.AreaCount &&
        Hero >= 0 && Hero < HeroDefinition.All.Length &&
        Difficulty is >= Difficulty.Easy and <= Difficulty.Hard &&
        Health >= 0 && Health <= (Difficulty == Difficulty.Easy ? 4 : Game.HealthSlots) * Game.HealthPerSlot &&
        Lives is >= 0 and <= Game.StartingLives &&
        Potions >= 0 && Potions <= HeroDefinition.All[Hero].PotionCapacity;
}
