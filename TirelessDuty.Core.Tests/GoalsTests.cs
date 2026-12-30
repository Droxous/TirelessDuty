namespace TirelessDuty.Core.Tests;

public class GoalsTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static DutyInfo Dungeon(uint id, int level, int itemLevel = 0) => new(id, id, $"D{id}", DutyKind.Dungeon) { RequiredLevel = level, RequiredItemLevel = itemLevel, HasSupport = true, Order = (int)id };

    private static RunRecord Run(uint duty, int level, int minutes, long experience = 0, int? tomestones = null, bool success = true) =>
        new() { At = Now, Duty = duty, Level = level, Seconds = minutes * 60, Experience = experience, Tomestones = tomestones, Success = success };

    [Theory]
    [InlineData("2026-01-06T07:59:00Z", "2026-01-06T08:00:00Z")] // a Tuesday
    [InlineData("2026-01-06T08:00:00Z", "2026-01-13T08:00:00Z")]
    [InlineData("2026-01-07T00:00:00Z", "2026-01-13T08:00:00Z")]
    [InlineData("2026-01-05T23:00:00Z", "2026-01-06T08:00:00Z")]
    public void TheWeekEndsOnTuesday(string now, string reset) =>
        Assert.Equal(DateTime.Parse(reset).ToUniversalTime(), Resets.NextWeekly(DateTime.Parse(now).ToUniversalTime()));

    [Fact]
    public void TheDayEndsAtThree()
    {
        Assert.Equal(Now.AddHours(15), Resets.NextDaily(Now));
        Assert.Equal(Now.AddHours(39), Resets.NextDaily(Now.AddHours(15)));
    }

    [Fact]
    public void KnowsHowLongALevelTakes()
    {
        Assert.Null(new LevelRates([]).TimeFor(50, 0, 52, _ => 1000));
        // 1000 per hour, and half of the first level is there already.
        Assert.Equal(1.5, new LevelRates([Run(1, 50, 30, 500)]).TimeFor(50, 500, 52, _ => 1000)!.Value.TotalHours, 3);
        // Runs far below say nothing once there are closer ones.
        Assert.Equal(1, new LevelRates([Run(1, 50, 60, 1000), Run(1, 20, 60, 10)]).TimeFor(50, 0, 51, _ => 1000)!.Value.TotalHours, 3);
    }

    [Fact]
    public void KnowsHowLongTheTomestonesTake()
    {
        RunRecord[] history = [Run(1, 100, 20, tomestones: 40), Run(2, 100, 20, tomestones: 10)];
        Assert.Equal(60, GoalForecast.Tomestones(100, Now, history)!.Value.TotalMinutes, 3);
        Assert.Null(GoalForecast.Tomestones(100, Now, [Run(3, 100, 20)]));
        Assert.Equal(TimeSpan.Zero, GoalForecast.Tomestones(0, Now, []));
    }

    [Fact]
    public void FindsOutWhichDutyGivesTomestones()
    {
        DutyInfo[] duties = [Dungeon(1, 100, 700), Dungeon(2, 100, 720), Dungeon(3, 100, 740), Dungeon(4, 90)];
        DutyInfo? Choose(params RunRecord[] history) => TomestoneSource.Choose(duties, 100, 730, _ => true, Now, history);
        Assert.Equal(2u, Choose()!.Id);
        // Once the week's were earned already nothing can be learned from a run.
        Assert.Equal(2u, Choose(Run(2, 100, 20))!.Id);
        Assert.Equal(1u, Choose(Run(2, 100, 20, tomestones: 0))!.Id);
        Assert.Null(Choose(Run(2, 100, 20, tomestones: 0), Run(1, 100, 20, tomestones: 0)));
        Assert.Equal(1u, Choose(Run(2, 100, 40, tomestones: 20), Run(1, 100, 20, tomestones: 20))!.Id);
        // It gave some once, but the last time it didn't.
        Assert.Equal(1u, Choose(Run(2, 100, 20, tomestones: 50) with { At = Now.AddDays(-9) }, Run(2, 100, 20, tomestones: 0))!.Id);
        // Long ago says nothing.
        Assert.Equal(2u, Choose(Run(2, 100, 20, tomestones: 0) with { At = Now.AddDays(-60) })!.Id);
    }

    [Fact]
    public void LevelsWithWhatWasTheFastest()
    {
        DutyInfo[] duties = [Dungeon(1, 81), Dungeon(2, 83), Dungeon(3, 85)];
        DutyInfo? Choose(params RunRecord[] history) => Leveling.ChooseFastest(duties, EntryMode.Support, 84, 999, _ => true, history);
        Assert.Equal(2u, Choose()!.Id);
        // The one for the level is given a chance first.
        Assert.Equal(2u, Choose(Run(1, 82, 10, 900), Run(1, 82, 10, 900))!.Id);
        Assert.Equal(1u, Choose(Run(1, 82, 10, 900), Run(1, 82, 10, 900), Run(2, 83, 20, 1000), Run(2, 83, 20, 1000))!.Id);
        // Runs that failed took their time as well.
        Assert.Equal(1u, Choose(Run(1, 82, 10, 400), Run(1, 82, 10, 400), Run(2, 83, 10, 500), Run(2, 83, 30, 0, success: false))!.Id);
        // What happened at another level doesn't count.
        Assert.Equal(2u, Choose(Run(1, 70, 10, 9000), Run(1, 70, 10, 9000), Run(2, 83, 20, 1000), Run(2, 83, 20, 1000))!.Id);
    }

    [Fact]
    public void AnEntryCanEndWithAGoal()
    {
        PlanEntry[] list =
        [
            PlanEntry.Duty(1, EntryMode.Support) with { UntilItem = 7, UntilCount = 2 }, PlanEntry.Weekly(),
            PlanEntry.Duty(2, EntryMode.Unrestricted) with { UntilCollected = true }, PlanEntry.Duty(3, EntryMode.Support),
        ];
        var plan = new RunPlan(list, new StopRules { Failures = 0 }, Now);
        var facts = new PlanFacts(Now, 100, 100, _ => true);
        Assert.Same(list[0], plan.Next(facts).Entry);
        plan.Finish(true);
        Assert.Same(list[0], plan.Next(facts with { CountItem = _ => 1 }).Entry);
        Assert.Same(list[1], plan.Next(facts with { HasLearned = x => x == 7 }).Entry);
        plan.Finish(true);
        Assert.Same(list[1], plan.Next(facts).Entry);
        Assert.Same(list[2], plan.Next(facts with { HasWeeklyTomestones = true }).Entry);
        plan.Finish(true);
        Assert.Same(list[3], plan.Next(facts with { HasWeeklyTomestones = true, IsCollected = x => x == 2 }).Entry);
        Assert.True(Forecast.Of([(list[0], 1)], []).IsOpen);
    }

    private static readonly Dictionary<GearPlace, int> Worn = Enum.GetValues<GearPlace>().Where(x => x != GearPlace.OffHand).ToDictionary(x => x, _ => 100);

    private static GearOffer Offer(uint vendor, GearPlace place, int itemLevel, int price) => new(vendor, vendor, (uint)((vendor * 1000) + ((int)place * 10) + (itemLevel % 10)), place, itemLevel, price);

    [Fact]
    public void AWeaponCountsTwiceWithoutAShield()
    {
        Assert.Equal(100, GearShopping.Average(Worn, false));
        var better = new Dictionary<GearPlace, int>(Worn) { [GearPlace.MainHand] = 160 };
        Assert.Equal(110, GearShopping.Average(better, false));
        Assert.Equal(96, GearShopping.Average(better, true));
    }

    [Fact]
    public void BuysOnlyWhatIsNeeded()
    {
        GearOffer[] offers = [Offer(1, GearPlace.MainHand, 160, 500), Offer(1, GearPlace.Head, 160, 400), Offer(1, GearPlace.Body, 160, 9000)];
        var trip = Assert.Single(GearShopping.Plan(offers, Worn, false, 110, 10000));
        Assert.Equal(GearPlace.MainHand, Assert.Single(trip.Buys).Place);
        Assert.Empty(GearShopping.Plan(offers, Worn, false, 100, 10000));
        // Gil that wouldn't be enough isn't spent at all.
        Assert.Empty(GearShopping.Plan(offers, Worn, false, 110, 450));
        Assert.Empty(GearShopping.Plan(offers, Worn, false, 150, 100000));
    }

    [Fact]
    public void BuysTwoRingsAndVisitsAnotherVendorOnlyWhenItHasTo()
    {
        var both = GearShopping.Plan([Offer(1, GearPlace.Ring, 160, 100)], Worn, false, 110, 1000);
        Assert.Equal(2, Assert.Single(both).Buys.Count);
        Assert.Empty(GearShopping.Plan([Offer(1, GearPlace.Ring, 160, 100) with { IsUnique = true }], Worn, false, 110, 1000));

        GearOffer[] split = [Offer(1, GearPlace.Head, 160, 100), Offer(2, GearPlace.Body, 160, 100)];
        Assert.Equal([1u, 2u], GearShopping.Plan(split, Worn, false, 110, 1000).Select(x => x.Vendor));
        GearOffer[] all = [.. split, Offer(3, GearPlace.Head, 160, 150), Offer(3, GearPlace.Body, 160, 150)];
        Assert.Equal(3u, Assert.Single(GearShopping.Plan(all, Worn, false, 110, 1000)).Vendor);
    }

    [Fact]
    public void DoesNotBuyTwoForOnePlace()
    {
        GearOffer[] offers = [Offer(1, GearPlace.Head, 130, 1), Offer(1, GearPlace.Head, 221, 5000)];
        var trip = Assert.Single(GearShopping.Plan(offers, Worn, false, 110, 6000));
        Assert.Equal(221, Assert.Single(trip.Buys).ItemLevel);
    }

    [Fact]
    public void ALaterVendorReplacesWhatAnEarlierOneSold()
    {
        // The first gets the furthest, but only the better helmet of the second is enough.
        GearOffer[] offers = [Offer(1, GearPlace.Head, 150, 100), Offer(1, GearPlace.Body, 160, 100), Offer(2, GearPlace.Head, 182, 300)];
        var trips = GearShopping.Plan(offers, Worn, false, 111, 10000);
        Assert.Equal([(1u, GearPlace.Body, 160), (2u, GearPlace.Head, 182)], trips.SelectMany(x => x.Buys).Select(x => (x.Vendor, x.Place, x.ItemLevel)));
        Assert.Equal(400, trips.Sum(x => x.Cost));
    }

    [Fact]
    public void ThreeRingsAreNeverBought()
    {
        GearOffer[] offers = [Offer(1, GearPlace.Ring, 110, 1), Offer(1, GearPlace.Ring, 131, 500), Offer(1, GearPlace.Ring, 162, 9000)];
        var trip = Assert.Single(GearShopping.Plan(offers, Worn, false, 107, 20000));
        Assert.True(trip.Buys.Count <= 2);
    }

    [Fact]
    public void AUniquePieceIsBoughtOnceAcrossVendors()
    {
        var ring = Offer(1, GearPlace.Ring, 160, 100) with { IsUnique = true };
        Assert.Empty(GearShopping.Plan([ring, ring with { Vendor = 2, Shop = 2 }], Worn, false, 110, 1000));
    }
}
