namespace TirelessDuty.Core;

public enum JobRole
{
    None,
    Tank,
    Healer,
    Melee,
    Ranged,
}

/// <summary>Jobs and groups of jobs by the names that path files use.</summary>
public static class JobGroups
{
    private static readonly Dictionary<string, uint[]> Known = Build();

    private static readonly HashSet<uint> TankJobs = [.. Known["Tanks"]];
    private static readonly HashSet<uint> HealerJobs = [.. Known["Healers"]];
    private static readonly HashSet<uint> MeleeJobs = [.. Known["Melee"]];
    private static readonly HashSet<uint> RangedJobs = [.. Known["Aiming"], .. Known["Casters"]];

    public static JobRole RoleOf(uint jobId) =>
        TankJobs.Contains(jobId) ? JobRole.Tank :
        HealerJobs.Contains(jobId) ? JobRole.Healer :
        MeleeJobs.Contains(jobId) ? JobRole.Melee :
        RangedJobs.Contains(jobId) ? JobRole.Ranged : JobRole.None;

    /// <summary>How close a job that fights from afar has to stand to hit a whole group, or null when it can stay where it is.</summary>
    public static float? GroupRange(uint jobId, int level) => jobId switch
    {
        24 when level >= 45 => 5,
        28 when level >= 46 => 3,
        40 when level >= 26 => 3,
        5 or 23 or 31 when level >= 18 => 8,
        38 when level >= 15 => 3,
        _ => null,
    };

    /// <summary>Every job, without the classes they start as.</summary>
    public static IReadOnlyList<uint> Jobs { get; } = [19, 21, 32, 37, 24, 28, 33, 40, 20, 22, 30, 34, 39, 41, 23, 31, 38, 25, 27, 35, 42, 36, 43];

    /// <summary>Blue mages and beastmasters don't play with strangers.</summary>
    public static bool IsLimited(uint jobId) => jobId is 36 or 43;

    /// <summary>Whether every name in a list such as "Tanks, Bard" is known.</summary>
    public static bool IsKnown(string names) => Split(names) is { Length: > 0 } parts && parts.All(Known.ContainsKey);

    public static bool Contains(string names, uint jobId) =>
        Split(names).Any(x => Known.TryGetValue(x, out var jobs) && jobs.Contains(jobId));

    private static string[] Split(string names) =>
        names.Split([',', '|'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // The base class counts as its job.
    private static Dictionary<string, uint[]> Build()
    {
        var jobs = new Dictionary<string, uint[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Paladin"] = [19, 1],
            ["Warrior"] = [21, 3],
            ["Dark_Knight"] = [32],
            ["Gunbreaker"] = [37],
            ["White_Mage"] = [24, 6],
            ["Scholar"] = [28],
            ["Astrologian"] = [33],
            ["Sage"] = [40],
            ["Monk"] = [20, 2],
            ["Dragoon"] = [22, 4],
            ["Ninja"] = [30, 29],
            ["Samurai"] = [34],
            ["Reaper"] = [39],
            ["Viper"] = [41],
            ["Bard"] = [23, 5],
            ["Machinist"] = [31],
            ["Dancer"] = [38],
            ["Black_Mage"] = [25, 7],
            ["Summoner"] = [27, 26],
            ["Red_Mage"] = [35],
            ["Pictomancer"] = [42],
            ["Blue_Mage"] = [36],
            ["Beastmaster"] = [43],
        };

        void Group(string name, params string[] members) => jobs[name] = [.. members.SelectMany(x => jobs[x]).Distinct()];
        Group("Tanks", "Paladin", "Warrior", "Dark_Knight", "Gunbreaker");
        Group("Healers", "White_Mage", "Scholar", "Astrologian", "Sage");
        Group("Striking", "Monk", "Samurai", "Beastmaster");
        Group("Maiming", "Dragoon", "Reaper");
        Group("Scouting", "Ninja", "Viper");
        Group("Melee", "Striking", "Maiming", "Scouting");
        Group("Aiming", "Bard", "Machinist", "Dancer");
        Group("Casters", "Black_Mage", "Summoner", "Red_Mage", "Pictomancer", "Blue_Mage");
        Group("DPS", "Melee", "Aiming", "Casters");
        Group("All", "Tanks", "Healers", "DPS");
        return jobs;
    }
}
