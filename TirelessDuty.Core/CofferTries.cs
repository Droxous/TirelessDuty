namespace TirelessDuty.Core;

/// <summary>Remembers in one duty which coffers can't be opened, so that they don't hold up everything.</summary>
public sealed class CofferTries
{
    public const int MostTries = 6;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(1);

    private readonly Dictionary<ulong, (int Tries, TimeSpan Sought, DateTime Last)> coffers = [];

    public bool GaveUp(ulong id) => this.coffers.TryGetValue(id, out var known) && (known.Tries >= MostTries || known.Sought >= Limit);

    /// <summary>To be told all the time on the way to it. Time spent on something else doesn't count.</summary>
    public void Seek(ulong id, DateTime now)
    {
        var known = this.coffers.GetValueOrDefault(id);
        var passed = known.Last == default || now < known.Last ? TimeSpan.Zero : now - known.Last;
        this.coffers[id] = known with { Sought = known.Sought + (passed > LongestGap ? TimeSpan.Zero : passed), Last = now };
    }

    public void Tried(ulong id)
    {
        var known = this.coffers.GetValueOrDefault(id);
        this.coffers[id] = known with { Tries = known.Tries + 1 };
    }

    public bool WasTried(ulong id) => this.coffers.GetValueOrDefault(id).Tries > 0;

    /// <summary>The next duty has other coffers, and some of them get the same ids.</summary>
    public void Clear() => this.coffers.Clear();
}
