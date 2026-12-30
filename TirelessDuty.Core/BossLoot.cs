namespace TirelessDuty.Core;

/// <summary>Knows how long to stay after a boss, until all of its coffers have shown up and are open.</summary>
/// <param name="calm">How long to wait first, in case the fight goes on.</param>
/// <param name="patience">How long the first coffer may take to show up.</param>
public sealed class BossLoot(TimeSpan calm, TimeSpan patience)
{
    /// <summary>A second coffer shows up together with the first.</summary>
    private static readonly TimeSpan Another = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(1);

    private DateTime last;
    private TimeSpan total;
    private TimeSpan quiet;
    private bool any;

    /// <summary>Whether there was a fight whose coffers nobody has looked for yet.</summary>
    public bool IsDue { get; private set; }

    public void Observe(bool inBossFight)
    {
        if (!inBossFight)
            return;
        this.Forget();
        this.IsDue = true;
    }

    public void Forget()
    {
        this.IsDue = this.any = false;
        this.last = default;
        this.total = this.quiet = TimeSpan.Zero;
    }

    /// <summary>To be asked all the time while there is no fight. Returns true when nothing is left to open.</summary>
    /// <param name="open">Goes to a closed coffer and opens it. False when there is none.</param>
    public bool Update(DateTime now, bool isReady, Func<bool> open)
    {
        var passed = this.last == default || now < this.last ? TimeSpan.Zero : now - this.last;
        passed = passed > LongestGap ? LongestGap : passed;
        this.last = now;
        // Nothing can be opened in a cutscene, and that isn't the fault of the coffer.
        if (!isReady)
            return false;

        this.total += passed;
        if (this.total < calm)
            return false;
        if (this.total < calm + Limit)
        {
            if (open())
            {
                this.any = true;
                this.quiet = TimeSpan.Zero;
                return false;
            }

            this.quiet += passed;
            if (this.quiet < (this.any && Another < patience ? Another : patience))
                return false;
        }

        this.Forget();
        return true;
    }
}
