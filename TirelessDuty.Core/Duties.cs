namespace TirelessDuty.Core;

public enum DutyKind
{
    Dungeon,
    Trial,
    Raid,
    AllianceRaid,
    Guildhest,
    Variant,

    /// <summary>A lesson in the Hall of the Novice.</summary>
    Lesson,

    /// <summary>A board of the Crucible of the Unbroken.</summary>
    Crucible,
    Other,

    /// <summary>Ten floors of a deep dungeon.</summary>
    DeepDungeon,
}

public sealed record DutyInfo(uint Id, uint TerritoryId, string Name, DutyKind Kind)
{
    public int RequiredLevel { get; init; }

    public int RequiredItemLevel { get; init; }

    public int PartySize { get; init; } = 4;

    public int Parties { get; init; } = 1;

    public int Tanks { get; init; } = 1;

    public int Healers { get; init; } = 1;

    public bool HasSupport { get; init; }

    public bool HasTrust { get; init; }

    /// <summary>The place in the list of the own squadron's missions, or -1.</summary>
    public int SquadronIndex { get; init; } = -1;

    /// <summary>Extreme, savage and the like. These aren't for strangers who don't expect a plugin.</summary>
    public bool IsHighEnd { get; init; }

    public bool AllowsUnrestricted { get; init; }

    public int Order { get; init; }
}

public sealed record RouletteInfo(byte Id, string Name)
{
    public int RequiredLevel { get; init; }

    public int RequiredItemLevel { get; init; }

    public int PartySize { get; init; } = 4;

    public int Tanks { get; init; } = 1;

    public int Healers { get; init; } = 1;

    public int Order { get; init; }
}

public enum EntryMode
{
    /// <summary>With the game's own NPCs.</summary>
    Support,

    /// <summary>With other players through the Duty Finder.</summary>
    Matched,

    /// <summary>Unrestricted party: at full level, alone or with the own party.</summary>
    Unrestricted,

    /// <summary>With the Scions, who gain levels on the way.</summary>
    Trust,

    /// <summary>With the own Grand Company squadron.</summary>
    Squadron,
    Variant,
    Lesson,
    Crucible,

    /// <summary>With a save of the deep dungeon, alone or with the own party.</summary>
    DeepDungeon,
}

/// <summary>One thing to queue for.</summary>
public sealed record PlanEntry
{
    public bool IsRoulette { get; init; }

    /// <summary>The duty, or the roulette.</summary>
    public uint Id { get; init; }

    public EntryMode Mode { get; init; }

    public int Runs { get; init; } = 1;

    /// <summary>Left out once today's bonus is earned.</summary>
    public bool OnlyForBonus { get; init; }

    /// <summary>Always the best duty for the level the character has by then.</summary>
    public bool IsLeveling { get; init; }

    /// <summary>For leveling: goes on until this level, however many runs it takes.</summary>
    public int UntilLevel { get; init; }

    /// <summary>For leveling: goes through the jobs of all gearsets, and not just the one that is worn.</summary>
    public bool AllJobs { get; init; }

    public JobOrder Order { get; init; }

    /// <summary>For a roulette: changes to a gearset with the role that gets the bonus.</summary>
    public bool AsNeeded { get; init; }

    /// <summary>This week's tomestones: always the duty that gives them the fastest, until there are no more this week.</summary>
    public bool IsWeekly { get; init; }

    /// <summary>Goes on until the player has this item, or has learned what it gives.</summary>
    public uint UntilItem { get; init; }

    public int UntilCount { get; init; } = 1;

    /// <summary>Goes on until everything that drops there is collected.</summary>
    public bool UntilCollected { get; init; }

    /// <summary>What it is depends on the level, the gear and what is known by then.</summary>
    public bool IsOpen => this.IsLeveling || this.IsWeekly;

    /// <summary>Ends once something is reached, and not with a number of runs.</summary>
    public bool EndsWithGoal => this.EndsWithLevel || this.IsWeekly || this.UntilItem > 0 || this.UntilCollected;

    /// <summary>Ends with a level, and not with a number of runs.</summary>
    public bool EndsWithLevel => this.IsLeveling && (this.AllJobs || this.UntilLevel > 0);

    /// <summary>For a variant dungeon: which of its ways to take. Zero lets the path decide.</summary>
    public int Route { get; init; }

    /// <summary>For the Crucible: the player's own list of familiars and items to use. Empty for the one of the moment.</summary>
    public string Favorites { get; init; } = "";

    /// <summary>For a deep dungeon: goes on until this floor, ten by ten. Zero ends with the first ten.</summary>
    public int LastFloor { get; init; }

    /// <summary>The number of the gearset to change to before it, or zero to stay as you are.</summary>
    public int Gearset { get; init; }

    public static PlanEntry Duty(uint id, EntryMode mode, int runs = 1) => new() { Id = id, Mode = mode, Runs = runs };

    public static PlanEntry Roulette(byte id, bool onlyForBonus = true) =>
        new() { IsRoulette = true, Id = id, Mode = EntryMode.Matched, OnlyForBonus = onlyForBonus };

    public static PlanEntry Weekly() => new() { IsWeekly = true, Mode = EntryMode.Support };

    /// <param name="mode">Duty Support or Trust.</param>
    public static PlanEntry Leveling(EntryMode mode, int untilLevel) => new() { IsLeveling = true, Mode = mode, UntilLevel = untilLevel };
}

public sealed record PlayerFacts
{
    public int Level { get; init; }

    public int ItemLevel { get; init; }

    public JobRole Role { get; init; }

    /// <summary>Everyone, with the player. 1 without a party.</summary>
    public IReadOnlyList<JobRole> Party { get; init; } = [];

    public bool LeadsParty { get; init; } = true;

    /// <summary>Whether the game lets the player into the duty.</summary>
    public bool IsUnlocked { get; init; } = true;

    public int PartySize => Math.Max(this.Party.Count, 1);
}

/// <summary>Finds out why the game would refuse a queue, before asking it.</summary>
public static class QueueRules
{
    public static string? FindProblem(DutyInfo duty, EntryMode mode, PlayerFacts player)
    {
        if (FindCommon(player, duty.RequiredLevel, duty.Name) is { } common)
            return common;

        switch (mode)
        {
            case EntryMode.Support when !duty.HasSupport:
                return $"{duty.Name} has no Duty Support.";
            case EntryMode.Trust when !duty.HasTrust:
                return $"{duty.Name} can't be played with Trust.";
            case EntryMode.Squadron when duty.SquadronIndex < 0:
                return $"{duty.Name} is no mission for a squadron.";
            case EntryMode.Variant when duty.Kind != DutyKind.Variant:
                return $"{duty.Name} is no variant dungeon.";
            case EntryMode.Lesson when duty.Kind != DutyKind.Lesson:
                return $"{duty.Name} isn't in the Hall of the Novice.";
            case EntryMode.Crucible when duty.Kind != DutyKind.Crucible:
                return $"{duty.Name} isn't in the Crucible of the Unbroken.";
            case EntryMode.DeepDungeon when duty.Kind != DutyKind.DeepDungeon:
                return $"{duty.Name} is no deep dungeon.";
            case EntryMode.Matched or EntryMode.Unrestricted when duty.Kind is DutyKind.Variant or DutyKind.Lesson or DutyKind.Crucible or DutyKind.DeepDungeon:
                return $"{duty.Name} isn't in the Duty Finder.";
            case EntryMode.Support or EntryMode.Trust or EntryMode.Squadron or EntryMode.Lesson or EntryMode.Crucible when player.PartySize > 1:
                return "That is only for one player. Leave the party first.";
            case EntryMode.Unrestricted when !duty.AllowsUnrestricted:
                return $"{duty.Name} can't be entered with an unrestricted party.";
            case EntryMode.Unrestricted or EntryMode.DeepDungeon:
                return player.PartySize > duty.PartySize * duty.Parties ? $"The party is too big for {duty.Name}." : null;
        }

        if (duty.RequiredItemLevel > player.ItemLevel)
            return $"{duty.Name} needs item level {duty.RequiredItemLevel}. Yours is {player.ItemLevel}.";
        if (mode != EntryMode.Matched)
            return null;
        if (duty.IsHighEnd && player.PartySize < duty.PartySize * duty.Parties)
            return $"{duty.Name} is high-end. It needs a full party of your own.";
        return FindPartyProblem(player, duty.PartySize, duty.Tanks, duty.Healers, duty.Name);
    }

    public static string? FindProblem(RouletteInfo roulette, PlayerFacts player)
    {
        if (FindCommon(player, roulette.RequiredLevel, roulette.Name) is { } common)
            return common;
        if (roulette.RequiredItemLevel > player.ItemLevel)
            return $"{roulette.Name} needs item level {roulette.RequiredItemLevel}. Yours is {player.ItemLevel}.";
        return FindPartyProblem(player, roulette.PartySize, roulette.Tanks, roulette.Healers, roulette.Name);
    }

    private static string? FindCommon(PlayerFacts player, int level, string name) =>
        player.Role == JobRole.None ? "Change to a combat job first." :
        !player.LeadsParty ? "Only the party leader can queue." :
        player.Level < level ? $"{name} needs level {level}. You are level {player.Level}." :
        !player.IsUnlocked ? $"{name} isn't unlocked yet." : null;

    private static string? FindPartyProblem(PlayerFacts player, int size, int tanks, int healers, string name)
    {
        if (player.PartySize > size)
            return $"The party is too big for {name}.";
        if (player.PartySize == 1)
            return null;
        var dps = size - tanks - healers;
        return player.Party.Count(x => x == JobRole.Tank) > tanks ? $"The party has too many tanks for {name}." :
            player.Party.Count(x => x == JobRole.Healer) > healers ? $"The party has too many healers for {name}." :
            player.Party.Count(x => x is JobRole.Melee or JobRole.Ranged) > dps ? $"The party has too many damage dealers for {name}." : null;
    }
}
