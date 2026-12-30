using TirelessDuty.Core;

namespace TirelessDuty.Crucible;

/// <summary>The familiars of one character, as far as their ranks were read.</summary>
public sealed class CrucibleCollection
{
    public List<Familiar> Familiars { get; set; } = [];

    /// <summary>Whoever was on a board since then. They have grown.</summary>
    public HashSet<uint> Outdated { get; set; } = [];
}

/// <summary>How the Crucible of the Unbroken is played.</summary>
public sealed class CrucibleSettings
{
    public CrucibleDegree Degree { get; set; }

    public CrucibleTeamChoice Team { get; set; }

    public CrucibleLeveling Leveling { get; set; } = CrucibleLeveling.ThreeFewer;

    /// <summary>For a team of the strongest.</summary>
    public int MostFamiliars { get; set; } = CrucibleTeams.Largest;

    /// <summary>Only familiars of this family, or zero for all.</summary>
    public int Family { get; set; }

    public List<uint> OwnTeam { get; set; } = [];

    /// <summary>Who comes first among equals, in this order.</summary>
    public List<uint> FavoriteFamiliars { get; set; } = [];

    /// <summary>Who never comes along, unless the player picks the team.</summary>
    public HashSet<uint> AvoidedFamiliars { get; set; } = [];

    /// <summary>Who only fights when there aren't enough others.</summary>
    public HashSet<uint> SparedFamiliars { get; set; } = [];

    public CrucibleWay Way { get; set; }

    public bool PickFighters { get; set; } = true;

    public bool TakeLoot { get; set; } = true;

    public bool TakeTreasure { get; set; } = true;

    public bool Shop { get; set; } = true;

    public bool Rest { get; set; } = true;

    public bool UseItems { get; set; } = true;

    /// <summary>Leaves out gear that does nothing without another piece.</summary>
    public bool RespectNeeds { get; set; } = true;

    /// <summary>In percent, like the other two.</summary>
    public int HealInFights { get; set; } = 40;

    public int HealOnBoard { get; set; } = 60;

    /// <summary>A familiar with less health sleeps at a camp.</summary>
    public int RestBelow { get; set; } = 60;

    /// <summary>What to take and buy first, in this order.</summary>
    public List<uint> FavoriteItems { get; set; } = [];

    /// <summary>What is never taken, bought or used, and sold in the shop.</summary>
    public HashSet<uint> BlockedItems { get; set; } = [];

    /// <summary>By the content ID of the character.</summary>
    public Dictionary<ulong, CrucibleCollection> Collections { get; set; } = [];

    public CrucibleTeamOptions GetTeamOptions() => new()
    {
        Choice = this.Team,
        Leveling = this.Leveling,
        Most = this.MostFamiliars,
        Family = this.Family,
        Favorites = this.FavoriteFamiliars,
        Avoided = this.AvoidedFamiliars,
        Own = this.OwnTeam,
    };

    public CrucibleCollection CollectionOf(ulong character)
    {
        if (!this.Collections.TryGetValue(character, out var collection))
            this.Collections[character] = collection = new CrucibleCollection();
        return collection;
    }

    /// <summary>A map of the board in a window of its own.</summary>
    public bool ShowBoard { get; set; }
}
