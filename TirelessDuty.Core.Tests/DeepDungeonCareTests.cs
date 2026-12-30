using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class DeepDungeonCareTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DeepDungeon Palace = DeepDungeonFloors.All[0];
    private static readonly DeepDungeon Heaven = DeepDungeonFloors.All[1];

    [Fact]
    public void KnowsWhereMimicsHide()
    {
        var careful = new DeepDungeonChests(true, true, true, true);
        Assert.False(careful.Wants(DeepDungeonChestKind.Bronze, 1, 5, 0, 100));
        Assert.True(careful.Wants(DeepDungeonChestKind.Gold, 1, 5, 0, 100));
        Assert.False(careful.Wants(DeepDungeonChestKind.Silver, 1, 35, 0, 100));
        Assert.False(careful.Wants(DeepDungeonChestKind.Gold, 1, 41, 0, 100));
        Assert.True(careful.Wants(DeepDungeonChestKind.Gold, 2, 41, 0, 100));
        Assert.True(new DeepDungeonChests(true, true, true, false).Wants(DeepDungeonChestKind.Gold, 1, 41, 0, 100));
        Assert.False(new DeepDungeonChests(false, true, true, false).Wants(DeepDungeonChestKind.Gold, 1, 41, 0, 100));
    }

    [Fact]
    public void SilverHasToBeWorthTheExplosion()
    {
        var chests = new DeepDungeonChests(true, true, true, false);
        Assert.True(chests.Wants(DeepDungeonChestKind.Silver, 1, 5, 50, 100));
        Assert.False(chests.Wants(DeepDungeonChestKind.Silver, 1, 5, 50, 84));
        Assert.False(chests.Wants(DeepDungeonChestKind.Silver, 1, 60, 198, 100));
        Assert.False(chests.Wants(DeepDungeonChestKind.Silver, 2, 6, 198, 100));
        Assert.True(chests.Wants(DeepDungeonChestKind.Silver, 2, 7, 198, 100));
        Assert.True(chests.Wants(DeepDungeonChestKind.Silver, 4, 1, 198, 100));
    }

    [Fact]
    public void RestsUntilTheHealthIsBack()
    {
        var rest = new DeepDungeonRest(70);
        Assert.False(rest.Update(Start, 75, false, true));
        Assert.True(rest.Update(Start, 65, false, true));
        Assert.True(rest.Update(Start.AddSeconds(10), 85, false, true));
        Assert.False(rest.Update(Start.AddSeconds(20), 96, false, true));
        Assert.False(rest.Update(Start.AddSeconds(30), 90, false, true));
    }

    [Fact]
    public void DoesNotRestInVain()
    {
        var rest = new DeepDungeonRest(70);
        Assert.False(rest.Update(Start, 20, true, true));
        Assert.False(rest.Update(Start, 20, false, false));
        Assert.True(rest.Update(Start, 20, false, true));
        Assert.True(rest.Update(Start.AddSeconds(29), 20, false, true));
        Assert.False(rest.Update(Start.AddSeconds(31), 20, false, true));
        Assert.False(rest.Update(Start.AddSeconds(32), 20, false, true));
        // The next fight made it worse.
        Assert.False(rest.Update(Start.AddSeconds(40), 15, true, true));
        Assert.True(rest.Update(Start.AddSeconds(50), 15, false, true));
        Assert.False(new DeepDungeonRest(0).Update(Start, 1, false, true));
    }

    [Fact]
    public void GoesAroundTrapsButNotInCircles()
    {
        DeepDungeonTrap[] known = [Trap(1), Trap(10), Trap(20, true), Trap(30), Trap(200)];
        Assert.Equal([20, 10, 30], DeepDungeonTraps.ToAvoid(known, Vector3.Zero, null, false).Select(x => x.At.X));
        // The one at the goal would leave no way.
        Assert.Equal([20, 30], DeepDungeonTraps.ToAvoid(known, Vector3.Zero, new Vector3(9, 0, 1), false).Select(x => x.At.X));
        Assert.Empty(DeepDungeonTraps.ToAvoid(known, Vector3.Zero, null, true));
    }

    [Fact]
    public void ReadsTheRowsOfAllDungeons()
    {
        Assert.Equal(Pomander.Safety, PomanderRules.FromRow(1));
        Assert.Equal(Pomander.Safety, PomanderRules.FromRow(23));
        Assert.Equal(Pomander.Serenity, PomanderRules.FromRow(33));
        Assert.Equal(Pomander.Intuition, PomanderRules.FromRow(34));
        Assert.Equal(Pomander.Raising, PomanderRules.FromRow(35));
        Assert.Equal(Pomander.Dread, PomanderRules.FromRow(22));
        Assert.Equal(Pomander.Devotion, PomanderRules.FromRow(38));
        Assert.Equal(Pomander.None, PomanderRules.FromRow(99));
    }

    [Fact]
    public void KeepsStrengthForBossesUnlessThereAreTooMany()
    {
        Assert.Null(Use(On(5), (Pomander.Strength, 2)));
        Assert.Equal(Pomander.Strength, Use(On(5), (Pomander.Strength, 3)));
        Assert.Equal(Pomander.Strength, Use(On(10), (Pomander.Strength, 1)));
        Assert.Equal(Pomander.Steel, Use(On(10), (Pomander.Steel, 1), (Pomander.Safety, 3)));
        Assert.Null(Use(On(10) with { InCombat = true }, (Pomander.Strength, 3)));
        Assert.Null(Use(On(10), (Pomander.Safety, 3)));
    }

    [Fact]
    public void UsesSafetyDeepDownOrWhenFull()
    {
        Assert.Null(Use(On(50), (Pomander.Safety, 2)));
        Assert.Equal(Pomander.Safety, Use(On(51), (Pomander.Safety, 3)));
        Assert.Equal(Pomander.Safety, Use(On(101), (Pomander.Safety, 1)));
        Assert.Equal(Pomander.Safety, Use(new PomanderMoment(Heaven, 51), (Pomander.Safety, 1)));
        Assert.Null(Use(On(101) with { IsPassageOpen = true }, (Pomander.Safety, 3)));
        Assert.Equal(Pomander.Safety, Use(new PomanderMoment(Heaven, 12) { IsPassageOpen = true, SeesFalsePassage = true }, (Pomander.Safety, 1)));
    }

    [Fact]
    public void DoesNotWasteWhatWorksOnTheNextFloor()
    {
        Assert.Equal(Pomander.Affluence, Use(On(5), (Pomander.Affluence, 1)));
        Assert.Equal(Pomander.Affluence, Use(On(5) with { IsPassageOpen = true }, (Pomander.Affluence, 1)));
        Assert.Null(Use(On(9), (Pomander.Affluence, 3)));
        Assert.Null(Use(On(199), (Pomander.Flight, 3)));
        Assert.Null(Use(On(5), (Pomander.Flight, 2)));
        Assert.Equal(Pomander.Flight, Use(On(5), (Pomander.Flight, 3)));
        Assert.Null(new PomanderRules(false).Choose([Slot(Pomander.Affluence, 1)], On(5)));
    }

    [Fact]
    public void CuresAndRaises()
    {
        Assert.Equal(Pomander.Purity, Use(On(5) with { HasPox = true }, (Pomander.Purity, 1)));
        Assert.Equal(Pomander.Serenity, Use(On(5) with { CantRecover = true }, (Pomander.Serenity, 1)));
        var dead = On(5) with { SomebodyIsDead = true, InCombat = true };
        Assert.Equal(Pomander.Raising, Use(dead, (Pomander.Raising, 1)));
        Assert.Null(Use(dead with { IsReturnOpen = true }, (Pomander.Raising, 1)));
    }

    [Fact]
    public void WitchingIsForEmergencies()
    {
        var crowd = On(5) with { InCombat = true, Attackers = 3, Health = 40 };
        Assert.Equal(Pomander.Witching, Use(crowd, (Pomander.Witching, 1)));
        Assert.Null(Use(crowd with { Health = 60 }, (Pomander.Witching, 1)));
        Assert.Null(Use(crowd with { Attackers = 2 }, (Pomander.Witching, 1)));
        Assert.Null(Use(crowd with { Floor = 10 }, (Pomander.Witching, 1)));
    }

    [Fact]
    public void NeverUsesWhatHurts()
    {
        Assert.Null(Use(On(5), (Pomander.Alteration, 3), (Pomander.Rage, 3), (Pomander.Lust, 3), (Pomander.Resolution, 3), (Pomander.Dread, 3)));
        Assert.Null(new PomanderRules(true).Choose([Slot(Pomander.Safety, 3) with { IsActive = true }], On(5)));
        Assert.Null(new PomanderRules(true).Choose([Slot(Pomander.Safety, 3) with { IsUsable = false }], On(5)));
    }

    private static PomanderMoment On(int floor) => new(Palace, floor);

    private static PomanderSlot Slot(Pomander item, int count) => new((int)item, item, count, true, false);

    private static Pomander? Use(PomanderMoment moment, params (Pomander Item, int Count)[] bag) =>
        new PomanderRules(true).Choose([.. bag.Select(x => Slot(x.Item, x.Count))], moment)?.Item;

    private static DeepDungeonTrap Trap(float x, bool isCertain = false) => new(new Vector3(x, 0, 0), isCertain);
}
