namespace TirelessDuty.Core;

/// <summary>Who comes along with Trust.</summary>
public enum TrustChoice
{
    /// <summary>The party the game proposes.</summary>
    Game,

    /// <summary>The ones the player picked, as far as they fit.</summary>
    Own,

    /// <summary>The lowest level first, so that all of them grow.</summary>
    LevelThem,

    /// <summary>The highest level first, so that the best duty is open to the player.</summary>
    LevelMe,
}

/// <param name="Index">The place in the game's list.</param>
/// <param name="Id">Which Scion it is, in this duty.</param>
public sealed record TrustMember(int Index, byte Id, string Name, uint JobId, int Level, bool IsAtLimit)
{
    /// <summary>G'raha Tia takes any place in the party.</summary>
    private static readonly byte[] AllRounders = [8, 9, 10];

    public bool FitsAnywhere => AllRounders.Contains(this.Id);

    public JobRole Role => JobGroups.RoleOf(this.JobId);
}

/// <param name="Index">The place in the game's list.</param>
/// <param name="Class">As the game counts them, from the gladiator to the rogue.</param>
public sealed record SquadronMember(int Index, int Class, int Level, bool IsSelected)
{
    public JobRole Role => this.Class switch
    {
        0 or 2 => JobRole.Tank,
        5 => JobRole.Healer,
        1 or 3 or 8 => JobRole.Melee,
        _ => JobRole.Ranged,
    };
}

/// <summary>Puts parties of one tank, one healer and two damage dealers together, with the player as one of them.</summary>
public static class CompanionRules
{
    private const int Others = 3;

    /// <summary>
    /// The three who come along, or fewer when nobody else fits.
    /// </summary>
    /// <param name="members">Everyone who is there.</param>
    /// <param name="player">The role of the player.</param>
    /// <param name="level">What the duty asks for.</param>
    /// <param name="own">The names the player picked.</param>
    public static IReadOnlyList<TrustMember> Choose(IEnumerable<TrustMember> members, JobRole player, int level, TrustChoice choice, IReadOnlyCollection<string> own)
    {
        var able = members.Where(x => x.Level >= level);
        // Whoever can't grow anymore only fills up.
        var wanted = choice switch
        {
            TrustChoice.LevelThem => able.OrderBy(x => x.IsAtLimit).ThenBy(x => x.Level),
            TrustChoice.LevelMe => able.OrderByDescending(x => x.Level),
            TrustChoice.Own => able.OrderByDescending(x => own.Contains(x.Name)),
            _ => able.OrderBy(x => x.Index),
        };

        var open = Open(player);
        var party = new List<TrustMember>();
        // Whoever fits anywhere takes what the others leave.
        foreach (var member in wanted)
        {
            if (party.Count == Others)
                break;
            if (!member.FitsAnywhere && open.GetValueOrDefault(Group(member.Role)) == 0 || party.Any(x => x.Name == member.Name))
                continue;
            party.Add(member);
            if (!member.FitsAnywhere)
                open[Group(member.Role)]--;
        }

        return party;
    }

    /// <summary>
    /// The level that decides about the duty: that of the player, or of whoever is behind.
    /// </summary>
    public static int LevelOf(IReadOnlyCollection<TrustMember> members, JobRole player, int level, TrustChoice choice, IReadOnlyCollection<string> own)
    {
        // Whoever is at their own limit must not hold the others back.
        var party = Choose(members.Where(x => choice != TrustChoice.LevelThem || !x.IsAtLimit || x.Level >= level), player, 0, choice, own);
        if (party.Count < Others)
            party = Choose(members, player, 0, choice, own);
        return party.Count < Others ? 0 : Math.Min(level, party.Min(x => x.Level));
    }

    /// <summary>The three lowest members who are allowed in, or fewer when nobody else fits.</summary>
    public static IReadOnlyList<SquadronMember> Choose(IEnumerable<SquadronMember> members, JobRole player, int level)
    {
        var open = Open(player);
        var party = new List<SquadronMember>();
        foreach (var member in members.Where(x => x.Level >= level).OrderBy(x => x.Level).ThenBy(x => x.Index))
        {
            if (open.GetValueOrDefault(Group(member.Role)) == 0)
                continue;
            open[Group(member.Role)]--;
            party.Add(member);
        }

        return party;
    }

    private static JobRole Group(JobRole role) => role == JobRole.Ranged ? JobRole.Melee : role;

    private static Dictionary<JobRole, int> Open(JobRole player)
    {
        var open = new Dictionary<JobRole, int> { [JobRole.Tank] = 1, [JobRole.Healer] = 1, [JobRole.Melee] = 2 };
        if (open.ContainsKey(Group(player)))
            open[Group(player)]--;
        return open;
    }
}
