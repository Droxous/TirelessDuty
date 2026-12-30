namespace TirelessDuty.Core;

/// <summary>Where gear is worn. The numbers are those of the game.</summary>
public enum GearPlace
{
    MainHand = 0,
    OffHand = 1,
    Head = 2,
    Body = 3,
    Hands = 4,
    Legs = 6,
    Feet = 7,
    Ears = 8,
    Neck = 9,
    Wrists = 10,
    Ring = 11,
    OtherRing = 12,
}

/// <summary>A piece of gear that an NPC sells for gil.</summary>
/// <param name="Vendor">The NPC.</param>
public sealed record GearOffer(uint Vendor, uint Shop, uint Item, GearPlace Place, int ItemLevel, int Price)
{
    public bool IsUnique { get; init; }
}

/// <summary>What to buy from one NPC.</summary>
public sealed record GearTrip(uint Vendor, IReadOnlyList<GearOffer> Buys)
{
    public int Cost => this.Buys.Sum(x => x.Price);
}

/// <summary>Finds the cheapest gear that is good enough for the next duty.</summary>
public static class GearShopping
{
    private const int MostTrips = 3;
    private const int Pieces = 12;

    private static readonly GearPlace[] Places = [.. Enum.GetValues<GearPlace>().Where(x => x != GearPlace.OffHand)];

    /// <summary>As the game counts it: a weapon without a shield is worth two pieces.</summary>
    public static int Average(IReadOnlyDictionary<GearPlace, int> worn, bool hasShield) =>
        (Places.Sum(worn.GetValueOrDefault) + worn.GetValueOrDefault(hasShield ? GearPlace.OffHand : GearPlace.MainHand)) / Pieces;

    /// <summary>Empty when what is for sale isn't enough, since the gil would be gone for nothing.</summary>
    public static List<GearTrip> Plan(IReadOnlyCollection<GearOffer> offers, IReadOnlyDictionary<GearPlace, int> worn, bool hasShield, int target, int budget)
    {
        var bought = new Dictionary<GearPlace, GearOffer>();
        var visited = new List<uint>();
        int Reached(Dictionary<GearPlace, GearOffer> with) => Average(Worn(worn, with), hasShield);
        while (visited.Count < MostTrips && Reached(bought) < target)
        {
            var best = offers.GroupBy(x => x.Vendor).Where(x => !visited.Contains(x.Key))
                .Select(x => (Vendor: x.Key, After: Visit([.. x], worn, bought, hasShield, target, budget))).Where(x => Cost(x.After) != Cost(bought) || Reached(x.After) > Reached(bought))
                .OrderByDescending(x => Math.Min(Reached(x.After), target)).ThenBy(x => Cost(x.After)).ThenBy(x => x.Vendor).FirstOrDefault();
            if (best.After is null)
                return [];
            visited.Add(best.Vendor);
            bought = best.After;
        }

        return Reached(bought) < target ? [] :
            [.. visited.Select(x => new GearTrip(x, [.. bought.OrderBy(y => y.Key).Select(y => y.Value).Where(y => y.Vendor == x)])).Where(x => x.Buys.Count > 0)];
    }

    /// <summary>What would be bought in the end, by the place where it is worn.</summary>
    private static Dictionary<GearPlace, GearOffer> Visit(List<GearOffer> offers, IReadOnlyDictionary<GearPlace, int> worn, Dictionary<GearPlace, GearOffer> before, bool hasShield, int target, int budget)
    {
        var bought = before.ToDictionary();
        while (Worn(worn, bought) is var state && Average(state, hasShield) < target)
        {
            var left = budget - Cost(bought);
            // Something bought before for the same place was a waste, so it isn't bought.
            int Extra(GearOffer offer, GearPlace place) => offer.Price - (bought.GetValueOrDefault(place)?.Price ?? 0);
            // Of a unique piece the game allows only one.
            var best = offers.Where(x => !x.IsUnique || bought.Values.All(y => y.Item != x.Item))
                .SelectMany(x => PlacesFor(x.Place, hasShield).Select(y => (Offer: x, Place: y, Gain: (x.ItemLevel - state.GetValueOrDefault(y)) * WeightOf(y, hasShield))))
                .Where(x => x.Gain > 0 && Extra(x.Offer, x.Place) <= left)
                .OrderByDescending(x => (double)x.Gain / Math.Max(Extra(x.Offer, x.Place), 1)).ThenByDescending(x => x.Gain).FirstOrDefault();
            if (best.Offer is null)
                break;
            bought[best.Place] = best.Offer;
        }

        return bought;
    }

    private static int Cost(Dictionary<GearPlace, GearOffer> bought) => bought.Values.Sum(x => x.Price);

    private static Dictionary<GearPlace, int> Worn(IReadOnlyDictionary<GearPlace, int> worn, Dictionary<GearPlace, GearOffer> bought)
    {
        var state = worn.ToDictionary();
        foreach (var (place, offer) in bought)
            state[place] = offer.ItemLevel;
        return state;
    }

    private static IEnumerable<GearPlace> PlacesFor(GearPlace place, bool hasShield) => place switch
    {
        GearPlace.Ring or GearPlace.OtherRing => [GearPlace.Ring, GearPlace.OtherRing],
        GearPlace.OffHand when !hasShield => [],
        _ => [place],
    };

    private static int WeightOf(GearPlace place, bool hasShield) => place == GearPlace.MainHand && !hasShield ? 2 : 1;
}
