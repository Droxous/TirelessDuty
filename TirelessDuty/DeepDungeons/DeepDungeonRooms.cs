using System.Numerics;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;

namespace TirelessDuty.DeepDungeons;

/// <summary>Reads where the rooms are from the areas that the game uses for its own map.</summary>
internal static class DeepDungeonRooms
{
    /// <summary>The priority of an area is this and the number of its room.</summary>
    private const int FirstRoom = 100;

    /// <summary>All layouts that a floor of this place can have. Empty when they can't be read.</summary>
    public static IReadOnlyList<DeepDungeonLayout> Read(uint territory)
    {
        try
        {
            var place = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.Bg.ExtractText() ?? "";
            var folder = place.LastIndexOf('/');
            if (folder < 0 || Svc.Data.GetFile<LgbFile>($"bg/{place[..folder]}/planmap.lgb") is not { } file)
                return [];
            return [.. file.Layers.Select(ReadLayer).Where(x => x.Count > 0).Select(x => new DeepDungeonLayout(x))];
        }
        catch (Exception e)
        {
            // A game update may change these files.
            Svc.Log.Error(e, "The rooms of the deep dungeon can't be read");
            return [];
        }
    }

    private static Dictionary<int, DeepDungeonBox> ReadLayer(LayerCommon.Layer layer)
    {
        var rooms = new Dictionary<int, DeepDungeonBox>();
        foreach (var thing in layer.InstanceObjects)
        {
            if (thing.AssetType != LayerEntryType.EventRange || thing.Object is not LayerCommon.EventRangeInstanceObject area)
                continue;
            var room = area.ParentData.Priority - FirstRoom;
            if (room is < 0 or >= DeepDungeonMap.Size)
                continue;
            var (at, reach) = (thing.Transform.Translation, thing.Transform.Scale);
            var box = new DeepDungeonBox(new Vector3(at.X, at.Y, at.Z), new Vector3(reach.X, reach.Y, reach.Z));
            // The smaller ones are the ways between the rooms.
            if (!rooms.TryGetValue(room, out var known) || box.Reach.X * box.Reach.Z > known.Reach.X * known.Reach.Z)
                rooms[room] = box;
        }

        return rooms;
    }
}
