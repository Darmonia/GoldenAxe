// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
//
// If you modify the code, please retain this copyright header,
// and consider contributing back to the repository or letting us know
// about your modifications. Your contributions are valued!
//
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

namespace GoldenAxe;

/// <summary>
/// The per-player state that outlives a hero's death: who they play, and what they carry.
/// </summary>
/// <remarks>
/// A solo game has one player. Local co-op has two, sharing one screen, one enemy list and one clock.
/// </remarks>
internal sealed class Player
{
    public const int MaxPlayers = 2;

    public Player(int index, HeroDefinition character)
    {
        Index = index;
        Character = character;
    }

    /// <summary>Zero-based slot; also selects this player's <see cref="GameInput"/>.</summary>
    public int Index { get; }

    public HeroDefinition Character { get; }
    public Fighter Hero { get; internal set; }
    public int Lives { get; internal set; } = Game.StartingLives;
    public int Potions { get; internal set; } = 1;

    /// <summary>True once this player has died with no lives left.</summary>
    public bool Out { get; internal set; }

    public bool IsAlive => Hero.Health > 0;

    /// <summary>The hero, or the beast they are riding.</summary>
    public Fighter Body => Hero.Mount ?? Hero;
}
