using Dalamud.Game.ClientState.Conditions;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

/// <summary>Has AutoRetainer send the retainers off again.</summary>
internal sealed class RetainerChore(Configuration config, Errands errands, AutoRetainer retainer) : Chore
{
    private const double Limit = 900;

    public override string Title => "Send retainers off";

    public override string Description => "Goes to a summoning bell once a retainer is back. AutoRetainer does the rest.";

    public override string? FindProblem() => AutoRetainer.IsAvailable ? null : "AutoRetainer isn't installed.";

    public override bool IsNeeded() => Player.FreeSlots > 1 && this.IsBack(config.RetainerWait * 60);

    public override IEnumerable<Step> Run()
    {
        this.Status = "Going to a summoning bell";
        uint bell;
        if (Places.Bells.TryGetValue(config.BellTerritory, out var place))
        {
            bell = place.Id;
            yield return errands.Travel(config.BellTerritory, (place.Id, place.At));
        }
        else
        {
            var home = config.BellHome == Home.None ? Home.Inn : config.BellHome;
            bell = home is Home.Inn or Home.Barracks ? Places.InnBell : Places.HouseBell;
            yield return errands.GoHome(home);
        }

        try
        {
            this.Status = "Waiting for a retainer";
            yield return Step.Until(() => this.IsBack(0), (config.RetainerWait * 60) + 30);
            this.Status = "AutoRetainer takes care of your retainers";
            yield return errands.Use([bell], () => Svc.Condition[ConditionFlag.OccupiedSummoningBell], "There is no summoning bell within reach.");
            Svc.Commands.ProcessCommand("/autoretainer e");
            yield return Step.Until(() => retainer.IsBusy, 20, "AutoRetainer didn't start.");
            DateTime? idle = null;
            yield return Step.Until(() =>
            {
                idle = retainer.IsBusy || (this.IsBack(0) && Player.FreeSlots > 1) ? null : idle ?? DateTime.UtcNow;
                return DateTime.UtcNow - idle > TimeSpan.FromSeconds(3);
            }, Limit, "AutoRetainer took too long.");
        }
        finally
        {
            Svc.Commands.ProcessCommand("/autoretainer d");
            retainer.Abort();
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private bool IsBack(int seconds) => retainer.NextReturn is { } left && left <= seconds;
}

/// <summary>Lets AutoRetainer visit every character once, and comes back.</summary>
internal sealed class OtherCharactersChore(Configuration config, AutoRetainer retainer, Lifestream lifestream) : Chore
{
    private const double Limit = 2 * 60 * 60;

    public override string Title => "Visit your other characters";

    public override string Description => "One round of AutoRetainer's multi mode. Lifestream brings you back afterwards.";

    public override bool ChangesCharacter => true;

    public override string? FindProblem() => !AutoRetainer.IsAvailable ? "AutoRetainer isn't installed." : !Lifestream.IsAvailable ? "Lifestream isn't installed." : null;

    public override bool IsNeeded() => Player.FreeSlots > 1;

    public override IEnumerable<Step> Run()
    {
        var own = Svc.PlayerState.ContentId;
        var name = Svc.PlayerState.CharacterName;
        var world = Svc.PlayerState.HomeWorld.Value.Name.ExtractText();
        this.Status = "AutoRetainer visits your characters";
        try
        {
            retainer.VisitAll(config.OthersDo);
            yield return Step.Until(() => retainer.IsInMultiMode, 15, "AutoRetainer didn't start.");
            yield return Step.Until(() => !retainer.IsInMultiMode && !retainer.IsBusy, Limit, "AutoRetainer took too long.");
        }
        finally
        {
            retainer.Abort();
            Svc.Commands.ProcessCommand("/autoretainer d");
        }

        this.Status = $"Going back to {name}";
        for (var i = 0; i < 3 && !IsBack(own); i++)
        {
            yield return Step.Until(() => !lifestream.IsBusy && (!Svc.ClientState.IsLoggedIn || Player.IsReady), 300);
            if (IsBack(own))
                break;
            lifestream.ChangeTo(name, world);
            yield return Step.Until(() => IsBack(own) && !lifestream.IsBusy, 300);
        }

        if (!IsBack(own))
            throw new RoutineException($"The way back to {name} didn't work.");
    }

    private static bool IsBack(ulong own) => Player.IsLoggedIn && Player.IsReady && Svc.PlayerState.ContentId == own;
}

/// <summary>Puts glamour items into the armoire or the dresser of an inn.</summary>
internal sealed class StoreChore(Errands errands, GlamourLog glamour, bool toArmoire) : Chore
{
    /// <summary>What the two do when they are used.</summary>
    private const uint ArmoireEvent = 720978;
    private const uint DresserEvent = 721347;

    private const uint DresserQuest = 68553;

    public override string Title => toArmoire ? "Fill the armoire" : "Fill the glamour dresser";

    public override string Description => "At an inn, with what you don't have in there yet. Glamour Log picks the items.";

    public override string? FindProblem() => !GlamourLog.IsAvailable ? "Glamour Log isn't installed."
        : !toArmoire && !Catalog.IsQuestDone(DresserQuest) ? "The glamour dresser isn't unlocked yet."
        : null;

    public override bool IsNeeded() => toArmoire ? glamour.HasForArmoire : glamour.HasForDresser;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Going to an inn";
        yield return errands.GoHome(Home.Inn);
        this.Status = "Storing glamour items";
        try
        {
            yield return Step.Until(() => this.Find() is not null, 10, "This inn has nothing to store them in.");
            yield return errands.Use([this.Find()!.Value], () => glamour.IsReady, "Glamour Log can't store anything here.");
            glamour.Store();
            yield return Step.Until(() => glamour.IsBusy, 5);
            yield return Step.Until(() => !glamour.IsBusy, 600, "Glamour Log took too long.");
        }
        finally
        {
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private uint? Find() => World.FindByEvent(toArmoire ? ArmoireEvent : DresserEvent);
}

/// <summary>Buys what is on a list of Tireless Shopper or Knightshopper.</summary>
internal sealed class ShopChore(Configuration config, TirelessShopper tireless, Knightshopper knight) : Chore
{
    public override string Title => "Go shopping";

    public override string Description => "Buys what is on one of your lists in Tireless Shopper, or what Knightshopper buys for one currency.";

    public override string? FindProblem() => TirelessShopper.IsUsed
        ? config.ShopList == Guid.Empty ? "No shopping list is chosen." : null
        : Knightshopper.IsAvailable ? null : "Neither Tireless Shopper nor Knightshopper is installed.";

    public override bool IsNeeded() => true;

    public override IEnumerable<Step> Run()
    {
        this.Status = "Shopping";
        Shopper shopper = TirelessShopper.IsUsed ? tireless : knight;
        var (started, refused) = TirelessShopper.IsUsed ? tireless.Start(config.ShopList) : knight.Start(config.ShopWith);
        if (refused is not null)
            throw new RoutineException($"The shopping didn't start: {refused}");
        if (started is not { } purchase)
            yield break;
        try
        {
            yield return Step.Until(() => !shopper.IsRunning(purchase), 1200, "The shopping took too long.");
            if (shopper.FindProblem(purchase) is { } problem)
                throw new RoutineException($"The shopping stopped: {problem}");
        }
        finally
        {
            shopper.Cancel(purchase);
        }
    }
}

/// <summary>Has AutoRetainer throw away what is on its list.</summary>
internal sealed class DiscardChore(Errands errands, AutoRetainer retainer) : Chore
{
    public override string Title => "Discard junk";

    public override string Description => "What is on AutoRetainer's discard list. It can't be brought back.";

    public override bool WorksInQueue => true;

    public override string? FindProblem() => AutoRetainer.IsAvailable ? null : "AutoRetainer isn't installed.";

    public override bool IsNeeded() => true;

    public override IEnumerable<Step> Run()
    {
        this.Status = "AutoRetainer discards items";
        yield return errands.GetReady();
        try
        {
            Svc.Commands.ProcessCommand("/ays discard");
            yield return Step.Until(() => retainer.IsBusy, 3);
            yield return Step.Until(() => !retainer.IsBusy, 300, "AutoRetainer took too long.");
        }
        finally
        {
            retainer.Abort();
        }
    }
}
