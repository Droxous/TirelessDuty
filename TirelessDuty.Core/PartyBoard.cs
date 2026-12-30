namespace TirelessDuty.Core;

/// <summary>The parties that the game told about last. They come one by one, and nothing says which one is the last.</summary>
public sealed class PartyBoard
{
    /// <summary>After this long without another one, the list is complete.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1.5);

    /// <summary>After this long without any, there are none.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    private readonly Dictionary<ulong, PartyListing> incoming = [];
    private readonly HashSet<ulong> told = [];
    private DateTime lastAt;
    private DateTime? askedAt;

    public IReadOnlyList<PartyListing> Parties { get; private set; } = [];

    /// <summary>When the list became complete, or null when there was none yet.</summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>To be called when the game is asked for a new list.</summary>
    public void Ask(DateTime now)
    {
        this.incoming.Clear();
        this.askedAt = now;
    }

    public void Receive(PartyListing party, DateTime now)
    {
        this.incoming[party.Id] = party;
        this.lastAt = now;
    }

    /// <summary>Returns true in the moment in which a new list is complete.</summary>
    public bool Settle(DateTime now)
    {
        if (this.incoming.Count > 0 ? now - this.lastAt < Quiet : this.askedAt is not { } asked || now - asked < Longest)
            return false;
        this.Parties = [.. this.incoming.Values];
        this.UpdatedAt = now;
        this.incoming.Clear();
        this.askedAt = null;
        return true;
    }

    /// <summary>Those that fit and weren't told before. Whoever stops fitting for a while counts as new afterwards.</summary>
    public List<PartyListing> TakeNew(Func<PartyListing, bool> fits)
    {
        var fresh = new List<PartyListing>();
        foreach (var party in this.Parties)
        {
            if (!fits(party))
                this.told.Remove(party.Id);
            else if (this.told.Add(party.Id))
                fresh.Add(party);
        }

        return fresh;
    }

    public void Clear()
    {
        this.incoming.Clear();
        this.told.Clear();
        this.askedAt = null;
        this.Parties = [];
        this.UpdatedAt = null;
    }
}

/// <summary>Says when to look again, and when to stop looking.</summary>
public sealed class PartyPace
{
    /// <summary>In seconds. The game is never asked more often than this.</summary>
    public const int Shortest = 15;

    private DateTime? askedAt;
    private DateTime endsAt;

    public bool IsOn { get; private set; }

    public void Start(DateTime now, int minutes) => (this.IsOn, this.endsAt) = (true, now.AddMinutes(minutes));

    /// <summary>The last look still counts, so switching it off and on again doesn't make it faster.</summary>
    public void Stop() => this.IsOn = false;

    public bool IsOver(DateTime now) => this.IsOn && now >= this.endsAt;

    public TimeSpan Left(DateTime now) => this.IsOn && now < this.endsAt ? this.endsAt - now : TimeSpan.Zero;

    /// <summary>Whether the game may be asked now. If so, that counts as done.</summary>
    public bool Take(DateTime now, int seconds)
    {
        if (!this.IsOn || this.IsOver(now) || this.askedAt is { } last && now - last < TimeSpan.FromSeconds(Math.Max(seconds, Shortest)))
            return false;
        this.askedAt = now;
        return true;
    }
}
