namespace TirelessDuty.Core.Tests;

public class CrucibleCareTests
{
    private const uint Potion = 76;
    private const uint BestPotion = 79;
    private const uint Reraiser = 99;
    private const uint Eye = 101;
    private const uint Fang = 130;
    private const uint Tannin = 102;

    private static readonly CrucibleMoment Fight = new() { IsInArena = true, InCombat = true };

    [Fact]
    public void HealsLaterInAFightThanOnTheBoard()
    {
        Assert.Null(Use(Fight with { Health = 41 }, Potion));
        Assert.Equal(Potion, Use(Fight with { Health = 40 }, Potion));
        Assert.Equal(Potion, Use(new CrucibleMoment { Health = 60 }, Potion));
        Assert.Null(Use(new CrucibleMoment { Health = 61 }, Potion));
    }

    [Fact]
    public void KeepsThePotionWhenACampIsAhead() => Assert.Null(Use(new CrucibleMoment { Health = 10, CampAhead = true }, Potion));

    [Fact]
    public void KeepsThePotionBeforeAndAfterTheFight() => Assert.Null(Use(Fight with { InCombat = false, Health = 10 }, Potion));

    [Fact]
    public void TheKitIsOnlyForFights()
    {
        Assert.Equal(CrucibleGoods.PotionKit, Use(Fight with { Health = 20 }, BestPotion, CrucibleGoods.PotionKit));
        Assert.Equal(BestPotion, Use(new CrucibleMoment { Health = 20 }, CrucibleGoods.PotionKit, Potion, BestPotion));
        Assert.Null(Use(new CrucibleMoment { Health = 20 }, CrucibleGoods.PotionKit));
    }

    [Fact]
    public void LastResortsComeAfterEverythingThatHeals()
    {
        Assert.Equal(Potion, Use(Fight with { Health = 20 }, Tannin, Potion));
        Assert.Equal(Tannin, Use(Fight with { Health = 20 }, Tannin));
    }

    [Fact]
    public void BoostsAreUsedOnce()
    {
        Assert.Equal(Reraiser, Use(new CrucibleMoment(), Reraiser));
        Assert.Null(Use(new CrucibleMoment { Statuses = [4846] }, Reraiser));
        Assert.Null(Use(new CrucibleMoment(), Eye));
        Assert.Equal(Eye, Use(Fight, Eye));
    }

    [Fact]
    public void FangsNeedACrowd()
    {
        Assert.Null(Use(Fight, Fang));
        Assert.Equal(Fang, Use(Fight with { SeesCrowd = true }, Fang));
    }

    [Fact]
    public void BlockedAndUselessItemsStayInTheBag()
    {
        Assert.Null(new CrucibleCare(40, 60, [Potion]).Choose([new CrucibleSlot(0, Potion, true)], Fight with { Health = 1 }));
        Assert.Null(new CrucibleCare(40, 60, []).Choose([new CrucibleSlot(0, Potion, false)], Fight with { Health = 1 }));
        Assert.Equal(1, new CrucibleCare(40, 60, []).Choose([new CrucibleSlot(0, Potion, false), new CrucibleSlot(1, Potion, true)], Fight with { Health = 1 })!.Index);
    }

    private static uint? Use(CrucibleMoment moment, params uint[] bag) =>
        new CrucibleCare(40, 60, []).Choose([.. bag.Select((x, i) => new CrucibleSlot(i, x, true))], moment)?.Item;
}
