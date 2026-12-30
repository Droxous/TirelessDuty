using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Goes to the nearest vendor and lets JunkAway sell there, by the rules the player has set in it.</summary>
internal sealed class SellJunkChore(Errands errands, JunkAway junkAway) : Chore
{
    private const string Shop = "Shop";
    private const double SellLimit = 300;
    private const double ReadyLimit = 60;

    private uint[]? vendors;

    public override string Title => "Sell with JunkAway";

    public override string Description => "At the nearest vendor, by the rules you have set in JunkAway. Nothing else is sold.";

    public override string? FindProblem() =>
        !Ipc.IsLoaded(JunkAway.Name) ? "JunkAway isn't installed." : !junkAway.CanSell ? "This needs a newer version of JunkAway." : null;

    public override bool IsNeeded() => junkAway.Preview().Answer is JunkAnswer.Started or JunkAnswer.Busy or JunkAnswer.NotReady;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Going to a vendor";
        var known = this.vendors ??= FindVendors();
        yield return errands.TravelToNearest(known);
        try
        {
            yield return errands.Use(known, () => GameUi.IsOpen(Shop), "The vendor didn't open the shop.");
            this.Status = "Selling with JunkAway";
            var answer = JunkAnswer.NotReady;
            var message = "";
            // It may still be loading prices, or have begun by itself.
            for (var i = 0; i < ReadyLimit && answer is JunkAnswer.NotReady or JunkAnswer.Busy; i++)
            {
                yield return Step.Wait(1);
                (answer, message) = junkAway.Sell();
            }

            if (answer is not (JunkAnswer.Started or JunkAnswer.NothingToSell or JunkAnswer.Busy))
                throw new RoutineException(message.Length > 0 ? message : "JunkAway isn't ready.");
            yield return Step.Wait(0.5);
            yield return Step.Until(() => !junkAway.IsSelling || !GameUi.IsOpen(Shop), SellLimit);
        }
        finally
        {
            if (junkAway.IsSelling)
                junkAway.Stop();
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    /// <summary>Only those that open their shop right away, for everybody.</summary>
    private static uint[] FindVendors()
    {
        HashSet<uint> stocked = [.. Svc.Data.GetSubrowExcelSheet<GilShopItem>().SelectMany(x => x).Where(x => x.Item.RowId != 0).Select(x => x.RowId)];
        HashSet<uint> shops = [.. Svc.Data.GetExcelSheet<GilShop>().Where(x => x.Quest.RowId == 0 && stocked.Contains(x.RowId)).Select(x => x.RowId)];
        return [.. Svc.Data.GetExcelSheet<ENpcBase>().Where(x => x.ENpcData.Select(y => y.RowId).Where(y => y != 0).ToList() is [var only] && shops.Contains(only)).Select(x => x.RowId)];
    }
}
