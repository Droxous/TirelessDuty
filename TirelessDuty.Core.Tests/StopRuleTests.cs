namespace TirelessDuty.Core.Tests;

public class StopRuleTests
{
    private static readonly PlanFacts Facts = new(DateTime.UnixEpoch, 90, 100, _ => true)
    {
        ItemLevel = 650,
        CountItem = x => x == 1 ? 20 : 0,
        KnowsSpell = x => x == 7,
        IsCollected = x => x == 4,
    };

    [Fact]
    public void NothingStopsWithoutRules() => Assert.NotNull(Next(new StopRules()).Entry);

    [Fact]
    public void EveryRuleStopsForItself()
    {
        Assert.Contains("650", Next(new StopRules { ItemLevel = 650 }).Reason);
        Assert.NotNull(Next(new StopRules { ItemLevel = 651 }).Entry);
        Assert.NotNull(Next(new StopRules { OnlyRested = true }).Entry);
        Assert.Contains("rested", Next(new StopRules { OnlyRested = true }, Facts with { IsRested = false }).Reason);
    }

    [Fact]
    public void StopsWithTheWeeklyTomestones()
    {
        Assert.NotNull(Next(new StopRules { WeeklyTomestones = true }).Entry);
        Assert.NotNull(Next(new StopRules(), Facts with { HasWeeklyTomestones = true }).Entry);
        Assert.Contains("tomestones", Next(new StopRules { WeeklyTomestones = true }, Facts with { HasWeeklyTomestones = true }).Reason);
    }

    [Fact]
    public void ItemsAndSpellsStopForAnyOrForAll()
    {
        List<ItemGoal> items = [new(1, 20), new(2, 1)];
        Assert.Contains("items", Next(new StopRules { Items = items }).Reason);
        Assert.NotNull(Next(new StopRules { Items = items, AllItems = true }).Entry);
        Assert.NotNull(Next(new StopRules { Items = [new(1, 21)] }).Entry);
        Assert.Contains("spells", Next(new StopRules { Spells = [7, 8], AllSpells = false }).Reason);
        Assert.NotNull(Next(new StopRules { Spells = [7, 8] }).Entry);
    }

    [Fact]
    public void CollectedDutiesAreLeftOut()
    {
        Assert.Equal(5u, Next(new StopRules { OnlyMissing = true }).Entry?.Id);
        Assert.Equal(4u, Next(new StopRules()).Entry?.Id);
        // One that starts over ends as well once everything is collected.
        Assert.Null(Next(new StopRules { OnlyMissing = true, Repeat = true }, Facts with { IsCollected = _ => true }).Entry);
    }

    private static PlanChoice Next(StopRules rules, PlanFacts? facts = null) =>
        new RunPlan([PlanEntry.Duty(4, EntryMode.Support), PlanEntry.Duty(5, EntryMode.Support)], rules, DateTime.UnixEpoch).Next(facts ?? Facts);
}
