using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace TirelessDuty.Plugins;

/// <summary>What a cycle through all characters takes care of. The numbers are AutoRetainer's.</summary>
public enum MultiMode
{
    Retainers,
    Submersibles,
    Everything,
}

/// <summary>What Knightshopper can spend. The numbers are its own.</summary>
public enum ShopCurrency
{
    BicolorGemstones = 0,
    Gil = 2,
    Hunt = 3,
    Mgp = 4,
    Pvp = 5,
    Scrips = 6,
    Tomestones = 7,
    Firmament = 8,
    Cosmocredits = 9,
    OccultCrescent = 10,
}

/// <summary>Sends retainers off again.</summary>
internal sealed class AutoRetainer
{
    public const string Name = "AutoRetainer";

    private const string Prefix = "AutoRetainer.PluginState.";

    private readonly ICallGateSubscriber<bool> busy = Svc.PluginInterface.GetIpcSubscriber<bool>(Prefix + "IsBusy");
    private readonly ICallGateSubscriber<ulong, long?> remaining = Svc.PluginInterface.GetIpcSubscriber<ulong, long?>(Prefix + "GetClosestRetainerVentureSecondsRemaining");
    private readonly ICallGateSubscriber<object> abort = Svc.PluginInterface.GetIpcSubscriber<object>(Prefix + "AbortAllTasks");
    private readonly ICallGateSubscriber<int?, object> single = Svc.PluginInterface.GetIpcSubscriber<int?, object>(Prefix + "EnableSingleMultiMode");
    private readonly ICallGateSubscriber<bool> multi = Svc.PluginInterface.GetIpcSubscriber<bool>(Prefix + "GetMultiModeStatus");
    private readonly ICallGateSubscriber<object> deliver = Svc.PluginInterface.GetIpcSubscriber<object>("AutoRetainer.GC.EnqueueInitiation");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    public bool IsBusy => Ipc.Ask(this.busy.InvokeFunc, false);

    public bool IsInMultiMode => Ipc.Ask(this.multi.InvokeFunc, false);

    /// <summary>Seconds until a retainer is back, or null when it doesn't know of any.</summary>
    public long? NextReturn => Ipc.Ask(() => this.remaining.InvokeFunc(Svc.PlayerState.ContentId), null);

    public bool Deliver() => Ipc.Tell(this.deliver.InvokeAction);

    public bool VisitAll(MultiMode what) => Ipc.Tell(() => this.single.InvokeAction((int)what));

    public void Abort()
    {
        if (this.IsBusy)
            Ipc.Tell(this.abort.InvokeAction);
    }
}

/// <summary>Stores glamour items away.</summary>
internal sealed class GlamourLog
{
    public const string Name = "GlamourLog";

    private const int Armoire = 1;
    private const int Dresser = 2;

    private readonly ICallGateSubscriber<bool> busy = Svc.PluginInterface.GetIpcSubscriber<bool>("GlamourLog.IsBusy");
    private readonly ICallGateSubscriber<bool> ready = Svc.PluginInterface.GetIpcSubscriber<bool>("GlamourLog.ReadyToStore");
    private readonly ICallGateSubscriber<bool> store = Svc.PluginInterface.GetIpcSubscriber<bool>("GlamourLog.EntrustAll");
    private readonly ICallGateSubscriber<int> anything = Svc.PluginInterface.GetIpcSubscriber<int>("GlamourLog.HasAnythingToStore");
    private readonly ICallGateSubscriber<uint, bool> complete = Svc.PluginInterface.GetIpcSubscriber<uint, bool>("GlamourLog.IsContentComplete");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    public bool IsBusy => Ipc.Ask(this.busy.InvokeFunc, false);

    public bool IsReady => Ipc.Ask(this.ready.InvokeFunc, false);

    public bool HasForArmoire => (Ipc.Ask(this.anything.InvokeFunc, 0) & Armoire) != 0;

    public bool HasForDresser => (Ipc.Ask(this.anything.InvokeFunc, 0) & Dresser) != 0;

    public bool Store() => Ipc.Ask(this.store.InvokeFunc, false);

    /// <summary>Whether everything that drops in a duty is collected.</summary>
    public bool HasAllOf(uint duty) => IsAvailable && Ipc.Ask(() => this.complete.InvokeFunc(duty), false);
}

/// <summary>Knows the best gear for a gearset.</summary>
internal sealed class Gearsetter
{
    public const string Name = "Gearsetter";

    private readonly ICallGateSubscriber<byte, List<(uint ItemId, InventoryType? Container, byte? Slot, RaptureGearsetModule.GearsetItemIndex Target)>?> recommend =
        Svc.PluginInterface.GetIpcSubscriber<byte, List<(uint, InventoryType?, byte?, RaptureGearsetModule.GearsetItemIndex)>?>("Gearsetter.GetRecommendationsForGearset");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    /// <param name="number">The number that the game shows.</param>
    public List<(uint ItemId, InventoryType Container, int Slot, int Target)> Recommend(int number) =>
        [.. (Ipc.Ask(() => this.recommend.InvokeFunc((byte)(number - 1)), null) ?? []).Where(x => x.Container is not null && x.Slot is not null)
            .Select(x => (x.ItemId, x.Container!.Value, (int)x.Slot!.Value, (int)x.Target))];
}

/// <summary>Updates the gearset that is worn.</summary>
internal sealed class Stylist
{
    public const string Name = "Stylist";

    private readonly ICallGateSubscriber<bool?, bool?, object> update = Svc.PluginInterface.GetIpcSubscriber<bool?, bool?, object>("Stylist.UpdateCurrentGearsetEx");
    private readonly ICallGateSubscriber<bool> busy = Svc.PluginInterface.GetIpcSubscriber<bool>("Stylist.IsBusy");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    public bool IsBusy => Ipc.Ask(this.busy.InvokeFunc, false);

    public bool Update() => Ipc.Tell(() => this.update.InvokeAction(null, true));
}

/// <summary>What the two plugins that buy things have in common.</summary>
internal abstract class Shopper(string name)
{
    private const int Started = 0;
    private const int EmptyList = 3;

    private readonly ICallGateSubscriber<Guid, bool> running = Svc.PluginInterface.GetIpcSubscriber<Guid, bool>($"{name}.Purchase.IsRunning");
    private readonly ICallGateSubscriber<Guid, bool> cancel = Svc.PluginInterface.GetIpcSubscriber<Guid, bool>($"{name}.Purchase.Cancel");
    private readonly ICallGateSubscriber<Guid, (int, int, int, uint, string)> status =
        Svc.PluginInterface.GetIpcSubscriber<Guid, (int, int, int, uint, string)>($"{name}.Purchase.GetStatus");

    /// <summary>The purchase is null when there is nothing to buy or when it can't.</summary>
    protected static (Guid? Purchase, string? Problem) Start(Func<(int, Guid, string)> call)
    {
        var (result, id, message) = Ipc.Ask(call, (-1, Guid.Empty, "It didn't answer."));
        return result switch
        {
            Started => (id, null),
            EmptyList => (null, null),
            _ => (null, message),
        };
    }

    public bool IsRunning(Guid purchase) => Ipc.Ask(() => this.running.InvokeFunc(purchase), false);

    /// <summary>What went wrong, or null.</summary>
    public string? FindProblem(Guid purchase)
    {
        const int failed = 4;
        var (state, _, _, _, message) = Ipc.Ask(() => this.status.InvokeFunc(purchase), default);
        return state == failed ? message : null;
    }

    public void Cancel(Guid purchase)
    {
        if (this.IsRunning(purchase))
            Ipc.Ask(() => this.cancel.InvokeFunc(purchase), false);
    }
}

/// <summary>Buys what is on its lists.</summary>
internal sealed class Knightshopper() : Shopper(Name)
{
    public const string Name = "Knightshopper";

    private readonly ICallGateSubscriber<int, (int, Guid, string)> start = Svc.PluginInterface.GetIpcSubscriber<int, (int, Guid, string)>($"{Name}.Purchase.Start");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    public (Guid? Purchase, string? Problem) Start(ShopCurrency currency) => Start(() => this.start.InvokeFunc((int)currency));
}

/// <summary>Buys what is on one of the player's lists there.</summary>
internal sealed class TirelessShopper() : Shopper(Name)
{
    public const string Name = "TirelessShopper";

    private readonly ICallGateSubscriber<(Guid, string)[]> lists = Svc.PluginInterface.GetIpcSubscriber<(Guid, string)[]>($"{Name}.GetLists");
    private readonly ICallGateSubscriber<Guid, (int, Guid, string)> start = Svc.PluginInterface.GetIpcSubscriber<Guid, (int, Guid, string)>($"{Name}.Purchase.StartList");

    /// <summary>Whoever still has Knightshopper goes on with it, because their lists are there.</summary>
    public static bool IsUsed => Ipc.IsLoaded(Name) && !Knightshopper.IsAvailable;

    public (Guid Id, string Name)[] Lists => Ipc.Ask(this.lists.InvokeFunc, []);

    public (Guid? Purchase, string? Problem) Start(Guid list) => Start(() => this.start.InvokeFunc(list));
}

/// <summary>Sells and sorts what is in the bags.</summary>
internal sealed class JunkAway
{
    public const string Name = "JunkAway";

    private readonly ICallGateSubscriber<bool> busy = Svc.PluginInterface.GetIpcSubscriber<bool>($"{Name}.IsBusy");

    private readonly ICallGateSubscriber<(int, string)> sell = Svc.PluginInterface.GetIpcSubscriber<(int, string)>($"{Name}.Sell");
    private readonly ICallGateSubscriber<(int, int, string)> preview = Svc.PluginInterface.GetIpcSubscriber<(int, int, string)>($"{Name}.PreviewSale");
    private readonly ICallGateSubscriber<(int, int, int, int, string)> status = Svc.PluginInterface.GetIpcSubscriber<(int, int, int, int, string)>($"{Name}.GetStatus");
    private readonly ICallGateSubscriber<bool> stop = Svc.PluginInterface.GetIpcSubscriber<bool>($"{Name}.Stop");

    public bool IsBusy => Ipc.Ask(this.busy.InvokeFunc, false);

    /// <summary>Whether it can tell before the trip what it would sell. That came with 1.5.</summary>
    public bool CanSell => this.preview.HasFunction && this.sell.HasFunction;

    /// <summary>What a sale would find in the bags now.</summary>
    public (JunkAnswer Answer, string Message) Preview()
    {
        var (answer, _, message) = Ipc.Ask(this.preview.InvokeFunc, ((int)JunkAnswer.NotReady, 0, ""));
        return ((JunkAnswer)answer, message);
    }

    /// <summary>Sells at the open shop, by the rules the player has set there.</summary>
    public (JunkAnswer Answer, string Message) Sell()
    {
        var (answer, message) = Ipc.Ask(this.sell.InvokeFunc, ((int)JunkAnswer.NotReady, ""));
        return ((JunkAnswer)answer, message);
    }

    public bool IsSelling => Ipc.Ask(this.status.InvokeFunc, default).Item1 == SellingState;

    public void Stop() => Ipc.Ask(this.stop.InvokeFunc, false);

    private const int SellingState = 1;
}

/// <summary>JunkAway's own numbers.</summary>
internal enum JunkAnswer
{
    Started = 0,
    NothingToSell = 1,
    Busy = 2,
    NotReady = 3,
    NotPossible = 4,
    NeedsPlayer = 5,
}

/// <summary>Changes the character.</summary>
internal sealed class Lifestream
{
    public const string Name = "Lifestream";

    private readonly ICallGateSubscriber<bool> busy = Svc.PluginInterface.GetIpcSubscriber<bool>("Lifestream.IsBusy");
    private readonly ICallGateSubscriber<string, string, int> change = Svc.PluginInterface.GetIpcSubscriber<string, string, int>("Lifestream.ChangeCharacter");

    public static bool IsAvailable => Ipc.IsLoaded(Name);

    public bool IsBusy => Ipc.Ask(this.busy.InvokeFunc, false);

    public bool ChangeTo(string character, string world) => Ipc.Ask(() => this.change.InvokeFunc(character, world), -1) == 0;
}
