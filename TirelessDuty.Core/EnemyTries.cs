namespace TirelessDuty.Core;

/// <summary>Remembers which enemies can't be walked up to, so that the character takes the next one.</summary>
public sealed class EnemyTries
{
    public const int MostTries = 5;

    /// <summary>After this long the gate in front of it may be open.</summary>
    public static readonly TimeSpan Forgotten = TimeSpan.FromMinutes(1);

    private readonly Dictionary<ulong, (int Tries, DateTime Last)> enemies = [];

    /// <param name="forGood">Whether it stays given up until everything is cleared.</param>
    public bool GaveUp(ulong id, DateTime now, bool forGood = false) =>
        this.enemies.TryGetValue(id, out var known) && known.Tries >= MostTries && (forGood || now - known.Last < Forgotten);

    /// <summary>Returns true when that was the last try for now.</summary>
    public bool Failed(ulong id, DateTime now, bool forGood = false)
    {
        var known = this.enemies.GetValueOrDefault(id);
        var tries = known.Tries >= MostTries || !forGood && now - known.Last >= Forgotten ? 1 : known.Tries + 1;
        this.enemies[id] = (tries, now);
        return tries == MostTries;
    }

    /// <summary>The next duty has other enemies, and some of them get the same ids. The next place may have another way to them.</summary>
    public void Clear() => this.enemies.Clear();
}
