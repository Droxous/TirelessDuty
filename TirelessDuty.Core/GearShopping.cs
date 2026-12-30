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
        var state = worn.ToDictionary();
        var trips = new List<GearTrip>();
        while (trips.Count < MostTrips && Average(state, hasShield) < target)
        {
            var best = offers.GroupBy(x => x.Vendor).Select(x => Visit(x.Key, [.. x], state, hasShield, target, budget)).Where(x => x.Trip.Buys.Count > 0)
                .OrderByDescending(x => Math.Min(Average(x.After, hasShield), target)).ThenBy(x => x.Trip.Cost).ThenBy(x => x.Trip.Vendor).FirstOrDefault();
            if (best.Trip is null)
                return [];
            trips.Add(best.Trip);
            state = best.After;
            // Of a unique piece the game allows only one.
            offers = [.. offers.Where(x => !x.IsUnique || !best.Trip.Buys.Contains(x))];
            budget -= best.Trip.Cost;
        }

        return Average(state, hasShield) >= target ? trips : [];
    }

    private static (GearTrip Trip, Dictionary<GearPlace, int> After) Visit(uint vendor, List<GearOffer> offers, Dictionary<GearPlace, int> worn, bool hasShield, int target, int budget)
    {
        var state = worn.ToDictionary();
        var buys = new List<GearOffer>();
        while (Average(state, hasShield) < target)
        {
            var best = offers.Where(x => x.Price <= budget && !(x.IsUnique && buys.Contains(x)))
                .SelectMany(x => PlacesFor(x.Place, hasShield).Select(y => (Offer: x, Place: y, Gain: (x.ItemLevel - state.GetValueOrDefault(y)) * WeightOf(y, hasShield))))
                .Where(x => x.Gain > 0).OrderByDescending(x => (double)x.Gain / Math.Max(x.Offer.Price, 1)).ThenByDescending(x => x.Gain).FirstOrDefault();
            if (best.Offer is null)
                break;
            // Something bought before for the same place was a waste, so it isn't bought.
            if (buys.FindIndex(x => x.Place == best.Offer.Place && best.Place is not (GearPlace.Ring or GearPlace.OtherRing)) is >= 0 and var old)
            {
                budget += buys[old].Price;
                buys.RemoveAt(old);
            }

            buys.Add(best.Offer);
            budget -= best.Offer.Price;
            state[best.Place] = best.Offer.ItemLevel;
        }

        return (new GearTrip(vendor, buys), state);
    }

    private static IEnumerable<GearPlace> PlacesFor(GearPlace place, bool hasShield) => place switch
    {
        GearPlace.Ring or GearPlace.OtherRing => [GearPlace.Ring, GearPlace.OtherRing],
        GearPlace.OffHand when !hasShield => [],
        _ => [place],
    };

    private static int WeightOf(GearPlace place, bool hasShield) => place == GearPlace.MainHand && !hasShield ? 2 : 1;
}
