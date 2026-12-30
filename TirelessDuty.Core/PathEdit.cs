namespace TirelessDuty.Core;

/// <summary>Changes a path step by step. Jumps go on leading to the step they led to before.</summary>
public sealed class PathEdit(DutyPath path)
{
    private readonly List<PathStep> steps = [.. path.Steps];

    public IReadOnlyList<PathStep> Steps => this.steps;

    public string Name { get; set; } = path.Name;

    public uint TerritoryId => path.TerritoryId;

    public bool IsChanged { get; private set; }

    public void Insert(int at, PathStep step)
    {
        at = Math.Clamp(at, 0, this.steps.Count);
        this.Arrange([.. Enumerable.Range(0, at), -1, .. Enumerable.Range(at, this.steps.Count - at)], step);
    }

    public void Remove(int at)
    {
        if (at >= 0 && at < this.steps.Count)
            this.Arrange([.. Enumerable.Range(0, this.steps.Count).Where(x => x != at)]);
    }

    public void Move(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= this.steps.Count || to >= this.steps.Count)
            return;
        var order = Enumerable.Range(0, this.steps.Count).ToList();
        order.RemoveAt(from);
        order.Insert(to, from);
        this.Arrange(order);
    }

    public void Replace(int at, PathStep step)
    {
        if (at < 0 || at >= this.steps.Count || this.steps[at] == step)
            return;
        this.steps[at] = step;
        this.IsChanged = true;
    }

    public void Rename(string name)
    {
        this.IsChanged |= name != this.Name;
        this.Name = name;
    }

    public DutyPath Finish() => new(path.TerritoryId, this.Name.Trim(), [.. this.steps]);

    public void Saved() => this.IsChanged = false;

    /// <param name="order">The old places in their new order, with -1 for the added step.</param>
    private void Arrange(List<int> order, PathStep? added = null)
    {
        var old = this.steps.ToList();
        this.steps.Clear();
        for (var i = 0; i < order.Count; i++)
        {
            var step = order[i] < 0 ? added! : old[order[i]];
            this.steps.Add(order[i] >= 0 && step.Kind == StepKind.GoToStep ? Lead(step, order[i], i) : step);
        }

        this.IsChanged = true;

        PathStep Lead(PathStep jump, int before, int now)
        {
            if (jump.Arg(0) is not { } text || !int.TryParse(text, out var number))
                return jump;
            var isRelative = text[0] is '+' or '-';
            var goal = Math.Clamp(isRelative ? before + number : number, 0, old.Count);
            // Where the goal is gone, the step after it takes its place.
            var place = -1;
            for (; goal < old.Count && (place = order.IndexOf(goal)) < 0; goal++)
            {
            }

            if (place < 0)
                place = order.Count;
            var led = isRelative ? (place - now).ToString("+0;-0;+0", System.Globalization.CultureInfo.InvariantCulture) : place.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return led == text ? jump : jump with { Args = [led, .. jump.Args.Skip(1)] };
        }
    }
}
