namespace TirelessDuty.Core;

/// <summary>Starts the list by itself at a time of the day. All times are those of the player's own clock.</summary>
public sealed class StartTimer
{
    /// <summary>When everything daily starts anew, by universal time.</summary>
    private const int ResetHour = 15;

    /// <summary>For how long it may still start, when something else was in the way.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(30);

    public bool On { get; set; }

    /// <summary>Counted from midnight.</summary>
    public int Minute { get; set; } = 19 * 60;

    /// <summary>Empty for every day.</summary>
    public HashSet<DayOfWeek> Days { get; set; } = [];

    /// <param name="last">When it started by itself the last time.</param>
    public bool IsDue(DateTime now, DateTime last)
    {
        if (!this.On)
            return false;
        // Shortly after midnight it may still be about the day before.
        return this.IsDueOn(now.Date, now, last) || this.IsDueOn(now.Date.AddDays(-1), now, last);
    }

    /// <summary>The minute of the day at which the daily bonuses come back.</summary>
    public static int DailyReset(TimeZoneInfo zone, DateTime today)
    {
        var reset = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(today.Year, today.Month, today.Day, ResetHour, 0, 0, DateTimeKind.Utc), zone);
        return (reset.Hour * 60) + reset.Minute;
    }

    private bool IsDueOn(DateTime day, DateTime now, DateTime last)
    {
        var start = day.AddMinutes(this.Minute);
        return (this.Days.Count == 0 || this.Days.Contains(day.DayOfWeek)) && now >= start && now < start + Late && last < start;
    }
}
