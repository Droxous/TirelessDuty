namespace TirelessDuty.Core;

/// <summary>
/// The settings that Tireless changes in AutoDuty before it starts a duty. Tireless Duty answers for them, so Tireless works
/// with it as it is.
/// </summary>
public sealed class AutoDutyAnswers
{
    private static readonly Dictionary<string, string[]> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Meta.Unsynced"] = ["False", "True"],
        ["Meta.AutoDutyModeEnum"] = ["Looping"],
        ["Meta.DutyModeEnum"] = ["Support", "Regular", "Trial", "Raid", "Variant"],
        ["DutyConfig.AutoExitDuty"] = ["True", "False"],
        // It only leaves a dungeon early when it can't go on.
        ["DutyConfig.OnlyExitWhenDutyDone"] = ["True"],
        ["DutyConfig.LootTreasure"] = ["True", "False"],
        ["DutyConfig.LootBossTreasureOnly"] = ["False", "True"],
    };

    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Empty for a setting that doesn't exist here, as AutoDuty does it.</summary>
    public string Get(string key) => this.values.TryGetValue(key, out var value) ? value : Known.TryGetValue(key, out var allowed) ? allowed[0] : "";

    /// <summary>Returns false, and changes nothing, for a value that isn't supported.</summary>
    public bool Set(string key, string value)
    {
        if (!Known.TryGetValue(key, out var allowed) || allowed.FirstOrDefault(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)) is not { } known)
            return false;
        this.values[key] = known;
        return true;
    }

    public void Reset() => this.values.Clear();

    public bool Loot => this.Get("DutyConfig.LootTreasure") == "True";

    /// <summary>Null when it would queue with other players: only someone who knows that they do may start that.</summary>
    public EntryMode? Mode => this.Get("Meta.DutyModeEnum") switch
    {
        "Support" => EntryMode.Support,
        "Variant" => EntryMode.Variant,
        _ => this.Get("Meta.Unsynced") == "True" ? EntryMode.Unrestricted : null,
    };
}
