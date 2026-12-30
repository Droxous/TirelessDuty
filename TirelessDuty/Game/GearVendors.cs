using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;

namespace TirelessDuty.Game;

/// <summary>Who sells gear for gil, and the window for it. Framework thread only.</summary>
internal static unsafe class GearVendors
{
    public const string Window = "Shop";

    /// <summary>A shield, and the jobs that carry one.</summary>
    private static readonly uint[] WithShield = [1, 19];

    /// <summary>The kind of thing that an NPC is in the Level sheet.</summary>
    private const byte Npc = 8;

    /// <param name="Entry">The place in the menu, which may be the one of a topic.</param>
    /// <param name="Topic">The topic that has to be picked first, with its place in the menu.</param>
    private sealed record Vendor(uint Npc, uint Territory, int Entry, (uint Id, int Entry)? Topic);

    /// <summary>Each shop and the NPCs that have it.</summary>
    private static Dictionary<uint, List<Vendor>>? vendors;

    public static int Gil => (int)InventoryManager.Instance()->GetGil();

    public static bool HasShield => WithShield.Contains(Player.JobId);

    /// <summary>The item level of everything that is worn.</summary>
    public static Dictionary<GearPlace, int> Worn() =>
        Bags.Read([InventoryType.EquippedItems]).Where(x => Enum.IsDefined((GearPlace)x.Slot)).ToDictionary(x => (GearPlace)x.Slot, x => (int)x.Data.LevelItem.RowId);

    /// <summary>What the job of the moment can wear at once, from NPCs that can be reached.</summary>
    public static List<GearOffer> Offers()
    {
        var offers = new List<GearOffer>();
        var stat = Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(Player.JobId)?.PrimaryStat ?? 0;
        var shops = Svc.Data.GetExcelSheet<GilShop>();
        var worn = Bags.Read([InventoryType.EquippedItems]).Select(x => x.Id).ToHashSet();
        // The better ones are worn already, so whatever is still there didn't help.
        var owned = Bags.Counts();
        // More of them may be known by now.
        var towns = Svc.Data.GetExcelSheet<Aetheryte>().Where(x => x.IsAetheryte && UIState.Instance()->IsAetheryteUnlocked(x.RowId)).Select(x => x.Territory.RowId).ToHashSet();
        foreach (var (shop, all) in vendors ??= FindVendors())
        {
            var npcs = all.Where(x => towns.Contains(x.Territory)).ToList();
            if (npcs.Count == 0)
                continue;
            if (shops.GetRowOrDefault(shop) is not { FestivalId: 0 } row || !IsDone(row.Quest.RowId) || !Svc.Data.GetSubrowExcelSheet<GilShopItem>().HasRow(shop))
                continue;
            foreach (var sold in Svc.Data.GetSubrowExcelSheet<GilShopItem>().GetRow(shop))
            {
                if (sold.Item.ValueNullable is not { PriceMid: > 0 } item || sold.AchievementRequired.RowId != 0 || sold.StateRequired != 0 || sold.QuestRequired.Any(x => !IsDone(x.RowId)))
                    continue;
                // Without the stat of the job it would only look better.
                if (item.LevelEquip > Player.Level || !item.BaseParam.Any(x => x.RowId == stat) || item.IsUnique && worn.Contains(item.RowId) || owned.ContainsKey(item.RowId) ||
                    !Bags.CanWear(item, Player.JobId) || Bags.PlaceOf(item) is not { } place)
                    continue;
                offers.AddRange(npcs.Select(x => new GearOffer(x.Npc, shop, item.RowId, place, (int)item.LevelItem.RowId, (int)item.PriceMid) { IsUnique = item.IsUnique }));
            }
        }

        return offers;
    }

    /// <summary>Picks the shop in the menu of its NPC, or the topic that leads there.</summary>
    public static bool PickShop(uint npc, uint shop)
    {
        var name = Svc.Data.GetExcelSheet<GilShop>().GetRow(shop).Name.ExtractText();
        if (name.Length > 0 && GameUi.Pick(name))
            return true;
        if (!(vendors ??= FindVendors()).TryGetValue(shop, out var npcs) || npcs.Find(x => x.Npc == npc) is not { } found)
            return false;
        if (found.Topic is not { } topic)
            return GameUi.Pick(found.Entry);
        var row = Svc.Data.GetExcelSheet<TopicSelect>().GetRow(topic.Id);
        var title = row.Name.ExtractText();
        if (title.Length > 0 && GameUi.Pick(title))
            return true;
        // Without names only the length tells which of the two menus it is. The last line may be the one to leave.
        var shops = row.Shop.Count(x => x.RowId != 0);
        return GameUi.Pick(GameUi.MenuEntries()?.Length is { } lines && (lines == shops || lines == shops + 1) ? found.Entry : topic.Entry);
    }

    public static bool IsOpen(uint shop) => GameUi.IsOpen(Window) && Handler(shop) is not null;

    public static bool IsBusy(uint shop)
    {
        var handler = Handler(shop);
        return handler != null && handler->WaitingForTransactionToFinish;
    }

    /// <summary>Returns false when the shop doesn't have it, or asks for more than expected.</summary>
    public static bool Buy(uint shop, GearOffer offer)
    {
        var handler = Handler(shop);
        if (handler == null || ShopEventHandler.Addresses.ExecuteBuy.Value == 0)
            return false;
        for (var i = 0; i < handler->ItemsCount; i++)
        {
            if (handler->Items[i].ItemId != offer.Item || handler->Items[i].PriceBuy > offer.Price || handler->Items[i].PriceBuy > Gil)
                continue;
            handler->BuyItemIndex = i;
            handler->ExecuteBuy(1);
            return true;
        }

        return false;
    }

    private static ShopEventHandler* Handler(uint shop)
    {
        var proxy = ShopEventHandler.AgentProxy.Instance();
        var handler = proxy == null ? null : proxy->Handler;
        return handler != null && handler->Info.EventId.Id == shop ? handler : null;
    }

    private static bool IsDone(uint quest) => quest == 0 || QuestManager.IsQuestComplete(quest);

    private static Dictionary<uint, List<Vendor>> FindVendors()
    {
        var places = new Dictionary<uint, uint>();
        foreach (var level in Svc.Data.GetExcelSheet<Level>().Where(x => x.Type == Npc))
            places.TryAdd(level.Object.RowId, level.Territory.RowId);

        var shops = Svc.Data.GetExcelSheet<GilShop>();
        var topics = Svc.Data.GetExcelSheet<TopicSelect>();
        var found = new Dictionary<uint, List<Vendor>>();
        foreach (var npc in Svc.Data.GetExcelSheet<ENpcBase>())
        {
            if (!places.TryGetValue(npc.RowId, out var territory))
                continue;
            var entry = 0;
            foreach (var data in npc.ENpcData.Where(x => x.RowId != 0))
            {
                if (shops.HasRow(data.RowId))
                {
                    Add(data.RowId, new Vendor(npc.RowId, territory, entry, null));
                }
                else if (topics.GetRowOrDefault(data.RowId) is { } topic)
                {
                    // Its own menu comes up next, so the place in there counts.
                    var at = 0;
                    foreach (var shop in topic.Shop.Where(x => x.RowId != 0))
                    {
                        if (shops.HasRow(shop.RowId))
                            Add(shop.RowId, new Vendor(npc.RowId, territory, at, (data.RowId, entry)));
                        at++;
                    }
                }

                entry++;
            }
        }

        return found;

        void Add(uint shop, Vendor vendor)
        {
            if (!found.TryGetValue(shop, out var npcs))
                found[shop] = npcs = [];
            npcs.Add(vendor);
        }
    }
}
