using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.Chores;

/// <summary>Gets the item level that the next duty asks for.</summary>
internal sealed class BuyGearRoutine(Configuration config, Errands errands, Chore wear)
{
    private const double BuyLimit = 5;

    /// <summary>What stays for teleports.</summary>
    private const int Reserve = 5000;

    /// <summary>First with what is there, and then with gear from NPCs when that is allowed.</summary>
    public IEnumerable<Step> Run(int target)
    {
        // Without it nothing that is bought would ever be worn.
        if (wear.FindProblem() is { } problem)
            throw new RoutineException(problem);
        yield return Step.Do(wear.Run());
        yield return Step.Wait(1);
        if (Player.ItemLevel >= target || !config.BuyGear)
            yield break;

        var trips = GearShopping.Plan(GearVendors.Offers(), GearVendors.Worn(), GearVendors.HasShield, target, Math.Min(config.MostGilForGear, GearVendors.Gil - Reserve));
        if (trips.Count == 0 || trips.Sum(x => x.Buys.Count) > Player.FreeSlots)
            yield break;
        string? failure = null;
        yield return Step.Try(this.Buy(trips), x => failure = x);
        yield return errands.CloseWindows();
        yield return Step.Do(wear.Run());
        if (failure is not null)
            throw new RoutineException(failure);
    }

    private IEnumerable<Step> Buy(List<GearTrip> trips)
    {
        try
        {
            foreach (var trip in trips)
            {
                yield return errands.TravelToNpc(trip.Vendor);
                foreach (var shop in trip.Buys.GroupBy(x => x.Shop))
                {
                    yield return errands.CloseWindows();
                    yield return errands.Use([trip.Vendor], () => GearVendors.IsOpen(shop.Key), "The shop didn't open.", () => GearVendors.PickShop(trip.Vendor, shop.Key));
                    yield return Step.Wait(0.5);
                    foreach (var offer in shop)
                    {
                        var before = Bags.Count(offer.Item);
                        if (!GearVendors.Buy(shop.Key, offer))
                            throw new RoutineException("The shop doesn't sell what it should.");
                        yield return Step.Until(() => Bags.Count(offer.Item) > before && !GearVendors.IsBusy(shop.Key), BuyLimit, "The gear couldn't be bought.");
                        yield return Step.Wait(0.5);
                    }

                    GameUi.Close(GearVendors.Window);
                }
            }
        }
        finally
        {
            GameUi.Close(GearVendors.Window);
            Errands.CloseNow();
        }
    }
}
