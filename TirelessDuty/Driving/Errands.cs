using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Driving;

/// <summary>Where the character rests.</summary>
public enum Home
{
    None,
    Inn,
    Apartment,
    House,
    FreeCompany,
    Barracks,
}

/// <summary>What every chore needs: getting somewhere, talking to someone, closing windows.</summary>
internal sealed class Errands(Navigation navigation, Character character)
{
    private const double TalkPause = 0.3;

    private bool interrupted;

    private const double TripLimit = 900;
    private const double TalkLimit = 40;
    private const float Close = 4;

    /// <summary>Windows that keep the character busy when a chore ends in the middle.</summary>
    private static readonly string[] Windows =
    [
        GameUi.YesNo, "SelectString", "SelectIconString", "SalvageDialog", "SalvageResult", "SalvageAutoDialog", "SalvageItemSelector",
        "MaterializeDialog", "Materialize", "Repair", "GrandCompanySupplyReward", "GrandCompanySupplyList", "GcArmyMemberList", "GcArmyCapture",
        "GcArmyExpeditionResult", "TripleTriadCoinExchange", "ShopCardDialog", "Shop", "Dawn", "DawnStory", "VVDFinder",
        "RetainerList", "RetainerTaskAsk", "Cabinet", "CabinetWithdraw", "MiragePrismPrismBoxCrystallize", "MiragePrismMiragePlate", "MiragePrismPrismBox",
    ];

    public Step Travel(uint territory) => Step.Do(this.Go(() => navigation.TravelTo(territory)));

    /// <summary>Goes up to someone or something. Does nothing when the character is there already.</summary>
    public Step Travel(uint territory, (uint Id, Vector3 At) goal, float within = Close - 1) => Step.Do(this.GoTo(territory, goal, within));

    public Step TravelToNpc(uint baseId) => Step.Do(this.Go(() => navigation.TravelToNpc(baseId)));

    public Step TravelToNearest(uint[] baseIds) => Step.Do(this.Go(() => navigation.TravelToNearest(baseIds)));

    public Step TravelToMender() => Step.Do(this.Go(navigation.TravelToMender));

    /// <summary>
    /// Uses something and answers what comes up, until the condition holds.
    /// </summary>
    /// <param name="baseIds">What to use.</param>
    /// <param name="until">When it worked.</param>
    /// <param name="problem">What to tell the player when it didn't.</param>
    /// <param name="answer">What to do with a list. Without it the first entry is picked.</param>
    public Step Use(uint[] baseIds, Func<bool> until, string problem, Func<bool>? answer = null) => Step.Do(this.UseAnd(baseIds, until, problem, answer));

    /// <summary>Goes home. Does nothing when the character is there already.</summary>
    public Step GoHome(Home home) => Step.Do(this.Rest(home));

    /// <summary>Whether the character has such a home at all. Null when it does.</summary>
    public static string? FindProblem(Home home) => home switch
    {
        Home.Barracks when Places.OwnCompany is null => "You aren't in a Grand Company, so there are no barracks to go to.",
        Home.Apartment when Places.House(EstateType.ApartmentRoom) is null => "You have no apartment.",
        Home.House when Places.House(EstateType.PersonalEstate) is null => "You have no house of your own.",
        Home.FreeCompany when Places.House(EstateType.FreeCompanyEstate) is null => "Your Free Company has no house.",
        _ => null,
    };

    /// <summary>For everything that is done on the spot: off the mount, and free.</summary>
    public Step GetReady() => Step.Do(StandStill());

    public Step Wear(int gearset) => Step.Do(ChangeGearset(gearset));

    /// <summary>Leaves a room that has only one door. Everything else is up to the navigation.</summary>
    public Step LeaveRoom() => Step.Do(this.GoOut());

    public Step CloseWindows() => Step.Do(this.TidyScreen());

    /// <summary>Closes what is open right now. For a finally block, where nothing can be waited for.</summary>
    public static void CloseNow()
    {
        if (GameUi.IsOpen(GameUi.YesNo))
            GameUi.Answer(false);
        foreach (var name in Windows)
            GameUi.Close(name);
    }

    /// <summary>Goes up to someone close by and talks to them, without an answer to what comes up.</summary>
    public void Interact(uint baseId) => character.Interact([baseId]);

    public void Halt() => navigation.Stop();

    /// <summary>Stops on the way. It is taken again as soon as the routine goes on.</summary>
    public void Interrupt()
    {
        this.interrupted = navigation.IsWalking;
        navigation.Stop();
    }

    private static IEnumerable<Step> StandStill()
    {
        for (var i = 0; i < 10 && Player.IsMounted; i++)
        {
            Player.Dismount();
            yield return Step.Until(() => !Player.IsMounted, 1);
        }

        yield return Step.Until(() => Player.IsReady && !Player.IsLoading, 60, "You are busy with something else.");
    }

    private static IEnumerable<Step> ChangeGearset(int number)
    {
        for (var i = 0; i < 5 && !Gearsets.IsWorn(number); i++)
        {
            yield return Step.Until(() => Player.IsReady, 30, "You are busy with something else.");
            Gearsets.Wear(number);
            yield return Step.Until(() => Gearsets.IsWorn(number), 4);
        }

        if (!Gearsets.IsWorn(number))
            throw new RoutineException($"The game didn't let you change to gearset {number}.");
        yield return Step.Wait(1);
    }

    private IEnumerable<Step> Go(Action start)
    {
        yield return Step.Do(this.GoOut());
        yield return Step.Until(() => Player.IsReady && !Player.IsLoading, 60, "You are busy with something else.");
        try
        {
            do
            {
                this.interrupted = false;
                start();
                yield return Step.Until(() => !navigation.IsWalking, TripLimit, "The way took too long.");
            }
            while (this.interrupted);

            if (navigation.TripProblem is { } problem)
                throw new RoutineException($"Tireless Navigation didn't get there: {problem}");
        }
        finally
        {
            navigation.Stop();
        }

        yield return Step.Until(() => Player.IsReady && !Player.IsLoading, 60);
    }

    private IEnumerable<Step> GoTo(uint territory, (uint Id, Vector3 At) goal, float within)
    {
        if (Svc.ClientState.TerritoryType == territory && Vector3.Distance(Player.Position, goal.At) <= Close + 2)
            yield break;
        yield return Step.Do(this.Go(() => navigation.TravelTo(territory, goal.At, goal.Id, within)));
    }

    private IEnumerable<Step> UseAnd(uint[] baseIds, Func<bool> until, string problem, Func<bool>? answer)
    {
        // Counted in tries, because a pause doesn't use up any.
        for (var tries = 0; !until(); tries++)
        {
            if (tries * TalkPause > TalkLimit)
                throw new RoutineException(problem);

            if (!Player.IsLoading && !GameUi.AdvanceDialogue() && !GameUi.Answer(true))
            {
                if (GameUi.MenuEntries() is not null)
                {
                    if (answer is null)
                        GameUi.Pick(0);
                    else
                        answer();
                }
                else if (Player.IsMounted)
                {
                    Player.Dismount();
                }
                else if (Player.IsReady)
                {
                    character.Interact(baseIds);
                }
            }

            yield return Step.Wait(TalkPause);
        }

        navigation.Stop();
    }

    private IEnumerable<Step> Rest(Home home)
    {
        if (FindProblem(home) is { } problem)
            throw new RoutineException(problem);

        switch (home)
        {
            case Home.Inn when !Places.IsInn(Svc.ClientState.TerritoryType):
                var hosts = Places.Hosts;
                yield return this.Travel(hosts.City, hosts.Innkeeper);
                yield return this.Use([hosts.Innkeeper.Id], () => Svc.ClientState.TerritoryType == hosts.Inn, "The innkeeper didn't let you in.");
                break;
            case Home.Barracks when Places.OwnCompany is { } company && Svc.ClientState.TerritoryType != company.Barracks:
                yield return this.Travel(company.City, company.BarracksDoor);
                yield return this.Use([company.BarracksDoor.Id], () => Svc.ClientState.TerritoryType == company.Barracks, "The door to the barracks didn't open.");
                break;
            case Home.Apartment when Places.House(EstateType.ApartmentRoom) is { } room && !Places.IsInside(room):
                yield return Step.Do(this.Go(() =>
                    navigation.TravelIntoApartment(room.TerritoryTypeId, room.WardIndex + 1, room.ApartmentDivision > 0, room.RoomNumber)));
                break;
            case Home.House when Places.House(EstateType.PersonalEstate) is { } own && !Places.IsInside(own):
                yield return Step.Do(this.Go(() => navigation.TravelIntoHouse(own.TerritoryTypeId, own.WardIndex + 1, own.PlotIndex + 1)));
                break;
            case Home.FreeCompany when Places.House(EstateType.FreeCompanyEstate) is { } shared && !Places.IsInside(shared):
                yield return Step.Do(this.Go(() => navigation.TravelIntoHouse(shared.TerritoryTypeId, shared.WardIndex + 1, shared.PlotIndex + 1)));
                break;
        }

        yield return Step.Until(() => Player.IsReady && !Player.IsLoading, 60);
    }

    private IEnumerable<Step> GoOut()
    {
        var room = Svc.ClientState.TerritoryType;
        if (Places.DoorOut(room) is not { } door)
            yield break;
        yield return this.Use([door], () => Svc.ClientState.TerritoryType != room && !Player.IsLoading, "The door didn't open.");
        yield return Step.Until(() => Player.IsReady, 30);
    }

    private IEnumerable<Step> TidyScreen()
    {
        for (var i = 0; i < 20; i++)
        {
            CloseNow();
            GameUi.AdvanceDialogue();
            if (Player.IsReady && !Windows.Any(GameUi.IsOpen))
                yield break;
            yield return Step.Wait(0.3);
        }
    }
}
