namespace TirelessDuty.Core;

/// <summary>Reads what someone types to run a duty, such as "sastasha unrestricted 5".</summary>
public static class RunRequest
{
    public const string Example = "run sastasha unrestricted 5";

    private static readonly Dictionary<string, EntryMode> Modes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["support"] = EntryMode.Support,
        ["trust"] = EntryMode.Trust,
        ["squadron"] = EntryMode.Squadron,
        ["players"] = EntryMode.Matched,
        ["unrestricted"] = EntryMode.Unrestricted,
        ["unsynced"] = EntryMode.Unrestricted,
    };

    /// <summary>
    /// The duty comes first, by its name, a part of it or the number of its territory. How to enter it and how many runs may follow.
    /// "palace 51 100" are floors of a deep dungeon.
    /// "leveling" takes the best duty each time, and then the number is the level to reach. "leveling all" does that with every job.
    /// </summary>
    /// <exception cref="FormatException">It isn't clear what is meant.</exception>
    public static PlanEntry Read(string text, IReadOnlyList<DutyInfo> duties)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (words.Count == 0)
            throw new FormatException($"Name a duty, for example \"{Example}\".");

        if (ReadFloors(words, duties) is { } floors)
            return floors;

        // Some names end with a number themselves.
        if (Named(string.Join(' ', words), duties) is { } whole)
            return PlanEntry.Duty(whole.Id, UsualMode(whole));

        int? number = null;
        EntryMode? mode = null;
        while (words.Count > 1)
        {
            if (number is null && int.TryParse(words[^1], out var given))
                number = given;
            else if (mode is null && Modes.TryGetValue(words[^1], out var wanted))
                mode = wanted;
            else
                break;
            words.RemoveAt(words.Count - 1);
        }

        if (number < 1)
            throw new FormatException("The number has to be at least 1.");
        var name = string.Join(' ', words);
        var allJobs = name.Equals("leveling all", StringComparison.OrdinalIgnoreCase);
        if (allJobs || name.Equals("leveling", StringComparison.OrdinalIgnoreCase))
        {
            return mode is null or EntryMode.Support or EntryMode.Trust
                ? PlanEntry.Leveling(mode ?? EntryMode.Support, number ?? 0) with { AllJobs = allJobs }
                : throw new FormatException("Leveling works with \"support\" or \"trust\".");
        }

        var duty = Named(name, duties) ?? Find(name, duties);
        return PlanEntry.Duty(duty.Id, mode ?? UsualMode(duty), number ?? 1);
    }

    /// <summary>"palace 51 100" goes from floor 51 to 100. Null when no deep dungeon is meant.</summary>
    private static PlanEntry? ReadFloors(List<string> words, IReadOnlyList<DutyInfo> duties)
    {
        var numbers = words.Skip(1).Select(x => int.TryParse(x, out var floor) ? floor : -1).ToList();
        if (numbers.Count > 2 || numbers.Contains(-1) || DeepDungeonFloors.All.FirstOrDefault(x => x.Word.Equals(words[0], StringComparison.OrdinalIgnoreCase)) is not { } dungeon)
            return null;
        var from = numbers.Count > 0 ? numbers[0] : 1;
        var to = numbers.Count > 1 ? numbers[1] : from;
        if (from < 1 || to < from || to > dungeon.LastFloor)
            throw new FormatException($"The floors have to be from 1 to {dungeon.LastFloor}, the first one first.");
        var set = dungeon.SetOf(from);
        return duties.Any(x => x.Id == set.Duty)
            ? PlanEntry.Duty(set.Duty, EntryMode.DeepDungeon) with { LastFloor = dungeon.SetOf(to).Last }
            : throw new FormatException("The game doesn't have these floors.");
    }

    private static DutyInfo? Named(string name, IReadOnlyList<DutyInfo> duties) => uint.TryParse(name, out var territory)
        ? duties.FirstOrDefault(x => x.TerritoryId == territory)
        : duties.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static DutyInfo Find(string part, IReadOnlyList<DutyInfo> duties)
    {
        var found = duties.Where(x => x.Name.Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new FormatException($"There is no duty called \"{part}\"."),
            _ => throw new FormatException($"\"{part}\" could be {string.Join(", ", found.Take(5).Select(x => x.Name))}{(found.Count > 5 ? " and others" : "")}."),
        };
    }

    /// <summary>The only way in, or the one that doesn't involve anybody else. Real players have to be asked for.</summary>
    private static EntryMode UsualMode(DutyInfo duty) => duty.Kind switch
    {
        DutyKind.Variant => EntryMode.Variant,
        DutyKind.Lesson => EntryMode.Lesson,
        DutyKind.Crucible => EntryMode.Crucible,
        DutyKind.DeepDungeon => EntryMode.DeepDungeon,
        _ => duty.HasSupport ? EntryMode.Support : EntryMode.Unrestricted,
    };
}
