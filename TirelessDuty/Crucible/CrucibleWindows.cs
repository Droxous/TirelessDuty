using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Crucible;

/// <summary>
/// The windows of the Crucible. Whoever reads one gets a <see cref="RoutineException"/> when something else is there than expected, so
/// that nothing is clicked blindly after a game update.
/// </summary>
internal static unsafe class CrucibleWindows
{
    public const string Boards = "XBMStageList";
    public const string Board = "XBMStageDetailList";
    public const string Team = "XBMPetParty";
    public const string Bestiary = "XBMMonsterNotebook";
    public const string BestiaryFilter = "XBMMonsterNotebookFilterSetting";
    public const string Treasure = "XBMContentsTreasure";
    public const string Loot = "XBMContentsBooty";
    public const string Shop = "XBMContentsItemShop";
    public const string Result = "XBMResult";
    public const string Menu = "ContextMenu";

    private const string Hud = "XBMContentsMainHUD";

    private const uint TeamButton = 21;
    private const uint ShopCloseButton = 40;
    private const uint ResultButton = 61;

    private const int TeamFirst = 6;
    private const int TeamStride = 77;
    private const int MostMeals = 6;

    private const int BestiaryFirst = 24;
    private const int BestiaryStride = 8;
    private const int BestiaryPageSize = 25;
    private const int BestiaryClicks = 4;

    private const int StockFirst = 3;
    private const int MostStock = 30;

    /// <summary>The size of a chest, and of what a fight leaves behind.</summary>
    private const int Choices = 4;

    /// <summary>All lists of items look the same.</summary>
    private const int ItemStride = 5;
    private const int BagSize = 10;

    /// <summary>Whether the window is done with loading.</summary>
    public static bool IsTeamReady => GameUi.IsOpen(Team) && Flag(Team, 0);

    /// <summary>What the player is about to feed.</summary>
    public static uint FeedItem => Id(Team, 1187);

    public static bool IsFiltered => Flag(Bestiary, 8);

    public static int Pages => (int)Id(Bestiary, 9);

    public static int Page => (int)Id(Bestiary, 10);

    public static int ShopCoins => CrucibleGoods.Number(Words(Shop, 1));

    public static bool HasLootCoins => !Flag(Loot, 5) && CrucibleGoods.Number(Words(Loot, 4)) > 0;

    public static IReadOnlyList<TeamMember> ReadTeam()
    {
        var count = Id(Team, 5);
        if (count > CrucibleTeams.Largest)
            throw Changed(Team);

        var team = new List<TeamMember>();
        for (var i = 0; i < count; i++)
        {
            var at = TeamFirst + (i * TeamStride);
            var number = Id(Team, at + 76);
            var meals = (int)Id(Team, at + 72);
            if (!CrucibleSheets.Familiars.ContainsKey(number) || meals > MostMeals)
                throw Changed(Team);

            uint[] food = [.. Enumerable.Range(0, meals).Select(x => Id(Team, at + 8 + (x * 2)))];
            var slot = (int)Id(Team, at + 74);
            team.Add(new TeamMember(i, number, CrucibleGoods.Number(Words(Team, at)), Id(Team, at + 5), Id(Team, at + 6),
                slot < CrucibleTeams.Fighters ? slot : null, Flag(Team, at + 2), meals, (int)Id(Team, at + 73), food));
        }

        return team;
    }

    /// <summary>The numbers of the familiars on the page of the bestiary, by their place on it. Zero where nobody is.</summary>
    public static IReadOnlyList<uint> ReadPage() => [.. Enumerable.Range(0, BestiaryPageSize).Select(x => Id(Bestiary, BestiaryFirst + (x * BestiaryStride)))];

    /// <summary>The familiar whose details the bestiary shows, or null.</summary>
    public static Familiar? ReadSelected()
    {
        if (!Flag(Bestiary, 255) || !CrucibleSheets.Familiars.TryGetValue(Id(Bestiary, 5), out var known))
            return null;
        // On a board the first one may be held down to the rank of the board.
        var rank = CrucibleGoods.Number(Words(Bestiary, 259)) is > 0 and var own ? own : CrucibleGoods.Number(Words(Bestiary, 258));
        return rank == 0 ? null : new Familiar(Id(Bestiary, 5), known.Family, rank, Id(Bestiary, 263));
    }

    public static IReadOnlyList<CrucibleOffer> ReadTreasure() =>
        [.. Enumerable.Range(0, Choices).Select(x => new CrucibleOffer(x, Id(Treasure, 3 + (x * ItemStride) + 3), 0, Flag(Treasure, 126 + x)))];

    public static CrucibleBag ReadTreasureBag() => ReadBag(Treasure, 24, 75);

    public static IReadOnlyList<CrucibleOffer> ReadLoot() =>
        [.. Enumerable.Range(0, Choices).Select(x => new CrucibleOffer(x, Id(Loot, 9 + (x * ItemStride)), 0, Flag(Loot, 129 + x)))];

    public static CrucibleBag ReadLootBag() => ReadBag(Loot, 27, 78);

    public static IReadOnlyList<CrucibleOffer> ReadStock()
    {
        var count = Id(Shop, 2);
        if (count > MostStock)
            throw Changed(Shop);
        return
        [
            .. Enumerable.Range(0, (int)count).Select(x => (Index: x, At: StockFirst + (x * ItemStride)))
                .Select(x => new CrucibleOffer(x.Index, Id(Shop, x.At + 1), CrucibleGoods.Number(Words(Shop, x.At + 2)), Flag(Shop, x.At + 4))),
        ];
    }

    public static CrucibleBag ReadShopBag() => ReadBag(Shop, 154, 205);

    /// <summary>What can be sold, by its place in the bag.</summary>
    public static IReadOnlyList<CrucibleOffer> ReadShopSlots(bool gear) =>
        [.. (gear ? ReadGear(Shop, 205) : ReadSlots(Shop, 154)).Select(x => new CrucibleOffer(x.Index, x.Item))];

    /// <summary>What can be used, or null while it isn't shown.</summary>
    public static IReadOnlyList<CrucibleSlot>? ReadItems() => GameUi.IsOpen(Hud) ? [.. ReadSlots(Hud, 9)] : null;

    /// <summary>The button of the team's window, which rests at a camp and goes back in a shop.</summary>
    public static bool PressTeamButton() => Press(Team, TeamButton);

    public static bool PressShopClose() => Press(Shop, ShopCloseButton);

    public static bool PressResult() => Press(Result, ResultButton);

    /// <summary>Clicks a familiar of the bestiary. That shows its details, and takes it into the team or out of it when there is one.</summary>
    public static bool ClickFamiliar(int place)
    {
        var addon = GameUi.Get(Bestiary);
        if (addon == null)
            return false;
        var click = Find(&addon->UldManager, AtkEventType.MouseDown, (uint)(BestiaryClicks + place), 0);
        if (click == null)
            throw Changed(Bestiary);
        GameUi.Send(Bestiary, 5, place);
        var data = default(AtkEventData);
        addon->ReceiveEvent(AtkEventType.MouseDown, (int)click->Param, click, &data);
        return true;
    }

    /// <summary>Shows every familiar again.</summary>
    public static void ResetFilter()
    {
        var addon = GameUi.Get(BestiaryFilter);
        if (addon == null)
            return;
        fixed (byte* nothing = "\0"u8)
        {
            var values = stackalloc AtkValue[5];
            for (var i = 0; i < 5; i++)
                values[i] = new AtkValue { Type = AtkValueType.UInt };
            values[1] = new AtkValue { Type = AtkValueType.String, String = nothing };
            addon->FireCallback(5, values, true);
        }
    }

    public static bool UseItem(int slot)
    {
        var director = EventFramework.Instance()->GetInstanceContentDirector();
        if (director == null || director->InstanceContentType != InstanceContentType.CrucibleOfTheUnbroken || slot is < 0 or >= BagSize)
            return false;
        ((InstanceContentCrucibleOfTheUnbroken*)director)->UseItem((uint)slot, 0);
        return true;
    }

    private static CrucibleBag ReadBag(string window, int items, int gear) => new(
        [.. ReadSlots(window, items).Select(x => x.Item)],
        [.. ReadGear(window, gear).Select(x => x.Item)]);

    /// <summary>Gear has a mark of its own for places that are taken.</summary>
    private static IEnumerable<CrucibleSlot> ReadGear(string window, int first) => ReadSlots(window, first).Where(x => Flag(window, first + (x.Index * ItemStride)));

    private static IEnumerable<CrucibleSlot> ReadSlots(string window, int first)
    {
        for (var i = 0; i < BagSize; i++)
        {
            var at = first + (i * ItemStride);
            var item = Id(window, at + 3);
            if (item > 0)
                yield return new CrucibleSlot(i, item, Flag(window, at + 1));
        }
    }

    private static bool Press(string window, uint node)
    {
        var addon = GameUi.Get(window);
        if (addon == null)
            return false;
        var found = addon->UldManager.SearchNodeById(node);
        var button = found == null ? null : found->GetAsAtkComponentButton();
        if (button == null)
            throw Changed(window);
        if (!button->IsEnabled)
            return false;
        for (var click = found->AtkEventManager.Event; click != null; click = click->NextEvent)
        {
            if (click->State.EventType != AtkEventType.ButtonClick)
                continue;
            addon->ReceiveEvent(AtkEventType.ButtonClick, (int)click->Param, click);
            return true;
        }

        throw Changed(window);
    }

    private static AtkEvent* Find(AtkUldManager* nodes, AtkEventType type, uint param, int depth)
    {
        const int deepest = 6;
        for (var i = 0; i < nodes->NodeListCount && depth <= deepest; i++)
        {
            var node = nodes->NodeList[i];
            if (node == null || !node->IsVisible())
                continue;
            for (var found = node->AtkEventManager.Event; found != null; found = found->NextEvent)
            {
                if (found->State.EventType == type && found->Param == param)
                    return found;
            }

            var component = node->GetAsAtkComponentNode();
            if (component == null || component->Component == null)
                continue;
            var inside = Find(&component->Component->UldManager, type, param, depth + 1);
            if (inside != null)
                return inside;
        }

        return null;
    }

    private static uint Id(string window, int index)
    {
        var value = At(window, index);
        return value.Type switch
        {
            AtkValueType.UInt => value.UInt,
            AtkValueType.Int when value.Int >= 0 => (uint)value.Int,
            AtkValueType.Undefined or AtkValueType.Null => 0,
            _ => throw Changed(window),
        };
    }

    private static bool Flag(string window, int index)
    {
        var value = At(window, index);
        return value.Type switch
        {
            AtkValueType.Bool => value.Byte != 0,
            AtkValueType.Undefined or AtkValueType.Null => false,
            _ => throw Changed(window),
        };
    }

    private static string Words(string window, int index)
    {
        var value = At(window, index);
        return value.Type switch
        {
            AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString => value.String.Value == null ? "" : value.String.ExtractText(),
            AtkValueType.Undefined or AtkValueType.Null => "",
            _ => throw Changed(window),
        };
    }

    private static AtkValue At(string window, int index)
    {
        var addon = GameUi.Get(window);
        if (addon == null)
            throw new RoutineException("A window of the Crucible closed too early.");
        return index < addon->AtkValuesCount ? addon->AtkValues[index] : throw Changed(window);
    }

    private static RoutineException Changed(string window)
    {
        Svc.Log.Warning($"The window {window} isn't built as expected");
        return new RoutineException("A window of the Crucible looks different than expected, probably since a game update. Tireless Duty doesn't touch it.");
    }
}
