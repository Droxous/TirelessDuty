using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.Chores;

/// <summary>Food, a potion or a manual that is kept up.</summary>
public sealed record Consumable(uint Id, bool IsHq);

/// <summary>Uses every item of a kind, one after the other.</summary>
internal abstract class UseItemsChore(Errands errands) : Chore
{
    protected abstract bool Takes(BagItem item);

    public override bool IsNeeded() => this.Find().Any();

    public override IEnumerable<Step> Run()
    {
        yield return errands.GetReady();
        var refused = new HashSet<uint>();
        while (this.Find().FirstOrDefault(x => !refused.Contains(x.Id)) is { } item)
        {
            this.Status = $"Using {item.Data.Name.ExtractText()}";
            var before = Bags.Count(item.Id);
            Bags.Use(item.Id, item.IsHq);
            yield return Step.Until(() => Bags.Count(item.Id) < before, 7);
            yield return Step.Until(() => Player.IsReady, 10);
            yield return Step.Wait(0.5);
            if (Bags.Count(item.Id) >= before)
                refused.Add(item.Id);
        }
    }

    private IEnumerable<BagItem> Find() => Player.FreeSlots == 0 ? [] : Bags.Read(Bags.Own).Where(this.Takes);
}

/// <summary>Opens the coffers that duties give.</summary>
internal sealed class CofferChore(Configuration config, Errands errands) : UseItemsChore(errands)
{
    private const uint Miscellany = 61;

    /// <summary>What an item does that gives other items: two kinds of coffers and packs of cards.</summary>
    private static readonly uint[] Opens = [1085, 388, 367];

    private readonly Errands errands = errands;

    public override string Title => "Open coffers";

    public override string Description => "Those in your bags. Some give gear for the job you wear.";

    public override bool WorksInQueue => config.CofferGearset == 0;

    public static bool IsCoffer(Item item) => item.ItemUICategory.RowId == Miscellany && Opens.Contains(item.ItemAction.RowId);

    public override IEnumerable<Step> Run()
    {
        var own = Gearsets.Current;
        var changes = config.CofferGearset > 0 && Gearsets.Exists(config.CofferGearset) && config.CofferGearset != own;
        if (changes)
            yield return this.errands.Wear(config.CofferGearset);
        yield return Step.Do(base.Run());
        if (changes && own > 0)
            yield return this.errands.Wear(own);
    }

    protected override bool Takes(BagItem item) => IsCoffer(item.Data) && !config.KeptCoffers.Contains(item.Id);
}

/// <summary>Adds Triple Triad cards to the collection.</summary>
internal sealed class UseCardsChore(Errands errands) : UseItemsChore(errands)
{
    public const uint Cards = 86;

    public override string Title => "Register Triple Triad cards";

    public override string Description => "Those that you don't have yet.";

    public override bool WorksInQueue => true;

    protected override unsafe bool Takes(BagItem item) =>
        item.Data.ItemUICategory.RowId == Cards && !UIState.Instance()->IsTripleTriadCardUnlocked((ushort)item.Data.AdditionalData.RowId);
}

/// <summary>Sells Triple Triad cards at the Gold Saucer.</summary>
internal sealed class SellCardsChore(Configuration config, Errands errands) : Chore
{
    private const string Window = "TripleTriadCoinExchange";
    private const string Dialog = "ShopCardDialog";
    private const uint GoldSaucer = 144;
    private const uint UnlockQuest = 65970;
    private const int SellEntry = 1;

    /// <summary>Where the window keeps how many kinds there are, and the number of cards of the first one.</summary>
    private const int KindsValue = 1;
    private const int FirstCountValue = 124;

    private static readonly (uint Id, System.Numerics.Vector3 At) Vendor = (1016294, new System.Numerics.Vector3(-56.1f, 1.6f, 16.6f));

    public override string Title => "Sell Triple Triad cards";

    public override string Description => "All that are in your bags, at the Gold Saucer. Register new ones first.";

    public override string? FindProblem() => Catalog.IsQuestDone(UnlockQuest) ? null : "The Gold Saucer isn't unlocked yet.";

    public override bool IsNeeded() => CountCards() is > 0 and var count && count >= config.SellCardsFrom && Cards().Count() >= config.SellCardStacksFrom && !this.HasWanted();

    public override IEnumerable<Step> Run()
    {
        // The card trader takes one kind after the other, whatever it is.
        if (this.HasWanted())
            throw new RoutineException("One of the cards in your bags is a goal of yours, so none are sold.");
        this.Status = "Going to the Gold Saucer";
        yield return errands.Travel(GoldSaucer, Vendor);
        this.Status = "Selling cards";
        try
        {
            yield return errands.Use([Vendor.Id], () => GameUi.IsOpen(Window), "The card trader didn't open the window.", () => GameUi.Pick(SellEntry));
            yield return Step.Wait(0.5);
            while (CountCards() is > 0 and var before && GameUi.Number(Window, KindsValue) > 0)
            {
                if (GameUi.Number(Window, FirstCountValue) is not (> 0 and var number))
                    throw new RoutineException("The window of the card trader looks different than expected.");
                GameUi.Send(Window, 0, 0u);
                yield return Step.Until(() => GameUi.IsOpen(Dialog), 4, "The card trader didn't ask how many cards to sell.");
                yield return Step.Wait(0.2);
                GameUi.Send(Dialog, 0, (int)number);
                yield return Step.Until(() => CountCards() < before, 6, "The card trader didn't take the cards.");
                yield return Step.Wait(0.5);
            }
        }
        finally
        {
            Errands.CloseNow();
        }

        yield return errands.CloseWindows();
    }

    private static IEnumerable<BagItem> Cards() => Bags.Read(Bags.Own).Where(x => x.Data.ItemUICategory.RowId == UseCardsChore.Cards);

    private bool HasWanted() => config.WantedItems() is var wanted && Cards().Any(x => wanted.Contains(x.Id));

    private static int CountCards() => Cards().Sum(x => x.Quantity);
}

/// <summary>Keeps food, potions and manuals up.</summary>
internal sealed class EatChore(Configuration config, Errands errands) : Chore
{
    private const ushort Fed = 48;
    private const ushort Medicated = 49;

    private static readonly uint[] Kinds = [44, 45, 46];

    /// <summary>The manuals for squadrons, with what they do.</summary>
    private static readonly Dictionary<uint, uint> Manuals = new()
    {
        [14945] = 1086, [14948] = 1080, [14949] = 1081, [14950] = 1082, [14951] = 1083, [14952] = 1084, [14953] = 1085,
    };

    public override string Title => "Eat and drink";

    public override string Description => "Keeps up the food, potions and squadron manuals that you pick. Best as the last one before a duty.";

    /// <summary>Everything that can be kept up.</summary>
    public static IEnumerable<Item> All => Svc.Data.GetExcelSheet<Item>().Where(x => EffectOf(x) != 0 && !x.Name.IsEmpty);

    public override string? FindProblem() => config.Consumables.Count == 0 ? "Pick what to eat first." : null;

    public override bool IsNeeded() => this.Due().Any();

    public override IEnumerable<Step> Run()
    {
        yield return errands.GetReady();
        foreach (var due in this.Due().ToList())
        {
            var effect = EffectOf(Svc.Data.GetExcelSheet<Item>().GetRow(due.Id));
            var before = LeftOf(effect);
            this.Status = $"Using {Svc.Data.GetExcelSheet<Item>().GetRow(due.Id).Name.ExtractText()}";
            for (var i = 0; i < 3 && LeftOf(effect) <= before; i++)
            {
                yield return Step.Until(() => Player.IsReady, 10);
                Bags.Use(due.Id, due.IsHq);
                yield return Step.Until(() => LeftOf(effect) > before, 6);
            }

            yield return Step.Wait(1);
        }
    }

    private IEnumerable<Consumable> Due() => config.Consumables.Where(x =>
        Bags.CountIn(x.Id, x.IsHq) > 0 && Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(x.Id) is { } item && LeftOf(EffectOf(item)) < config.ConsumeBelow * 60);

    /// <summary>The status that an item gives, or zero.</summary>
    private static uint EffectOf(Item item)
    {
        if (Manuals.TryGetValue(item.RowId, out var manual))
            return manual;
        return Kinds.Contains(item.ItemUICategory.RowId) && item.ItemAction.ValueNullable?.Data[0] is Fed or Medicated ? item.ItemAction.Value.Data[0] : 0u;
    }

    private static float LeftOf(uint effect) => Svc.Objects.LocalPlayer?.StatusList.FirstOrDefault(x => x.StatusId == effect)?.RemainingTime ?? 0;
}
