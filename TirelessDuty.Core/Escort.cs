using System.Numerics;

namespace TirelessDuty.Core;

public enum EscortAct
{
    GoOn,

    /// <summary>Stands still until the others are here, or done.</summary>
    Wait,

    /// <summary>Goes back to the one who fights.</summary>
    Return,

    /// <summary>Joins a fight that the others are in.</summary>
    Help,
}

public readonly record struct EscortOrder(EscortAct Act, Vector3 At = default);

/// <param name="IgnoresFights">The path doesn't stop for fights here.</param>
/// <param name="Health">The own one, from 0 to 1.</param>
public sealed record EscortFacts(Vector3 Position, bool InCombat, bool InBossFight, bool IgnoresFights, float Health);

/// <summary>Keeps the character with the game's NPCs. They fight every enemy they meet, and only one of them can heal.</summary>
public sealed class Escort
{
    /// <summary>A fight this close still has the healer in reach.</summary>
    private const float Together = 15;

    private const float Apart = 25;
    private const float EnoughHealth = 0.6f;

    /// <summary>Something out of reach must not hold the character forever.</summary>
    public static readonly TimeSpan FightLimit = TimeSpan.FromSeconds(60);

    private readonly PartyPacer pacer = new(20, 12);
    private DateTime? heldSince;
    private bool returns;

    public EscortOrder Decide(DateTime now, EscortFacts facts, IReadOnlyList<Companion> party)
    {
        var fighter = party.Where(x => x is { IsAlive: true, IsFighting: true })
            .OrderBy(x => x.Role == JobRole.Tank ? 0 : 1).ThenBy(x => Vector3.Distance(x.Position, facts.Position)).FirstOrDefault();
        // Where to stand in the fight with a boss is up to others.
        if (fighter is null || facts.InBossFight)
        {
            this.heldSince = null;
            this.returns = false;
            return new EscortOrder(this.pacer.MayWalk(now, facts.Position, party) ? EscortAct.GoOn : EscortAct.Wait);
        }

        var distance = Vector3.Distance(fighter.Position, facts.Position);
        if (facts.IgnoresFights && facts.InCombat && !this.returns && distance <= Together && facts.Health >= EnoughHealth)
        {
            this.heldSince = null;
            return new EscortOrder(EscortAct.GoOn);
        }

        this.heldSince ??= now;
        if (now - this.heldSince > FightLimit)
            return new EscortOrder(EscortAct.GoOn);

        this.returns = distance > (this.returns ? Together : Apart);
        return this.returns ? new EscortOrder(EscortAct.Return, fighter.Position) :
            new EscortOrder(facts.InCombat ? EscortAct.Wait : EscortAct.Help, fighter.Position);
    }
}
