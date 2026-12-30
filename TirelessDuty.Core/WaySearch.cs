using System.Numerics;

namespace TirelessDuty.Core;

public enum WayKind
{
    /// <summary>Only on foot. A jump that is missed in a duty costs more than the way around.</summary>
    Walk,

    /// <summary>With drops and jumps, if the player allows them.</summary>
    Jumps,

    /// <summary>As far as it goes. Many gates only open when someone comes close or the enemies before them are gone.</summary>
    AsFarAsPossible,
}

/// <summary>Remembers how a place was tried to be reached, and what to try next.</summary>
public sealed class WaySearch
{
    /// <summary>Less than this isn't worth calling it progress.</summary>
    private const float Closer = 3;

    /// <summary>Someone who walked no farther than this can still be reached on the same way.</summary>
    private const float SamePlace = 2;

    /// <summary>For someone who goes on walking. Anything farther off is another goal.</summary>
    private const float Follows = 10;
    private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(1);

    private Vector3? goal;
    private float best;
    private int failures;

    public static bool IsSamePlace(Vector3 goal, Vector3 now) => Vector3.Distance(goal, now) <= SamePlace;

    /// <summary>Whether to stay on the way to where someone was. Looking for a new one all the time would never let the character set out.</summary>
    /// <param name="age">How long ago this way was asked for.</param>
    public static bool KeepsWay(Vector3 goal, Vector3 now, TimeSpan age) =>
        IsSamePlace(goal, now) || age < LookAgain && Vector3.Distance(goal, now) <= Follows;

    public WayKind Next(Vector3 to, Vector3 here)
    {
        if (this.goal is not { } old || !IsSamePlace(old, to))
            (this.goal, this.best, this.failures) = (to, Vector3.Distance(here, to), 0);
        return (WayKind)(this.failures % 3);
    }

    /// <summary>To be told when a way ended before the goal. True when it got closer than ever before, so that it isn't a failure.</summary>
    public bool GotCloser(Vector3 here)
    {
        if (this.goal is { } to && Vector3.Distance(here, to) is var distance && distance <= this.best - Closer)
        {
            (this.best, this.failures) = (distance, 0);
            return true;
        }

        this.failures++;
        return false;
    }
}
