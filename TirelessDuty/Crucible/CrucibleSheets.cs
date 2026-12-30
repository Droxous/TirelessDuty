#pragma warning disable PendingExcelSchema // The game's sheets of the Crucible only have names there.
using System.Globalization;
using System.Numerics;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using Sheets = Lumina.Excel.Sheets.Experimental;

namespace TirelessDuty.Crucible;

/// <param name="Number">Counts from 1, as in the list of the boards.</param>
/// <param name="Places">How many familiars may come along.</param>
internal sealed record CrucibleBoardInfo(uint Number, int Places);

/// <summary>What the game's sheets tell about the Crucible.</summary>
internal static class CrucibleSheets
{
    private const string EntranceTalk = "custom/009/CtsXbmEntrance_00976";
    private const uint ChallengeRow = 1;
    private const uint BestiaryRow = 3;
    private const uint EntranceMenu = 721872;

    /// <summary>The text in front of the names of the families in the Addon sheet.</summary>
    private const uint FamilyNames = 17740;

    /// <summary>In the map of a board: a square, and not a way between two of them.</summary>
    private const int SquareEntry = 1;

    private const float MapCenter = 1024;

    private static Dictionary<uint, CrucibleItem>? items;
    private static Dictionary<uint, (string Name, int Family)>? familiars;

    public static IReadOnlyDictionary<uint, CrucibleItem> Items => items ??= Svc.Data.GetExcelSheet<Sheets.XBMItem>()
        .Where(x => x.RowId > 0 && x.Type.RowId > 0 && !x.Name.IsEmpty)
        .ToDictionary(x => x.RowId, x => new CrucibleItem(x.RowId, x.Name.ExtractText(), CrucibleGoods.KindOf(x.RowId, (int)x.Type.RowId), x.SellPrice));

    public static IReadOnlyDictionary<uint, (string Name, int Family)> Familiars => familiars ??= Svc.Data.GetExcelSheet<Sheets.XBMPet>()
        .Where(x => x.RowId > 0 && x.Pet.ValueNullable is { Name.IsEmpty: false })
        .ToDictionary(x => x.RowId, x => (CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x.Pet.Value.Name.ExtractText()), (int)x.Classification));

    /// <summary>What the entrance offers, in the language of the client.</summary>
    public static string ChallengeOption => ReadTalk(ChallengeRow);

    public static string BestiaryOption => ReadTalk(BestiaryRow);

    public static string EntranceOption => Clean(Svc.Data.GetExcelSheet<CustomTalk>().GetRowOrDefault(EntranceMenu)?.MainOption.ExtractText());

    public static CrucibleItem? Item(uint id) => Items.GetValueOrDefault(id);

    public static string NameOf(uint familiar) => Familiars.TryGetValue(familiar, out var found) ? found.Name : $"Familiar {familiar}";

    public static string FamilyName(int family) =>
        Svc.Data.GetExcelSheet<Addon>().GetRowOrDefault(FamilyNames + (uint)family)?.Text.ExtractText() is { Length: > 0 } name ? name : $"Family {family}";

    /// <summary>The numbers of everyone the character has, or null while the game doesn't know.</summary>
    public static unsafe IReadOnlyList<uint>? Owned()
    {
        var manager = XBMManager.Instance();
        return manager == null || manager->State != XBMManager.DataState.Received ? null : [.. Familiars.Keys.Where(x => manager->IsPetUnlocked(x))];
    }

    public static CrucibleBoardInfo? Info(DutyInfo duty)
    {
        foreach (var row in Svc.Data.GetExcelSheet<Sheets.XBMContent>())
        {
            if (row.RowId > 0 && row.ContentFinderCondition.RowId == duty.Id)
                return new CrucibleBoardInfo(row.RowId, row.TeamSize);
        }

        return null;
    }

    /// <summary>The squares of a board, or null when they don't make sense anymore.</summary>
    public static CrucibleBoard? ReadBoard(DutyInfo duty)
    {
        if (Info(duty) is not { } info ||
            Svc.Data.GetSubrowExcelSheet<XBMContentStageEvent>().GetRowOrDefault(info.Number) is not { } events ||
            Svc.Data.GetSubrowExcelSheet<XBMContentStageEventMap>().GetRowOrDefault(info.Number) is not { } entries)
            return null;

        var kinds = events.ToDictionary(x => (int)x.SubrowId, x => (CrucibleStopKind)x.Unknown0);
        var squares = entries.Where(x => x.Unknown2 == SquareEntry).GroupBy(x => (int)x.Unknown3).ToDictionary(x => x.Key, x => (X: (int)x.First().Unknown0, Y: (int)x.First().Unknown1));
        var ways = entries.Where(x => x.Unknown2 != SquareEntry).Select(x => ((int)x.Unknown3, (int)x.Unknown4));
        var markers = ReadMarkers(duty.TerritoryId);

        // The start has no marker, but it fits into the grid.
        var columns = squares.Where(x => markers.ContainsKey(x.Key)).Select(x => (x.Value.X, markers[x.Key].X)).ToList();
        var rows = squares.Where(x => markers.ContainsKey(x.Key)).Select(x => (x.Value.Y, markers[x.Key].Y)).ToList();
        var stops = new List<CrucibleStop>();
        foreach (var (id, cell) in squares)
        {
            var at = markers.TryGetValue(id, out var marker) ? marker :
                CrucibleBoard.Estimate(columns, cell.X) is { } x && CrucibleBoard.Estimate(rows, cell.Y) is { } y ? new Vector2(x, y) : (Vector2?)null;
            if (at is { } known)
                stops.Add(new CrucibleStop(id, kinds.GetValueOrDefault(id), known));
        }

        var board = new CrucibleBoard(stops, ways);
        return board.IsComplete ? board : null;
    }

    private static Dictionary<int, Vector2> ReadMarkers(uint territory)
    {
        var markers = new Dictionary<int, Vector2>();
        if (Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.Map.ValueNullable is not { } map ||
            Svc.Data.GetSubrowExcelSheet<MapMarker>().GetRowOrDefault(map.MapMarkerRange) is not { } rows)
            return markers;

        var scale = map.SizeFactor / 100f;
        foreach (var row in rows.Where(x => x.Icon != 0))
            markers[(int)row.DataKey.RowId] = new Vector2(((row.X - MapCenter) / scale) - map.OffsetX, ((row.Y - MapCenter) / scale) - map.OffsetY);
        return markers;
    }

    private static string ReadTalk(uint row) =>
        Clean(Svc.Data.GetExcelSheet<RawRow>(name: EntranceTalk).GetRowOrDefault(row)?.ReadStringColumn(1).ExtractText());

    /// <summary>The menu leaves out the end of a sentence.</summary>
    private static string Clean(string? text) => (text ?? "").TrimEnd('.', '。', ' ');
}
