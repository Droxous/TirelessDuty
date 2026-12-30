using System.Numerics;

namespace TirelessDuty.Core;

/// <summary>What the game's map shows of a room. The first four are its open sides.</summary>
[Flags]
public enum DeepDungeonRoom : ushort
{
    None = 0,
    North = 1,
    South = 2,
    West = 4,
    East = 8,
    Return = 0x10,
    Passage = 0x20,
    Home = 0x40,
    Revealed = 0x80,
}

/// <summary>The map of a floor: five rows of five rooms, from the northwest to the southeast.</summary>
public sealed class DeepDungeonMap(IReadOnlyList<DeepDungeonRoom> rooms)
{
    public const int Width = 5;
    public const int Size = Width * Width;

    private static readonly (DeepDungeonRoom Side, DeepDungeonRoom Opposite, int X, int Y)[] Sides =
    [
        (DeepDungeonRoom.North, DeepDungeonRoom.South, 0, -1), (DeepDungeonRoom.South, DeepDungeonRoom.North, 0, 1),
        (DeepDungeonRoom.West, DeepDungeonRoom.East, -1, 0), (DeepDungeonRoom.East, DeepDungeonRoom.West, 1, 0),
    ];

    public bool Has(int room, DeepDungeonRoom what) => this[room].HasFlag(what);

    public bool Any(DeepDungeonRoom what) => rooms.Any(x => x.HasFlag(what));

    public int Count(DeepDungeonRoom what) => rooms.Count(x => x.HasFlag(what));

    private DeepDungeonRoom this[int room] => room >= 0 && room < rooms.Count ? rooms[room] : DeepDungeonRoom.None;

    /// <summary>The rooms next to this one with an open way. A room that isn't known yet may only be known to its neighbor.</summary>
    public IEnumerable<int> Next(int room)
    {
        if (room is < 0 or >= Size)
            yield break;
        foreach (var (side, opposite, x, y) in Sides)
        {
            var (column, row) = ((room % Width) + x, (room / Width) + y);
            if (column is < 0 or >= Width || row is < 0 or >= Width)
                continue;
            var other = (row * Width) + column;
            if (this.Has(room, side) || this.Has(other, opposite))
                yield return other;
        }
    }

    /// <summary>The rooms on the shortest way to the closest one that fits, without the first. Empty when there is none.</summary>
    /// <param name="blocked">Rooms that can't be entered.</param>
    public IReadOnlyList<int> WayTo(int from, Func<int, bool> fits, IReadOnlySet<int>? blocked = null)
    {
        var cameFrom = new Dictionary<int, int> { [from] = from };
        var open = new Queue<int>([from]);
        while (open.TryDequeue(out var room))
        {
            if (room != from && fits(room))
            {
                var way = new List<int>();
                for (; room != from; room = cameFrom[room])
                    way.Add(room);
                way.Reverse();
                return way;
            }

            foreach (var next in this.Next(room))
            {
                if (blocked?.Contains(next) != true && cameFrom.TryAdd(next, room))
                    open.Enqueue(next);
            }
        }

        return [];
    }
}

/// <summary>Where a room is. The rooms aren't turned.</summary>
/// <param name="Reach">From the center to the sides.</param>
public readonly record struct DeepDungeonBox(Vector3 Center, Vector3 Reach)
{
    /// <summary>On the ground, from the closest side. Zero inside.</summary>
    public float DistanceTo(Vector3 point)
    {
        var x = Math.Max(Math.Abs(point.X - this.Center.X) - this.Reach.X, 0);
        var z = Math.Max(Math.Abs(point.Z - this.Center.Z) - this.Reach.Z, 0);
        return MathF.Sqrt((x * x) + (z * z));
    }

    /// <summary>Places to walk to, one after the other when something stands in the way: the middle first, then halfway to the corners.</summary>
    public Vector3 Spot(int attempt, float height)
    {
        var (x, z) = (attempt % 5) switch
        {
            0 => (0f, 0f),
            1 => (0.5f, 0.5f),
            2 => (-0.5f, 0.5f),
            3 => (0.5f, -0.5f),
            _ => (-0.5f, -0.5f),
        };
        return new Vector3(this.Center.X + (x * this.Reach.X), height, this.Center.Z + (z * this.Reach.Z));
    }
}

/// <summary>Where the rooms of a floor are. The same place has several of these, and a floor uses one of them.</summary>
public sealed class DeepDungeonLayout(IReadOnlyDictionary<int, DeepDungeonBox> boxes)
{
    /// <summary>Someone between two rooms is still this close to the one the game counts them to.</summary>
    private const float Doorway = 40;

    public DeepDungeonBox? this[int room] => boxes.TryGetValue(room, out var box) ? box : null;

    /// <summary>The layout in which the character is where the game says. Null when none fits.</summary>
    public static DeepDungeonLayout? Find(IEnumerable<DeepDungeonLayout> layouts, int room, Vector3 position) => layouts
        .Select(x => (Layout: x, Distance: x[room]?.DistanceTo(position) ?? float.MaxValue))
        .Where(x => x.Distance <= Doorway).OrderBy(x => x.Distance).FirstOrDefault().Layout;

    /// <summary>The room at a place, or the closest one. -1 when there is none around.</summary>
    public int RoomAt(Vector3 position)
    {
        var (room, distance) = boxes.Select(x => (x.Key, Distance: x.Value.DistanceTo(position))).OrderBy(x => x.Distance).FirstOrDefault((-1, float.MaxValue));
        return distance <= Doorway ? room : -1;
    }
}
