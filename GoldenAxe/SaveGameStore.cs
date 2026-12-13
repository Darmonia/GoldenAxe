using System;
using System.IO;
using System.ComponentModel;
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
    private sealed record SaveFile(int Version, int Area, int Hero, int Health, int Lives, int Potions,
        [property: JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Populate)]
        [property: DefaultValue(Difficulty.Arcade)] Difficulty Difficulty = Difficulty.Arcade);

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
                checkpoint.Area, checkpoint.Hero, checkpoint.Health, checkpoint.Lives, checkpoint.Potions, checkpoint.Difficulty)));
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
            if (save?.Version != CurrentVersion || save.Health > (save.Difficulty == Difficulty.Easy ? 48 : 64))
                return null;
            // Earlier version 1 saves had four 16 HP bars.
            var health = Math.Min(save.Health, save.Difficulty == Difficulty.Easy ? 48 : Game.MaxHeroHealth);
            var checkpoint = new AreaCheckpoint(save.Area, save.Hero, health, save.Lives, save.Potions, save.Difficulty);
            return checkpoint.IsValid ? checkpoint : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning(e.Message);
            return null;
        }
    }
}
