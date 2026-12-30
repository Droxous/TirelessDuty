using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class EscortTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly Escort escort = new();

    private static Companion Npc(float x, bool fights = false, JobRole role = JobRole.Tank) => new(1, role, new Vector3(x, 0, 0), true) { IsFighting = fights };

    private EscortAct Act(double seconds, IReadOnlyList<Companion> party, bool inCombat = false, bool ignores = false, float health = 1, bool boss = false) =>
        this.escort.Decide(Now.AddSeconds(seconds), new EscortFacts(default, inCombat, boss, ignores, health), party).Act;

    [Fact]
    public void HelpsInAFightThatTheNpcsBegan()
    {
        // The enemies went for the tank, so the character isn't in the fight.
        Assert.Equal(EscortAct.Help, this.Act(0, [Npc(10, true)]));
        Assert.Equal(EscortAct.Wait, this.Act(1, [Npc(10, true)], inCombat: true));
        Assert.Equal(EscortAct.GoOn, this.Act(2, [Npc(10)]));
    }

    [Fact]
    public void GoesBackToTheTankWhoFights()
    {
        var order = this.escort.Decide(Now, new EscortFacts(default, false, false, false, 1), [Npc(5, true, JobRole.Healer), Npc(40, true)]);
        Assert.Equal(new EscortOrder(EscortAct.Return, new Vector3(40, 0, 0)), order);
        // It goes all the way, and doesn't turn around as soon as it is a little closer.
        Assert.Equal(EscortAct.Return, this.Act(3, [Npc(20, true)]));
        Assert.Equal(EscortAct.Help, this.Act(4, [Npc(14, true)]));
        Assert.Equal(EscortAct.Help, this.Act(5, [Npc(20, true)]));
    }

    [Fact]
    public void APathThatIgnoresFightsStaysWithTheHealer()
    {
        // The first hall of Dzemael Darkhold.
        Assert.Equal(EscortAct.GoOn, this.Act(0, [Npc(10, true)], true, true));
        Assert.Equal(EscortAct.Wait, this.Act(1, [Npc(20, true)], true, true));
        Assert.Equal(EscortAct.Return, this.Act(2, [Npc(30, true)], true, true));
        Assert.Equal(EscortAct.Wait, this.Act(3, [Npc(10, true)], true, true, 0.4f));
        Assert.Equal(EscortAct.GoOn, this.Act(4, [Npc(10, true)], true, true));
    }

    [Fact]
    public void AFightOutOfReachDoesNotHoldItForever()
    {
        Assert.Equal(EscortAct.Return, this.Act(0, [Npc(40, true)]));
        Assert.Equal(EscortAct.Return, this.Act(59, [Npc(40, true)]));
        Assert.Equal(EscortAct.GoOn, this.Act(61, [Npc(40, true)]));
        Assert.Equal(EscortAct.GoOn, this.Act(90, [Npc(40, true)]));
    }

    [Fact]
    public void LeavesTheFightWithABossToOthers() => Assert.Equal(EscortAct.GoOn, this.Act(0, [Npc(18, true)], true, boss: true));

    [Fact]
    public void WaitsForThoseBehindAgainAndAgain()
    {
        Assert.Equal(EscortAct.GoOn, this.Act(0, [Npc(19)]));
        Assert.Equal(EscortAct.Wait, this.Act(1, [Npc(21)]));
        Assert.Equal(EscortAct.GoOn, this.Act(17, [Npc(21)]));
        Assert.Equal(EscortAct.GoOn, this.Act(20, [Npc(38)]));
        Assert.Equal(EscortAct.Wait, this.Act(22, [Npc(42)]));
        Assert.Equal(EscortAct.GoOn, this.Act(23, [Npc(11)]));
    }

    [Fact]
    public void GoesOnAlone() => Assert.Equal(EscortAct.GoOn, this.Act(0, []));
}
