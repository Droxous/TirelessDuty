namespace TirelessDuty.Core;

/// <summary>Notices a fight in which nothing happens, because the enemies stand where the character can't hit them.</summary>
public sealed class FightWatch
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(25);

    /// <summary>Some bosses can't be hurt for a while.</summary>
    public static readonly TimeSpan BossPatience = TimeSpan.FromSeconds(90);

    /// <summary>It goes after them for this long, and then leaves everything as it was for as long.</summary>
    public static readonly TimeSpan Turn = TimeSpan.FromSeconds(20);

    private long health = -1;
    private DateTime since;

    /// <param name="health">What all enemies in the fight have left together.</param>
    /// <returns>Whether to walk up to one of them now.</returns>
    public bool Observe(DateTime now, bool inFight, bool isBoss, long health)
    {
        if (!inFight || health != this.health)
        {
            (this.health, this.since) = (inFight ? health : -1, now);
            return false;
        }

        var waited = now - this.since - (isBoss ? BossPatience : Patience);
        return waited >= TimeSpan.Zero && (int)(waited / Turn) % 2 == 0;
    }
}
