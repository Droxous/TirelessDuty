namespace TirelessDuty.Core;

/// <summary>Something that can be taken or bought.</summary>
/// <param name="Index">The place in the game's window.</param>
public sealed record CrucibleOffer(int Index, uint Item, int Price = 0, bool IsGone = false);

/// <summary>What the player carries on the board.</summary>
public sealed record CrucibleBag(IReadOnlyCollection<uint> Items, IReadOnlyCollection<uint> Gear)
{
    private const int Most = 10;

    public bool HasRoomFor(CrucibleKind kind) => kind switch
    {
        CrucibleKind.Gear => this.Gear.Count < Most,
        // Feed is eaten at once.
        CrucibleKind.Feed => true,
        _ => this.Items.Count < Most,
    };
}

/// <summary>Decides what is worth having.</summary>
/// <param name="look">Finds an item in the game's sheet.</param>
/// <param name="favorites">What the player wants first, in this order.</param>
/// <param name="blocked">What the player never wants.</param>
/// <param name="looksForNeeds">Leaves out gear that does nothing without another piece.</param>
public sealed class CrucibleShopping(Func<uint, CrucibleItem?> look, IReadOnlyList<uint> favorites, IReadOnlyCollection<uint> blocked, bool looksForNeeds)
{
    /// <summary>One thing out of a chest, or what a fight left behind. Null when nothing is wanted.</summary>
    public CrucibleOffer? Take(IEnumerable<CrucibleOffer> offers, CrucibleBag bag) =>
        this.Rank(offers.Where(x => !x.IsGone && this.IsWanted(x.Item, bag))).FirstOrDefault();

    /// <summary>What to buy next, or null when the shopping is done.</summary>
    /// <param name="tried">What didn't work before in this shop.</param>
    /// <param name="wantsFeed">False once a familiar was fed here.</param>
    public CrucibleOffer? Buy(IEnumerable<CrucibleOffer> stock, int coins, CrucibleBag bag, IReadOnlyCollection<uint> tried, bool wantsFeed) =>
        // A second one of the same can wait for the next shop.
        this.Rank(stock.Where(x => !x.IsGone && x.Price <= coins && !tried.Contains(x.Item) && !bag.Items.Contains(x.Item) &&
                                   (wantsFeed || this.Kind(x.Item) != CrucibleKind.Feed) && this.IsWanted(x.Item, bag))).FirstOrDefault();

    /// <summary>The first thing in a bag that the player doesn't want to have. Null when there is none.</summary>
    public CrucibleOffer? Sell(IEnumerable<CrucibleOffer> carried) => carried.FirstOrDefault(x => blocked.Contains(x.Item));

    /// <summary>All of them, the best first.</summary>
    public IEnumerable<CrucibleOffer> Rank(IEnumerable<CrucibleOffer> offers) => offers
        .OrderBy(x => PlaceIn(favorites, x.Item))
        .ThenBy(x => this.Kind(x.Item) is var kind && kind == CrucibleKind.Unknown ? int.MaxValue : (int)kind)
        .ThenBy(x => PlaceIn(CrucibleGoods.Healing, x.Item))
        .ThenByDescending(x => look(x.Item)?.Value ?? 0)
        .ThenBy(x => x.Index);

    private static int PlaceIn(IReadOnlyList<uint> list, uint item)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == item)
                return i;
        }

        return int.MaxValue;
    }

    private CrucibleKind Kind(uint item) => look(item)?.Kind ?? CrucibleKind.Unknown;

    private bool IsWanted(uint item, CrucibleBag bag)
    {
        if (item == 0 || blocked.Contains(item))
            return false;
        var kind = this.Kind(item);
        return kind != CrucibleKind.Unknown && bag.HasRoomFor(kind) &&
               (kind != CrucibleKind.Gear || !CrucibleGoods.IsWasted(item, bag.Gear, looksForNeeds));
    }
}
