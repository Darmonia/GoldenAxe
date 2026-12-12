using System;
using System.IO;
using Newtonsoft.Json;

namespace GoldenAxe;

/// <summary>
/// Keeps one area checkpoint on disk.
/// </summary>
/// <remarks>
/// Failures are traced rather than thrown: a save file must never stop the game.
/// </remarks>
internal sealed class SaveGameStore(string file)
{
    private const int CurrentVersion = 1;

    [JsonObject(ItemRequired = Required.Always)]
    private sealed record SaveFile(int Version, int Area, int Hero, int Health, int Lives, int Potions);

    internal static string DefaultFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeanTheCoder", "GoldenAxe", "save.json");

    public bool Save(AreaCheckpoint checkpoint)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            // Replace the old save only once the new one is complete.
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(new SaveFile(CurrentVersion,
                checkpoint.Area, checkpoint.Hero, checkpoint.Health, checkpoint.Lives, checkpoint.Potions)));
            File.Move(temporary, file, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(e.Message);
            return false;
        }
    }

    /// <summary>Returns null when there is no usable save.</summary>
    public AreaCheckpoint Load()
    {
        try
        {
            if (!File.Exists(file))
                return null;
            var save = JsonConvert.DeserializeObject<SaveFile>(File.ReadAllText(file));
            if (save?.Version != CurrentVersion || save.Health > 64)
                return null;
            // Earlier version 1 saves had four 16 HP bars.
            var health = Math.Min(save.Health, Game.MaxHeroHealth);
            var checkpoint = new AreaCheckpoint(save.Area, save.Hero, health, save.Lives, save.Potions);
            return checkpoint.IsValid ? checkpoint : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning(e.Message);
            return null;
        }
    }
}
