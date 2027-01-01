namespace TirelessDuty.Core;

public enum BusyAdvice
{
    Wait,

    /// <summary>A window was probably forgotten.</summary>
    CloseWindows,
    GiveUp,
}

/// <summary>Watches for how long the character has been busy with something while the next duty waits.</summary>
public sealed class BusyWatch
{
    public static readonly TimeSpan CloseAfter = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private DateTime? since;
    private DateTime closedAt;

    /// <param name="isBusy">Not for what ends by itself, like a loading screen or a fight.</param>
    /// <param name="mayClose">False when closing windows would be wrong, like for a defeated character who is offered to be raised.</param>
    public BusyAdvice Update(DateTime now, bool isBusy, bool mayClose = true)
    {
        if (!isBusy)
        {
            this.since = null;
            return BusyAdvice.Wait;
        }

        if (this.since is not { } start)
        {
            this.since = this.closedAt = now;
            return BusyAdvice.Wait;
        }

        if (now - start >= Limit)
        {
            this.since = null;
            return BusyAdvice.GiveUp;
        }

        if (!mayClose || now - this.closedAt < CloseAfter)
            return BusyAdvice.Wait;
        this.closedAt = now;
        return BusyAdvice.CloseWindows;
    }
}
