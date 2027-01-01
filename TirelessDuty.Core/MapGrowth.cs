namespace TirelessDuty.Core;

/// <summary>Knows how long it is worth waiting for a map that can be walked on already, but still learns its jumps.</summary>
public sealed class MapGrowth
{
    /// <summary>How long it may stand still.</summary>
    public static readonly TimeSpan Stall = TimeSpan.FromMinutes(3);

    /// <summary>How long it may take at all.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    private DateTime? since;
    private DateTime changed;
    private float done;

    public bool IsWorthIt { get; private set; }

    /// <summary>To be told all the time.</summary>
    /// <param name="progress">From 0 to 1.</param>
    public void Observe(DateTime now, bool isGrowing, float progress)
    {
        if (!isGrowing)
        {
            this.since = null;
            this.IsWorthIt = false;
            return;
        }

        if (this.since is null || progress != this.done)
            (this.changed, this.done) = (now, progress);
        this.since ??= now;
        this.IsWorthIt = now - this.changed < Stall && now - this.since < Limit;
    }
}
