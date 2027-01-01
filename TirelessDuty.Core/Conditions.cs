using System.Numerics;
using System.Text.Json.Serialization;

namespace TirelessDuty.Core;

/// <summary>What a path may ask about the game.</summary>
public interface IPathWorld
{
    Vector3 Position { get; }

    uint JobId { get; }

    bool InCombat { get; }

    /// <summary>One of the enemies in the current fight is a boss.</summary>
    bool InBossFight { get; }

    /// <summary>The boss of the last fight is still there and has left the fight.</summary>
    bool IsBossBack { get; }

    /// <summary>How many enemies are in the fight.</summary>
    int Attackers { get; }

    bool IsDead { get; }

    /// <summary>The character can act: no loading screen, cutscene, cast or dialogue.</summary>
    bool IsReady { get; }

    /// <summary>A character condition by the name the game library gives it.</summary>
    bool HasFlag(string name);

    int CountItem(uint itemId);

    bool IsWindowOpen(string name);

    int EnemiesWithin(float radius);

    /// <summary>The closest object with this base id, or null.</summary>
    WorldObject? Find(uint baseId);

    /// <summary>The own health from 0 to 1.</summary>
    float Health { get; }

    /// <summary>The way that was picked in a variant dungeon, or 0.</summary>
    int Route { get; }

    /// <summary>The lowest health among the closest ones with this base id, from 0 to 1. 1 when there are none.</summary>
    float HealthOf(uint baseId, int count);

    /// <summary>Whether something blocks the way, such as a closed door.</summary>
    /// <param name="type">What the game library calls that kind of thing.</param>
    bool IsBlocked(string type, ulong id);

    /// <summary>How far an objective of the duty is, or null when there is none.</summary>
    int? Objective(int index);

    /// <summary>The game's code for why an action can't be used. Zero when it can.</summary>
    uint ActionStatus(string type, uint id);
}

public readonly record struct WorldObject(Vector3 Position, bool IsTargetable, int EventState, uint MarkerIcon);

public enum Comparison
{
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
}

public static class Comparisons
{
    public static Comparison? Parse(string? text) => text?.Trim() switch
    {
        "==" or "=" => Comparison.Equal,
        "!=" => Comparison.NotEqual,
        "<" => Comparison.Less,
        "<=" => Comparison.LessOrEqual,
        ">" => Comparison.Greater,
        ">=" => Comparison.GreaterOrEqual,
        _ => null,
    };

    public static bool Holds(this Comparison comparison, float left, float right) => comparison switch
    {
        Comparison.Equal => left == right,
        Comparison.NotEqual => left != right,
        Comparison.Less => left < right,
        Comparison.LessOrEqual => left <= right,
        Comparison.Greater => left > right,
        Comparison.GreaterOrEqual => left >= right,
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };
}

/// <summary>Something that is true or false at a moment in a duty.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "is")]
[JsonDerivedType(typeof(CombatCondition), "combat")]
[JsonDerivedType(typeof(ReadyCondition), "ready")]
[JsonDerivedType(typeof(FlagCondition), "flag")]
[JsonDerivedType(typeof(JobCondition), "job")]
[JsonDerivedType(typeof(ItemCondition), "item")]
[JsonDerivedType(typeof(WindowCondition), "window")]
[JsonDerivedType(typeof(EnemiesCondition), "enemies")]
[JsonDerivedType(typeof(ObjectCondition), "object")]
[JsonDerivedType(typeof(SpawnedCondition), "spawned")]
[JsonDerivedType(typeof(DistanceCondition), "distance")]
[JsonDerivedType(typeof(RouteCondition), "route")]
[JsonDerivedType(typeof(BlockedCondition), "blocked")]
[JsonDerivedType(typeof(ObjectiveCondition), "objective")]
[JsonDerivedType(typeof(ActionCondition), "action")]
[JsonDerivedType(typeof(NotCondition), "not")]
[JsonDerivedType(typeof(AllCondition), "all")]
[JsonDerivedType(typeof(AnyCondition), "any")]
public abstract record Condition
{
    public abstract bool Holds(IPathWorld world);

    /// <summary>Joins conditions that all have to hold. Null when there are none.</summary>
    public static Condition? All(IReadOnlyList<Condition> parts) => parts.Count switch
    {
        0 => null,
        1 => parts[0],
        _ => new AllCondition(parts),
    };
}

public sealed record CombatCondition : Condition
{
    public override bool Holds(IPathWorld world) => world.InCombat;
}

public sealed record ReadyCondition : Condition
{
    public override bool Holds(IPathWorld world) => world.IsReady;
}

public sealed record FlagCondition(string Name) : Condition
{
    public override bool Holds(IPathWorld world) => world.HasFlag(this.Name);
}

public sealed record JobCondition(string Jobs) : Condition
{
    public override bool Holds(IPathWorld world) => JobGroups.Contains(this.Jobs, world.JobId);
}

public sealed record ItemCondition(uint ItemId, Comparison Comparison, int Count) : Condition
{
    public override bool Holds(IPathWorld world) => this.Comparison.Holds(world.CountItem(this.ItemId), this.Count);
}

public sealed record WindowCondition(string Name) : Condition
{
    public override bool Holds(IPathWorld world) => world.IsWindowOpen(this.Name);
}

public sealed record EnemiesCondition(float Radius) : Condition
{
    public override bool Holds(IPathWorld world) => world.EnemiesWithin(this.Radius) > 0;
}

public enum ObjectProperty
{
    EventState,
    IsTargetable,
    MarkerIcon,
}

/// <summary>Never holds while the object isn't there.</summary>
public sealed record ObjectCondition(uint BaseId, ObjectProperty Property, uint Value) : Condition
{
    public override bool Holds(IPathWorld world) => world.Find(this.BaseId) is { } found && this.Property switch
    {
        ObjectProperty.EventState => found.EventState == this.Value,
        ObjectProperty.IsTargetable => found.IsTargetable == (this.Value != 0),
        ObjectProperty.MarkerIcon => found.MarkerIcon == this.Value,
        _ => false,
    };
}

public sealed record SpawnedCondition(uint BaseId) : Condition
{
    public override bool Holds(IPathWorld world) => world.Find(this.BaseId) is not null;
}

/// <summary>A place: a fixed point, an object, or the player when both are missing.</summary>
public sealed record Place(Vector3? Point = null, uint? BaseId = null)
{
    public Vector3? Resolve(IPathWorld world) =>
        this.Point ?? (this.BaseId is { } id ? world.Find(id)?.Position : world.Position);
}

public sealed record DistanceCondition(Place From, Place To, Comparison Comparison, float Distance) : Condition
{
    public override bool Holds(IPathWorld world) =>
        this.From.Resolve(world) is { } from && this.To.Resolve(world) is { } to &&
        this.Comparison.Holds(Vector3.Distance(from, to), this.Distance);
}

public sealed record RouteCondition(IReadOnlyList<int> Routes) : Condition
{
    public override bool Holds(IPathWorld world) => this.Routes.Contains(world.Route);
}

public sealed record BlockedCondition(string Type, ulong Id) : Condition
{
    public override bool Holds(IPathWorld world) => world.IsBlocked(this.Type, this.Id);
}

/// <summary>Never holds while there is no such objective.</summary>
public sealed record ObjectiveCondition(int Index, Comparison Comparison, int Count) : Condition
{
    public override bool Holds(IPathWorld world) => world.Objective(this.Index) is { } count && this.Comparison.Holds(count, this.Count);
}

public sealed record ActionCondition(string Type, uint Id, uint Status) : Condition
{
    public override bool Holds(IPathWorld world) => world.ActionStatus(this.Type, this.Id) == this.Status;
}

public sealed record NotCondition(Condition Inner) : Condition
{
    public override bool Holds(IPathWorld world) => !this.Inner.Holds(world);
}

public sealed record AllCondition(IReadOnlyList<Condition> Parts) : Condition
{
    public override bool Holds(IPathWorld world) => this.Parts.All(x => x.Holds(world));
}

public sealed record AnyCondition(IReadOnlyList<Condition> Parts) : Condition
{
    public override bool Holds(IPathWorld world) => this.Parts.Any(x => x.Holds(world));
}
