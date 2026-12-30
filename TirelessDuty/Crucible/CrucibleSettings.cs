using TirelessDuty.Core;

namespace TirelessDuty.Crucible;

/// <summary>The familiars of one character, as far as their ranks were read.</summary>
public sealed class CrucibleCollection
{
    public List<Familiar> Familiars { get; set; } = [];

    /// <summary>Whoever was on a board since then. They have grown.</summary>
    public HashSet<uint> Outdated { get; set; } = [];
}

/// <summary>Which familiars and items the player likes, under a name of its own.</summary>
public sealed class CrucibleList
{
    public List<uint> OwnTeam { get; set; } = [];

    public List<uint> FavoriteFamiliars { get; set; } = [];

    public HashSet<uint> AvoidedFamiliars { get; set; } = [];

    public HashSet<uint> SparedFamiliars { get; set; } = [];

    public List<uint> FavoriteItems { get; set; } = [];

    public HashSet<uint> BlockedItems { get; set; } = [];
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

    public const string FirstList = "Standard";

    /// <summary>The name of the list that the six above belong to.</summary>
    public string List { get; set; } = FirstList;

    /// <summary>All lists as they were left. The one in use can be older here.</summary>
    public Dictionary<string, CrucibleList> Lists { get; set; } = [];

    public IEnumerable<string> ListNames => this.Lists.Keys.Append(this.List).Distinct().Order();

    /// <summary>Changes to another list. Returns false when there is none with this name.</summary>
    public bool Use(string name)
    {
        if (name == this.List)
            return true;
        if (!this.Lists.TryGetValue(name, out var list))
            return false;
        this.Keep();
        this.List = name;
        // Copies, so that changes only go to the list in use.
        (this.OwnTeam, this.FavoriteFamiliars, this.FavoriteItems) = ([.. list.OwnTeam], [.. list.FavoriteFamiliars], [.. list.FavoriteItems]);
        (this.AvoidedFamiliars, this.SparedFamiliars, this.BlockedItems) = ([.. list.AvoidedFamiliars], [.. list.SparedFamiliars], [.. list.BlockedItems]);
        return true;
    }

    /// <summary>Goes on with a copy of the list in use.</summary>
    public void CopyList(string name)
    {
        this.Keep();
        this.List = name;
        this.Keep();
    }

    /// <summary>Not for the one in use.</summary>
    public void DeleteList(string name)
    {
        if (name != this.List)
            this.Lists.Remove(name);
    }

    private void Keep() => this.Lists[this.List] = new CrucibleList
    {
        OwnTeam = [.. this.OwnTeam],
        FavoriteFamiliars = [.. this.FavoriteFamiliars],
        AvoidedFamiliars = [.. this.AvoidedFamiliars],
        SparedFamiliars = [.. this.SparedFamiliars],
        FavoriteItems = [.. this.FavoriteItems],
        BlockedItems = [.. this.BlockedItems],
    };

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
