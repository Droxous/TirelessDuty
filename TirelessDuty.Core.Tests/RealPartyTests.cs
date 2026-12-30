using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class RealPartyTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly PlanFacts Facts = new(Now, 100, 100, _ => true);

    private static PlanEntry Matched(uint id, int runs = 1) => PlanEntry.Duty(id, EntryMode.Matched, runs);

    [Fact]
    public void AsksForSeveralAndGivesTheCreditToTheOneThatCameUp()
    {
        PlanEntry[] list = [Matched(1), PlanEntry.Duty(2, EntryMode.Support), PlanEntry.Roulette(3), Matched(4), Matched(5) with { Gearset = 2 }, Matched(6), Matched(4)];
        var plan = new RunPlan(list, new StopRules(), Now);
        plan.Next(Facts);
        Assert.Equal([0, 3, 5], plan.Together(Facts, _ => true));
        Assert.Equal([0, 5], plan.Together(Facts, x => x.Id is 1 or 6));
        Assert.Equal([0], plan.Together(Facts, x => x.Id == 6));
        plan.Play(3);
        Assert.Same(list[3], plan.Current);
        plan.Finish(true);
        Assert.Same(list[0], plan.Next(Facts).Entry);
        // The other one with the same duty is still to do.
        Assert.Equal([0, 5, 6], plan.Together(Facts, _ => true));
        plan.Finish(true);
        Assert.Same(list[1], plan.Next(Facts).Entry);
        Assert.Equal([1], plan.Together(Facts, _ => true));
    }

    [Fact]
    public void LeavesOutEverythingThatNobodyWasFoundFor()
    {
        PlanEntry[] list = [Matched(1), Matched(2), Matched(3)];
        var plan = new RunPlan(list, new StopRules(), Now);
        plan.Next(Facts);
        plan.Skip([0, 1]);
        Assert.Same(list[2], plan.Next(Facts).Entry);
    }

    [Fact]
    public void AFailedRunOfAnotherOneIsTriedAgain()
    {
        PlanEntry[] list = [Matched(1), Matched(2)];
        var plan = new RunPlan(list, new StopRules { Failures = 5 }, Now);
        plan.Next(Facts);
        plan.Play(1);
        plan.Finish(false);
        Assert.Equal(1, plan.RunsLeft(1));
        Assert.Same(list[0], plan.Next(Facts).Entry);
    }

    [Fact]
    public void FinishesACraftBeforeItAccepts()
    {
        var machine = new QueueMachine(new QueueOptions { AcceptDelay = TimeSpan.Zero });
        machine.Update(new QueueSnapshot { Now = Now });
        var ready = new QueueSnapshot { Now = Now.AddSeconds(1), Queue = ClientQueue.Ready, CanAccept = false };
        Assert.Equal(QueueCommand.None, machine.Update(ready));
        Assert.Equal(QueueCommand.None, machine.Update(ready with { Now = Now.AddSeconds(20) }));
        Assert.Equal(QueueCommand.Accept, machine.Update(ready with { Now = Now.AddSeconds(21), CanAccept = true }));

        // Rather with an open craft than not at all.
        machine = new QueueMachine(new QueueOptions { AcceptDelay = TimeSpan.Zero });
        machine.Update(new QueueSnapshot { Now = Now });
        machine.Update(ready);
        Assert.Equal(QueueCommand.Accept, machine.Update(ready with { Now = Now.AddSeconds(32) }));
    }

    [Fact]
    public void KnowsTheBestTimeToQueue()
    {
        static RunRecord Run(uint job, int hour, int waited) =>
            new() { At = Now.Date.AddHours(hour).AddSeconds(waited + 600), Seconds = 600, Waited = waited, Roulette = 5, Duty = 9, Job = job, Mode = EntryMode.Matched };
        // 19 is a paladin, 24 a white mage, 25 a black mage and 22 a dragoon.
        RunRecord[] history = [Run(19, 10, 60), Run(19, 10, 120), Run(19, 11, 180), Run(25, 13, 600), Run(22, 13, 900), Run(25, 14, 900), Run(24, 13, 30)];
        var times = WaitTimes.Of(history, true, 5, TimeZoneInfo.Utc);
        Assert.Equal(2, times.Count);
        Assert.Equal((JobRole.Tank, 9, 12, 120.0), (times[0].Role, times[0].From, times[0].To, times[0].Average.TotalSeconds));
        Assert.Equal(800, WaitTimes.Now(times, JobRole.Ranged, Now.Date.AddHours(12))!.Average.TotalSeconds);
        Assert.Null(WaitTimes.Now(times, JobRole.Healer, Now));
        Assert.Empty(WaitTimes.Of(history, false, 9, TimeZoneInfo.Utc));
    }

    private static Companion Healer(float mana = 1, bool isAlive = true) => new(1, JobRole.Healer, Vector3.Zero, isAlive) { Mana = mana };

    [Fact]
    public void ATankWaitsForTheHealerButNotForever()
    {
        var rest = new PartyRest();
        Assert.Null(rest.FindReason(Now, false, 1, [Healer()]));
        Assert.Null(rest.FindReason(Now, true, 0.1f, [Healer(0.1f)]));
        Assert.NotNull(rest.FindReason(Now, false, 1, [Healer(0.1f)]));
        Assert.Null(rest.FindReason(Now.AddSeconds(21), false, 1, [Healer(0.1f)]));
        Assert.Null(rest.FindReason(Now.AddSeconds(22), false, 1, [Healer()]));
        Assert.NotNull(rest.FindReason(Now.AddSeconds(23), false, 0.5f, [Healer()]));
        // Without a healer nobody would come and heal.
        Assert.Null(new PartyRest().FindReason(Now, false, 0.5f, []));
        rest = new PartyRest();
        rest.FindReason(Now, false, 1, [Healer(1, false)]);
        Assert.NotNull(rest.FindReason(Now.AddSeconds(30), false, 1, [Healer(1, false)]));
    }

    [Fact]
    public void PullsMoreWhileItGoesWell()
    {
        var pull = new PullSize();
        void Fight(float health, Companion healer, bool isBoss = false)
        {
            pull.Observe(true, isBoss, 1, [Healer()]);
            pull.Observe(true, isBoss, health, [healer]);
            pull.Observe(false, false, 1, [Healer()]);
        }

        Assert.Equal(0, pull.MostEnemies);
        Fight(0.8f, Healer(0.8f));
        Assert.Equal(4, pull.MostEnemies);
        Fight(0.8f, Healer(0.3f));
        Assert.Equal(4, pull.MostEnemies);
        Fight(0.8f, Healer(0.8f), true);
        Assert.Equal(4, pull.MostEnemies);
        // The boss is dead, but the fight isn't over for a moment.
        pull.Observe(true, true, 1, [Healer()]);
        pull.Observe(true, false, 1, [Healer()]);
        pull.Observe(false, false, 1, [Healer()]);
        Assert.Equal(4, pull.MostEnemies);
        Fight(0.8f, Healer(0.8f));
        Assert.Equal(8, pull.MostEnemies);
        Fight(0.2f, Healer(0.8f));
        Assert.Equal(4, pull.MostEnemies);
        Fight(0.8f, Healer(0.8f, false));
        Assert.Equal(0, pull.MostEnemies);
    }

    [Fact]
    public void GoesOnInAFightOnlyWithFewEnemiesAndFarFromABoss()
    {
        var world = new FakeWorld { InCombat = true, Attackers = 4 };
        static PathStep Move(float x) => new(StepKind.Move) { At = new Vector3(x, 0, 0) };
        PathStep[] steps = [Move(1), Move(2), Move(3), Move(4), new PathStep(StepKind.Boss) { At = new Vector3(5, 0, 0) }];
        PathRunner Run(int until) => new(new PathCursor(new DutyPath(1, "Test", steps), new RunStyle(false, false, false))) { PullsUntil = until };
        var runner = Run(0);
        world.Play(runner, 3);
        Assert.Equal(0, runner.Index);
        runner = Run(4);
        world.Play(runner, 3);
        Assert.Equal(2, runner.Index);
        world.Attackers = 5;
        runner = Run(4);
        world.Play(runner, 3);
        Assert.Equal(0, runner.Index);
    }
}
