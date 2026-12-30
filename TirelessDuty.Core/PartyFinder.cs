namespace TirelessDuty.Core;

public enum PartyLoot
{
    Any,
    Normal,
    GreedOnly,
    Lootmaster,
}

[Flags]
public enum PartyLanguages
{
    /// <summary>For a party: not known. For a wish: all of them.</summary>
    None = 0,
    Japanese = 1,
    English = 2,
    German = 4,
    French = 8,
}

public enum PartySync
{
    Either,
    Unrestricted,
    Restricted,
}

public enum SeatWish
{
    MyJob,
    MyRole,
    Any,
}

/// <summary>One slot of a party.</summary>
/// <param name="Accepts">The jobs that may take it.</param>
/// <param name="Job">Who is there, or zero.</param>
public sealed record PartySeat(IReadOnlyCollection<uint> Accepts, uint Job)
{
    public bool IsFree => this.Job == 0;
}

/// <summary>A party in the Party Finder. The names and comments of others are only for the screen.</summary>
public sealed record PartyListing(ulong Id, uint Duty)
{
    public string Leader { get; init; } = "";

    public string Comment { get; init; } = "";

    /// <summary>The number that the game gives the kind of duty in the Party Finder.</summary>
    public uint Category { get; init; }

    public int Slots { get; init; }

    public int Filled { get; init; }

    /// <summary>For an alliance the game only tells the first of them.</summary>
    public IReadOnlyList<PartySeat> Seats { get; init; } = [];

    /// <summary>What everyone needs, or zero.</summary>
    public int ItemLevel { get; init; }

    public PartyLoot Loot { get; init; } = PartyLoot.Normal;

    public PartyLanguages Languages { get; init; }

    public bool IsUnrestricted { get; init; }

    public bool HasPassword { get; init; }

    public bool EachJobOnce { get; init; }

    /// <summary>The player leads it.</summary>
    public bool IsOwn { get; init; }

    public DateTime EndsAt { get; init; }

    public int Free => Math.Max(0, this.Slots - this.Filled);
}

/// <summary>Who looks for a party.</summary>
public sealed record PartySeeker(uint Job, int ItemLevel);

/// <summary>Which party the player wants.</summary>
public sealed record PartyWish
{
    /// <summary>Zero as long as none is picked.</summary>
    public uint Duty { get; init; }

    public SeatWish Seat { get; init; }

    public int LeastFilled { get; init; } = 1;

    public int LeastFree { get; init; } = 1;

    public PartySync Sync { get; init; }

    public PartyLoot Loot { get; init; }

    public PartyLanguages Languages { get; init; }

    /// <summary>The item level that the party asks for. Zero for no limit, like the next one.</summary>
    public int LowestItemLevel { get; init; }

    public int HighestItemLevel { get; init; }

    /// <summary>All of these are in the comment. Separated by commas, like the next one.</summary>
    public string Words { get; init; } = "";

    /// <summary>None of these is.</summary>
    public string BadWords { get; init; } = "";

    public bool WithoutPassword { get; init; } = true;
}

/// <summary>Compares parties with a wish.</summary>
public static class PartyMatch
{
    /// <summary>Why it isn't what the player wants, or null.</summary>
    public static string? FindProblem(PartyListing party, PartyWish wish, PartySeeker seeker)
    {
        if (party.Duty == 0 || party.Duty != wish.Duty)
            return "It is for another duty.";
        if (party.IsOwn)
            return "It is your own.";
        if (party.Free == 0)
            return "It is full.";
        if (party.HasPassword && wish.WithoutPassword)
            return "It has a password.";
        if (party.Filled < wish.LeastFilled)
            return $"Only {party.Filled} of {party.Slots} are there.";
        if (party.Free < wish.LeastFree)
            return $"Only {party.Free} of {party.Slots} slots are free.";
        if (wish.Sync != PartySync.Either && party.IsUnrestricted != (wish.Sync == PartySync.Unrestricted))
            return party.IsUnrestricted ? "It is unrestricted." : "It isn't unrestricted.";
        if (wish.Loot != PartyLoot.Any && party.Loot != wish.Loot)
            return "It has another loot rule.";
        if (FindLanguageProblem(party.Languages, wish) is { } language)
            return language;
        if (party.ItemLevel > seeker.ItemLevel)
            return $"It asks for item level {party.ItemLevel}. Yours is {seeker.ItemLevel}.";
        if (party.ItemLevel < wish.LowestItemLevel)
            return party.ItemLevel == 0 ? "It doesn't ask for an item level." : $"It only asks for item level {party.ItemLevel}.";
        if (wish.HighestItemLevel > 0 && party.ItemLevel > wish.HighestItemLevel)
            return $"It asks for item level {party.ItemLevel}.";
        if (Split(wish.Words).FirstOrDefault(x => !Contains(party.Comment, x)) is { } missing)
            return $"\"{missing}\" isn't in the comment.";
        if (Split(wish.BadWords).FirstOrDefault(x => Contains(party.Comment, x)) is { } bad)
            return $"\"{bad}\" is in the comment.";
        return FindSeatProblem(party, wish.Seat, seeker.Job);
    }

    /// <summary>The same for the language alone, which the game tells late.</summary>
    public static string? FindLanguageProblem(PartyLanguages languages, PartyWish wish) =>
        wish.Languages != PartyLanguages.None && languages != PartyLanguages.None && (languages & wish.Languages) == 0 ? "It is for other languages." : null;

    /// <summary>The fullest first. Among equals, whoever stays the longest.</summary>
    public static List<PartyListing> Sort(IEnumerable<PartyListing> parties) =>
        [.. parties.OrderBy(x => x.Free).ThenByDescending(x => x.EndsAt).ThenBy(x => x.Id)];

    private static string? FindSeatProblem(PartyListing party, SeatWish wish, uint job)
    {
        if (wish == SeatWish.Any)
            return null;
        if (wish == SeatWish.MyJob && party.EachJobOnce && party.Seats.Any(x => x.Job == job))
            return "Your job is there already, and it takes each job only once.";
        var role = JobGroups.RoleOf(job);
        if (party.Seats.Any(x => x.IsFree && (wish == SeatWish.MyJob ? x.Accepts.Contains(job) : role != JobRole.None && x.Accepts.Any(y => JobGroups.RoleOf(y) == role))))
            return null;
        // One of the slots that the game doesn't tell may still be right.
        if (party.Slots > party.Seats.Count)
            return null;
        return wish == SeatWish.MyJob ? "No slot is free for your job." : "No slot is free for your role.";
    }

    private static string[] Split(string words) => words.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static bool Contains(string comment, string word) => comment.Contains(word, StringComparison.OrdinalIgnoreCase);
}
