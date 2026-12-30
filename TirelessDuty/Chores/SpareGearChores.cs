using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

public enum DeliverWith
{
    TirelessDuty,
    AutoRetainer,
}

/// <summary>Takes spare gear apart.</summary>
internal sealed class DesynthChore(Configuration config, Errands errands) : Chore
{
    public override string Title => "Desynthesize spare gear";

    public override string Description =>
        "Keeps everything in a gearset, everything better than a gearset has, and whatever has materia, dye, glamour or a crest, or fits into the armoire.";

    public override bool WorksInQueue => true;

    public override string? FindProblem() => Catalog.IsQuestDone(65688) ? null : "Desynthesis isn't unlocked yet.";

    public override bool IsNeeded() => this.Find().Count > 0;

    public override IEnumerable<Step> Run()
    {
        try
        {
            yield return errands.GetReady();
            var refused = new HashSet<BagItem>();
            while (this.Find().Find(x => !refused.Contains(x)) is { } item)
            {
                this.Status = $"Desynthesizing {item.Data.Name.ExtractText()}";
                yield return Step.Until(() => !Salvage.IsWorking && Player.IsReady, 10, "You are busy with something else.");
                if (Player.FreeSlots < Salvage.SlotsNeeded)
                    throw new RoutineException("Your bags are too full for the materials.");

                // The game has to ask about exactly this item before it is confirmed.
                Salvage.Begin(item);
                yield return Step.Until(() => Salvage.IsAbout(item), 3);
                yield return Step.Wait(0.3);
                if (!Salvage.IsAbout(item))
                {
                    refused.Add(item);
                    Salvage.Close();
                    yield return Step.Wait(0.3);
                    continue;
                }

                Salvage.Confirm();
                yield return Step.Until(() => !Bags.IsStillThere(item), 10);
                if (Bags.IsStillThere(item))
                    refused.Add(item);

                for (var i = 0; i < 12; i++)
                {
                    yield return Step.Wait(0.5);
                    Salvage.Close();
                    if (!Salvage.IsWorking)
                        break;
                }
            }
        }
        finally
        {
            Salvage.Close();
        }
    }

    private List<BagItem> Find() =>
        [.. Bags.Gear(config.DesynthArmoury, config.WantedItems()).Where(x => GearRules.ShouldDesynth(x.Piece, config.Desynth, Bags.HighestSkill)).Select(x => x.Item)];
}

/// <summary>Hands spare gear in for seals.</summary>
internal sealed class DeliverChore(Configuration config, Errands errands, AutoRetainer retainer) : Chore
{
    public override string Title => "Hand in spare gear for seals";

    public override string Description => config.DeliverWith == DeliverWith.AutoRetainer
        ? "At your Grand Company. AutoRetainer hands it in, with its own rules about what to keep."
        : "At your Grand Company. Keeps the same gear as desynthesis does.";

    public override string? FindProblem() => !Delivery.IsUnlocked ? "Your rank in the Grand Company is too low for this."
        : config.DeliverWith == DeliverWith.AutoRetainer && !AutoRetainer.IsAvailable ? "AutoRetainer isn't installed."
        : null;

    public override bool IsNeeded() => config.DeliverWith == DeliverWith.AutoRetainer || Find().Count > 0;

    public override IEnumerable<Step> Run()
    {
        var company = Places.OwnCompany!;
        this.Status = "Going to your Grand Company";
        if (config.UseTickets && Svc.ClientState.TerritoryType != company.City && Bags.Count(company.Ticket) > 0)
        {
            yield return errands.LeaveRoom();
            yield return errands.GetReady();
            Bags.Use(company.Ticket);
            yield return Step.Until(() => Svc.ClientState.TerritoryType == company.City && !Player.IsLoading, 25);
        }

        yield return errands.Travel(company.City, company.Officer);
        if (config.DeliverWith == DeliverWith.AutoRetainer)
        {
            this.Status = "AutoRetainer hands in your gear";
            try
            {
                retainer.Deliver();
                yield return Step.Until(() => retainer.IsBusy, 15, "AutoRetainer didn't start.");
                yield return Step.Until(() => !retainer.IsBusy, 900, "AutoRetainer took too long.");
            }
            finally
            {
                retainer.Abort();
            }

            yield return errands.CloseWindows();
            yield break;
        }

        try
        {
            yield return errands.Use([company.Officer.Id], () => GameUi.IsOpen(Delivery.ListWindow), "The officer didn't open the list.");
            Delivery.OpenList();
            yield return Step.Until(() => Delivery.IsListOpen, 5, "The list for gear didn't open.");
            yield return Step.Do(this.HandIn());
        }
        finally
        {
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private IEnumerable<Step> HandIn()
    {
        var refused = new HashSet<uint>();
        int? listed = null;
        while (Find().Find(x => !refused.Contains(x.Item.Id)) is { Item: { } item, Piece: { } piece })
        {
            this.Status = $"Handing in {item.Data.Name.ExtractText()}";
            // Until the list got shorter, its places are those from before.
            List<uint>? offers = null;
            yield return Step.Until(() => (offers = Delivery.ReadOffers()) is not null && (listed is null || offers.Count < listed), 8, "The list of the Grand Company couldn't be read.");
            var index = offers!.IndexOf(item.Id);
            if (index < 0)
            {
                refused.Add(item.Id);
                continue;
            }

            if (!Delivery.HasRoomFor(piece.Seals))
                throw new RoutineException("You can't carry more seals. Spend some first.");

            var before = Bags.Count(item.Id);
            bool Gone() => Bags.Count(item.Id) < before;
            Delivery.Select(index);
            var pressed = false;
            for (var i = 0; i < 40 && !Gone(); i++)
            {
                yield return Step.Wait(0.25);
                if (GameUi.Question() is { } question)
                {
                    if (!GameUi.Matches(question, Delivery.HighQualityQuestion))
                        throw new RoutineException("The game asked something unexpected.");
                    GameUi.Answer(true);
                }
                else if (!pressed)
                {
                    pressed = Delivery.Confirm();
                }
            }

            if (Gone())
            {
                listed = offers.Count;
                continue;
            }

            refused.Add(item.Id);
            GameUi.Answer(false);
            GameUi.Close(Delivery.RewardWindow);
            yield return Step.Wait(0.5);
        }
    }

    private List<(BagItem Item, GearPiece Piece)> Find()
    {
        var all = Bags.Gear(true, config.WantedItems());
        var pieces = all.ConvertAll(x => x.Piece);
        return all.FindAll(x => GearRules.ShouldDeliver(x.Piece, pieces));
    }
}
