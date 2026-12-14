using System;
using System.IO;
using System.ComponentModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GoldenAxe;

/// <summary>
/// Keeps one area checkpoint on disk.
/// </summary>
/// <remarks>
/// Failures are traced rather than thrown: a save file must never stop the game.
/// </remarks>
internal sealed class SaveGameStore(string file)
{
    // Solo games are still written as version 1, so an older build can load them.
    // Version 2 adds the second player of a local co-op game.
    private const int SoloVersion = 1;
    private const int CoopVersion = 2;

    [JsonObject(ItemRequired = Required.Always)]
    private sealed record SaveFile(int Version, int Area, int Hero, int Health, int Lives, int Potions,
        [property: JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Populate)]
        [property: DefaultValue(Difficulty.Arcade)] Difficulty Difficulty = Difficulty.Arcade);

    [JsonObject(ItemRequired = Required.Always)]
    private sealed record PartnerSave(int Hero, int Health, int Lives, int Potions);

    [JsonObject(ItemRequired = Required.Always)]
    private sealed record CoopSaveFile(int Version, int Area, int Hero, int Health, int Lives, int Potions, PartnerSave Partner,
        [property: JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Populate)]
        [property: DefaultValue(Difficulty.Arcade)] Difficulty Difficulty = Difficulty.Arcade);

    private static int HealthLimit(Difficulty difficulty) => (difficulty == Difficulty.Easy ? 4 : Game.HealthSlots) * Game.HealthPerSlot;

    internal static string DefaultFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeanTheCoder", "GoldenAxe", "save.json");

    public bool Save(AreaCheckpoint checkpoint)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            // Replace the old save only once the new one is complete.
            var temporary = file + ".tmp";
            object save = checkpoint.Partner is { } partner
                ? new CoopSaveFile(CoopVersion, checkpoint.Area, checkpoint.Hero, checkpoint.Health, checkpoint.Lives,
                    checkpoint.Potions, new PartnerSave(partner.Hero, partner.Health, partner.Lives, partner.Potions), checkpoint.Difficulty)
                : new SaveFile(SoloVersion, checkpoint.Area, checkpoint.Hero, checkpoint.Health, checkpoint.Lives, checkpoint.Potions, checkpoint.Difficulty);
            File.WriteAllText(temporary, JsonConvert.SerializeObject(save));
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
            var text = File.ReadAllText(file);
            var version = JObject.Parse(text)["Version"] is { Type: JTokenType.Integer } token ? (long?)token : null;
            AreaCheckpoint checkpoint;
            if (version == SoloVersion)
            {
                var save = JsonConvert.DeserializeObject<SaveFile>(text);
                if (save == null || save.Health > (save.Difficulty == Difficulty.Easy ? 48 : 64))
                    return null;
                // Earlier version 1 saves had four 16 HP bars.
                checkpoint = new AreaCheckpoint(save.Area, save.Hero, Math.Min(save.Health, HealthLimit(save.Difficulty)), save.Lives, save.Potions, save.Difficulty);
            }
            else if (version == CoopVersion)
            {
                var save = JsonConvert.DeserializeObject<CoopSaveFile>(text);
                var limit = save == null ? 0 : HealthLimit(save.Difficulty);
                if (save == null || save.Health > limit || save.Partner.Health > limit)
                    return null;
                var partner = save.Partner;
                checkpoint = new AreaCheckpoint(save.Area, save.Hero, save.Health, save.Lives, save.Potions, save.Difficulty)
                {
                    Partner = new PlayerCheckpoint(partner.Hero, partner.Health, partner.Lives, partner.Potions)
                };
            }
            else
                return null;
            return checkpoint.IsValid ? checkpoint : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidCastException or OverflowException)
        {
            System.Diagnostics.Trace.TraceWarning(e.Message);
            return null;
        }
    }
}
