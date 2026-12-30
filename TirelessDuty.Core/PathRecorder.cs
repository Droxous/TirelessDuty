using System.Globalization;
using System.Numerics;

namespace TirelessDuty.Core;

public readonly record struct Moment(Vector3 Position, bool InCombat, bool InBossFight, bool IsReady, bool IsDead)
{
    /// <summary>The object that is being used right now, or 0.</summary>
    public uint UsedObject { get; init; }

    public bool IsCoffer { get; init; }
}

/// <summary>Writes down the way through a duty while someone walks it.</summary>
public sealed class PathRecorder(uint territoryId, string name)
{
    /// <summary>The navigation finds the way between two points, so they don't have to be close.</summary>
    private const float Spacing = 12;
    private const float Reached = 8;

    /// <summary>Farther than anyone walks between two looks.</summary>
    private const float Teleported = 30;

    private readonly List<PathStep> steps = [];
    private Vector3? marked;
    private Vector3? seen;
    private uint used;
    private bool inBossFight;
    private bool died;

    public int Count => this.steps.Count;

    public int Bosses => this.steps.Count(x => x.Kind == StepKind.Boss);

    public IReadOnlyList<PathStep> Steps => this.steps;

    public void Observe(Moment now)
    {
        if (now.IsDead)
        {
            this.died = true;
            return;
        }

        if (now.UsedObject != 0 && now.UsedObject != this.used)
        {
            this.used = now.UsedObject;
            this.Add(new PathStep(now.IsCoffer ? StepKind.Treasure : StepKind.Interact)
            {
                At = now.Position,
                Args = now.IsCoffer ? [] : [now.UsedObject.ToString(CultureInfo.InvariantCulture)],
                Scope = now.IsCoffer ? StepScope.Loot : StepScope.Always,
            });
        }

        if (!now.IsReady)
            return;

        if (now.InBossFight && !this.inBossFight)
            this.Add(new PathStep(StepKind.Boss) { At = this.seen ?? now.Position });
        this.inBossFight = now.InBossFight;
        if (now.InCombat)
            return;

        // The way back after a defeat is known already.
        if (this.died)
        {
            if (this.marked is { } last && Vector3.Distance(last, now.Position) > Reached)
                return;
            this.died = false;
        }

        if (this.seen is { } before && Vector3.Distance(before, now.Position) > Teleported)
            this.marked = null;
        this.seen = now.Position;
        this.used = now.UsedObject;
        if (this.marked is { } mark && Vector3.Distance(mark, now.Position) < Spacing)
            return;
        this.Add(new PathStep(StepKind.Move) { At = now.Position });
    }

    public void AddHere(StepKind kind, Vector3 position, params string[] args) => this.Add(new PathStep(kind) { At = position, Args = args });

    public void Undo()
    {
        if (this.steps.Count == 0)
            return;
        this.steps.RemoveAt(this.steps.Count - 1);
        this.marked = this.steps.LastOrDefault(x => x.At is not null)?.At;
    }

    public DutyPath Finish() => new(territoryId, name, [.. this.steps]);

    private void Add(PathStep step)
    {
        this.steps.Add(step);
        this.marked = step.At;
    }
}
