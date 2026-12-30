using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Crucible;

/// <summary>Answers the windows that come up on a board.</summary>
/// <param name="leaves">Whether to leave the board when it is over.</param>
/// <param name="finished">Called when the result is shown.</param>
internal sealed class CrucibleMenus(CrucibleSettings settings, bool leaves, Action finished)
{
    private const double WaitsForPlayer = 1800;
    private const string FightProblem = "The fight didn't start.";
    private const string CampProblem = "The camp's window didn't close.";
    private const string ShopProblem = "The shop didn't close.";
    private const string ChestProblem = "The chest's window didn't close.";
    private const string LootProblem = "The window with the loot didn't close.";

    private readonly CrucibleSales sales = new();
    private readonly CrucibleLineup lineup = new(settings.FavoriteFamiliars, settings.SparedFamiliars);
    private readonly CrucibleShopping shopping = new(CrucibleSheets.Item, settings.FavoriteItems, settings.BlockedItems, settings.RespectNeeds);

    public string Status { get; private set; } = "";

    /// <summary>What to do with the window that is open now, or null when there is none.</summary>
    public IEnumerable<Step>? Find() =>
        GameUi.IsOpen(CrucibleWindows.Result) ? this.Finish() :
        GameUi.IsOpen(CrucibleWindows.Shop) ? this.Visit() :
        GameUi.IsOpen(CrucibleWindows.Team) ? GameUi.IsOpen(CrucibleWindows.Board) ? this.StartFight() : this.Rest() :
        GameUi.IsOpen(CrucibleWindows.Treasure) ? this.OpenChest() :
        GameUi.IsOpen(CrucibleWindows.Loot) ? this.TakeLoot() : null;

    /// <summary>Questions that are open already belong to someone else.</summary>
    private static Step Quiet() => Step.Until(() => !GameUi.IsOpen(GameUi.YesNo), 60, "There is a question that Tireless Duty doesn't know. Answer it yourself.");

    /// <summary>Says yes to what comes up after a click. Not every click is asked about.</summary>
    private static IEnumerable<Step> Confirm(Func<bool> isDone)
    {
        const int most = 3;
        for (var i = 0; i < most; i++)
        {
            yield return Step.Until(() => GameUi.IsOpen(GameUi.YesNo) || isDone(), 3);
            if (!GameUi.Answer(true))
                yield break;
            yield return Step.Until(() => !GameUi.IsOpen(GameUi.YesNo), 2);
        }

        GameUi.Answer(false);
    }

    private static Step Closed(string window, string problem) => Step.Until(() => !GameUi.IsOpen(window), 10, problem);

    private static string NameOf(CrucibleOffer offer) => CrucibleSheets.Item(offer.Item)?.Name ?? "something";

    private IEnumerable<Step> LeaveToPlayer(string status, string window)
    {
        this.Status = status;
        yield return Step.Until(() => !GameUi.IsOpen(window), WaitsForPlayer, "Nobody picked anything.");
    }

    private IEnumerable<Step> StartFight()
    {
        if (!settings.PickFighters)
        {
            yield return Step.Do(this.LeaveToPlayer("Pick your familiars for the fight", CrucibleWindows.Board));
            yield break;
        }

        this.Status = "Picking familiars for the fight";
        yield return Quiet();
        yield return Step.Until(() => CrucibleWindows.ReadTeam().Count > 0, 5, "The team is empty.");
        for (var clicks = 0; ; clicks++)
        {
            var team = CrucibleWindows.ReadTeam();
            var wanted = this.lineup.Fighters(team);
            if (wanted.Count == 0)
                throw new RoutineException("All familiars are defeated.");
            if (CrucibleLineup.NextClick(team, wanted) is not { } row)
                break;
            if (clicks == 12)
                throw new RoutineException("The game doesn't take the familiars for the fight.");

            GameUi.Send(CrucibleWindows.Team, 1, row);
            var before = Picked(team);
            yield return Step.Until(() => Picked(CrucibleWindows.ReadTeam()) != before, 2);
            yield return Step.Wait(0.2);
        }

        this.Status = "Starting the fight";
        GameUi.Send(CrucibleWindows.Board, 8);
        yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Board)));
        yield return Step.Until(() => !GameUi.IsOpen(CrucibleWindows.Board), 20, FightProblem);

        static string Picked(IEnumerable<TeamMember> team) => string.Join(",", team.Select(x => x.Slot));
    }

    private IEnumerable<Step> Rest()
    {
        // The windows of a fight and of a shop open one after the other.
        yield return Step.Wait(1);
        if (!GameUi.IsOpen(CrucibleWindows.Team) || GameUi.IsOpen(CrucibleWindows.Board) || GameUi.IsOpen(CrucibleWindows.Shop))
            yield break;

        yield return Quiet();
        if (!settings.Rest)
        {
            this.Status = "Leaving the camp";
            GameUi.Send(CrucibleWindows.Team, 4);
        }
        else
        {
            this.Status = "Resting at the camp";
            foreach (var member in CrucibleLineup.Sleepers(CrucibleWindows.ReadTeam(), settings.RestBelow))
            {
                GameUi.Send(CrucibleWindows.Team, 1, member.Row);
                yield return Step.Wait(0.5);
            }

            yield return Step.Until(CrucibleWindows.PressTeamButton, 5, "The camp doesn't let you rest.");
        }

        yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Team)));
        yield return Closed(CrucibleWindows.Team, CampProblem);
    }

    private IEnumerable<Step> Visit()
    {
        yield return Step.Wait(0.5);
        yield return Quiet();
        if (settings.Shop)
        {
            // Left over from before.
            if (GameUi.IsOpen(CrucibleWindows.Team))
                yield return Step.Do(CloseTeam());
            yield return Step.Do(this.Sell(false));
            yield return Step.Do(this.Sell(true));
            yield return Step.Do(this.Buy());
        }

        this.Status = "Leaving the shop";
        yield return Step.Until(CrucibleWindows.PressShopClose, 5, ShopProblem);
        yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Shop)));
        yield return Closed(CrucibleWindows.Shop, ShopProblem);
    }

    private IEnumerable<Step> Sell(bool gear)
    {
        const int most = 10;
        for (var i = 0; i < most; i++)
        {
            var slots = CrucibleWindows.ReadShopSlots(gear);
            if (this.shopping.Sell(slots) is not { } unwanted || !this.sales.Sell(unwanted.Index, gear))
                yield break;
            this.Status = $"Selling {NameOf(unwanted)}";
            yield return Step.Until(() => CrucibleWindows.ReadShopSlots(gear).Count < slots.Count, 3);
            if (CrucibleWindows.ReadShopSlots(gear).Count >= slots.Count)
                yield break;
            yield return Step.Wait(0.5);
        }
    }

    private IEnumerable<Step> Buy()
    {
        const int most = 40;
        var tried = new HashSet<uint>();
        var isHungry = true;
        for (var i = 0; i < most; i++)
        {
            if (this.shopping.Buy(CrucibleWindows.ReadStock(), CrucibleWindows.ShopCoins, CrucibleWindows.ReadShopBag(), tried, isHungry) is not { } offer)
                yield break;

            this.Status = $"Buying {NameOf(offer)}";
            tried.Add(offer.Item);
            GameUi.Send(CrucibleWindows.Shop, 2, offer.Index);
            yield return Step.Do(Confirm(() => GameUi.IsOpen(CrucibleWindows.Team) || IsBought(offer)));
            // Feed asks who gets it.
            if (CrucibleSheets.Item(offer.Item)?.Kind == CrucibleKind.Feed)
            {
                isHungry = false;
                yield return Step.Until(() => GameUi.IsOpen(CrucibleWindows.Team), 3);
                if (GameUi.IsOpen(CrucibleWindows.Team))
                    yield return Step.Do(this.Feed());
            }

            yield return Step.Wait(0.5);
        }

        static bool IsBought(CrucibleOffer offer) => CrucibleWindows.ReadStock().Any(x => x.Index == offer.Index && (x.IsGone || x.Item != offer.Item));
    }

    private IEnumerable<Step> Feed()
    {
        yield return Step.Until(() => CrucibleWindows.ReadTeam().Count > 0, 5);
        this.Status = "Feeding a familiar";
        foreach (var member in this.lineup.Eaters(CrucibleWindows.ReadTeam(), CrucibleWindows.FeedItem))
        {
            GameUi.Send(CrucibleWindows.Team, 1, member.Row);
            yield return Step.Until(() => GameUi.IsOpen(GameUi.YesNo) || !GameUi.IsOpen(CrucibleWindows.Team), 1.5);
            if (GameUi.Answer(true))
                yield return Step.Until(() => !GameUi.IsOpen(CrucibleWindows.Team), 5);
            if (!GameUi.IsOpen(CrucibleWindows.Team))
                yield break;
        }

        yield return Step.Do(CloseTeam());
    }

    private static IEnumerable<Step> CloseTeam()
    {
        CrucibleWindows.PressTeamButton();
        yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Team)));
        yield return Closed(CrucibleWindows.Team, ShopProblem);
    }

    private IEnumerable<Step> OpenChest()
    {
        yield return Quiet();
        yield return Step.Until(() => CrucibleWindows.ReadTreasure().Any(x => x.Item > 0), 3);
        // Usually it closes with the first one.
        for (var i = 0; i < 4 && settings.TakeTreasure && GameUi.IsOpen(CrucibleWindows.Treasure); i++)
        {
            if (this.shopping.Take(CrucibleWindows.ReadTreasure(), CrucibleWindows.ReadTreasureBag()) is not { } offer)
                break;
            this.Status = $"Taking {NameOf(offer)}";
            GameUi.Send(CrucibleWindows.Treasure, 2, (uint)offer.Index);
            yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Treasure) || CrucibleWindows.ReadTreasure()[offer.Index].IsGone));
            yield return Step.Wait(0.5);
        }

        yield return Step.Do(Close(CrucibleWindows.Treasure, ChestProblem));
    }

    private IEnumerable<Step> TakeLoot()
    {
        yield return Quiet();
        yield return Step.Wait(0.5);
        if (settings.TakeLoot && GameUi.IsOpen(CrucibleWindows.Loot) && CrucibleWindows.HasLootCoins)
        {
            this.Status = "Taking the coins";
            GameUi.Send(CrucibleWindows.Loot, 3);
            yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Loot) || !CrucibleWindows.HasLootCoins));
        }

        var tried = new HashSet<int>();
        while (settings.TakeLoot && GameUi.IsOpen(CrucibleWindows.Loot))
        {
            if (this.shopping.Take(CrucibleWindows.ReadLoot().Where(x => !tried.Contains(x.Index)), CrucibleWindows.ReadLootBag()) is not { } offer)
                break;
            tried.Add(offer.Index);
            this.Status = $"Taking {NameOf(offer)}";
            GameUi.Send(CrucibleWindows.Loot, 4, offer.Index);
            yield return Step.Do(Confirm(() => !GameUi.IsOpen(CrucibleWindows.Loot) || CrucibleWindows.ReadLoot()[offer.Index].IsGone));
            yield return Step.Wait(0.3);
        }

        yield return Step.Do(Close(CrucibleWindows.Loot, LootProblem));
    }

    private static IEnumerable<Step> Close(string window, string problem)
    {
        if (!GameUi.Send(window, 0))
            yield break;
        yield return Step.Do(Confirm(() => !GameUi.IsOpen(window)));
        yield return Closed(window, problem);
    }

    private IEnumerable<Step> Finish()
    {
        this.Status = "The board is over";
        yield return Step.Wait(2);
        if (leaves)
            CrucibleWindows.PressResult();
        finished();
        yield return Step.Until(() => !GameUi.IsOpen(CrucibleWindows.Result), WaitsForPlayer);
    }
}
