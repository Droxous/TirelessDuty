namespace TirelessDuty.Core.Tests;

public class CrucibleShoppingTests
{
    private const uint Potion = 76;
    private const uint BestPotion = 79;
    private const uint Reraiser = 99;
    private const uint Fang = 128;
    private const uint CheapGear = 1;
    private const uint DearGear = 2;
    private const uint Food = 144;

    private static readonly CrucibleBag Empty = new([], []);

    [Theory]
    [InlineData("1,234", 1234)]
    [InlineData("1.234.567", 1234567)]
    [InlineData("12 345 Münzen", 12345)]
    [InlineData("Rank 12", 12)]
    [InlineData("300/400", 300)]
    [InlineData("5, 100", 5)]
    [InlineData("7.", 7)]
    [InlineData("", 0)]
    [InlineData("none", 0)]
    [InlineData("99999999999999", 0)]
    public void NumbersAreReadInEveryLanguage(string text, int number) => Assert.Equal(number, CrucibleGoods.Number(text));

    [Fact]
    public void HealingComesFirstAndTheRestByItsWorth()
    {
        var ranked = Shop().Rank(Offers(Food, CheapGear, Fang, Potion, DearGear, BestPotion, Reraiser));
        Assert.Equal([BestPotion, Potion, Reraiser, DearGear, CheapGear, Fang, Food], ranked.Select(x => x.Item));
    }

    [Fact]
    public void FavoritesComeBeforeEverything() =>
        Assert.Equal(Food, Shop(favorites: [Food]).Take(Offers(BestPotion, Food), Empty)!.Item);

    [Fact]
    public void BlockedAndUnknownThingsStay()
    {
        Assert.Null(Shop(blocked: [Potion]).Take(Offers(Potion, 999, 0), Empty));
        Assert.Null(Shop().Take([new CrucibleOffer(0, Potion, IsGone: true)], Empty));
    }

    [Fact]
    public void FullBagsTakeNothingMore()
    {
        uint[] full = [.. Enumerable.Range(200, 10).Select(x => (uint)x)];
        Assert.Equal(CheapGear, Shop().Take(Offers(Potion, CheapGear), new CrucibleBag(full, []))!.Item);
        Assert.Equal(Potion, Shop().Take(Offers(Potion, CheapGear), new CrucibleBag([], full))!.Item);
        Assert.Null(Shop().Take(Offers(Potion, CheapGear), new CrucibleBag(full, full)));
        // Feed never gets into the bag.
        Assert.Equal(Food, Shop().Buy(Offers(Food), 100, new CrucibleBag(full, full), [], true)!.Item);
    }

    [Fact]
    public void GearThatWouldDoNothingStays()
    {
        const uint axe = 38, otherAxe = 39, helm = 71, armor = 29;
        Assert.Null(Shop().Take(Offers(CheapGear), new CrucibleBag([], [CheapGear])));
        Assert.Null(Shop().Take(Offers(otherAxe), new CrucibleBag([], [axe])));
        Assert.Null(Shop().Take(Offers(helm), Empty));
        Assert.NotNull(Shop().Take(Offers(helm), new CrucibleBag([], [armor])));
        Assert.NotNull(Shop(needs: false).Take(Offers(helm), Empty));
    }

    [Fact]
    public void ShoppingKeepsToTheMoney()
    {
        CrucibleOffer[] stock = [new(0, BestPotion, 500), new(1, Potion, 100), new(2, Food, 50)];
        Assert.Equal(BestPotion, Shop().Buy(stock, 500, Empty, [], true)!.Item);
        Assert.Equal(Potion, Shop().Buy(stock, 499, Empty, [], true)!.Item);
        Assert.Equal(Food, Shop().Buy(stock, 499, Empty, [Potion], true)!.Item);
        Assert.Null(Shop().Buy(stock, 499, Empty, [Potion], false));
        Assert.Null(Shop().Buy(stock, 49, Empty, [], true));
    }

    [Fact]
    public void ASecondOneOfTheSameIsntBoughtButTaken()
    {
        var bag = new CrucibleBag([Potion], []);
        Assert.Null(Shop().Buy(Offers(Potion), 100, bag, [], true));
        Assert.NotNull(Shop().Take(Offers(Potion), bag));
    }

    [Fact]
    public void OnlyBlockedThingsAreSold()
    {
        Assert.Equal(1, Shop(blocked: [Fang]).Sell(Offers(Potion, Fang))!.Index);
        Assert.Null(Shop().Sell(Offers(Potion, Fang)));
    }

    private static CrucibleOffer[] Offers(params uint[] items) => [.. items.Select((x, i) => new CrucibleOffer(i, x))];

    private static CrucibleShopping Shop(uint[]? favorites = null, uint[]? blocked = null, bool needs = true) =>
        new(Look, favorites ?? [], blocked ?? [], needs);

    private static CrucibleItem? Look(uint id) => id is 0 or 999 ? null : new CrucibleItem(id, $"{id}", CrucibleGoods.KindOf(id, id switch
    {
        <= 75 => 1,
        < 144 => 2,
        _ => 3,
    }), (int)id * 10);
}
