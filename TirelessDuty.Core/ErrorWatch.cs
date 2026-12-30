namespace TirelessDuty.Core;

/// <summary>An error now and then is no reason to stop. Many of them are.</summary>
public sealed class ErrorWatch
{
    public const int Most = 5;
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(1);

    /// <summary>What went wrong may be over by then, like a window that was half open.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    private readonly Queue<DateTime> errors = [];
    private DateTime waitsUntil;

    public bool IsWaiting(DateTime now) => now < this.waitsUntil;

    /// <returns>Whether that was one too many.</returns>
    public bool Add(DateTime now)
    {
        this.waitsUntil = now + Pause;
        while (this.errors.TryPeek(out var first) && now - first > Within)
            this.errors.Dequeue();
        this.errors.Enqueue(now);
        if (this.errors.Count < Most)
            return false;
        this.errors.Clear();
        return true;
    }
}
