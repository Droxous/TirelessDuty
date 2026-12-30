using System.Numerics;

namespace TirelessDuty.Core.Tests;

/// <summary>A game that does what it is told, and writes it down.</summary>
internal sealed class FakeWorld : IPathWorld, IPathActions
{
    public DateTime Now { get; private set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public List<string> Log { get; } = [];

    public Dictionary<uint, WorldObject> Objects { get; } = [];

    public HashSet<string> Flags { get; } = [];

    public HashSet<string> Windows { get; } = [];

    public Dictionary<uint, int> Items { get; } = [];

    public Vector3 Position { get; set; }

    public uint JobId { get; set; } = 19;

    public bool InCombat { get; set; }

    public bool InBossFight { get; set; }

    public bool IsReady { get; set; } = true;

    public bool IsDead { get; set; }

    public int Enemies { get; set; }

    public int Coffers { get; set; }

    public WalkState? Walks { get; set; }

    public Action<FakeWorld>? OnInteract { get; set; }

    public bool HasFlag(string name) => this.Flags.Contains(name);

    public int CountItem(uint itemId) => this.Items.GetValueOrDefault(itemId);

    public bool IsWindowOpen(string name) => this.Windows.Contains(name);

    public int EnemiesWithin(float radius) => this.Enemies;

    public WorldObject? Find(uint baseId) => this.Objects.TryGetValue(baseId, out var found) ? found : null;

    public WalkState WalkTo(Vector3 point, float within)
    {
        this.Write($"walk {point.X}");
        if (this.Walks is { } state)
            return state;
        this.Position = point;
        return WalkState.Arrived;
    }

    public void StopWalking() => this.Write("stop");

    public bool Interact(IReadOnlyList<uint> baseIds)
    {
        if (!baseIds.Any(x => this.Find(x) is { IsTargetable: true }))
            return false;
        this.Write("use " + string.Join(",", baseIds));
        this.OnInteract?.Invoke(this);
        return true;
    }

    public bool OpenCoffer()
    {
        if (this.Coffers == 0)
            return false;
        this.Coffers--;
        this.Write("coffer");
        return true;
    }

    public bool Engage(float radius)
    {
        if (this.Enemies == 0)
            return false;
        this.Write("engage");
        return true;
    }

    public void Target(uint baseId) => this.Write($"target {baseId}");

    public void SetRotation(bool on) => this.Write($"rotation {on}");

    public void SetDodging(bool on) => this.Write($"dodging {on}");

    public void WalkForward(bool on) => this.Write($"forward {on}");

    public void Jump() => this.Write("jump");

    public void SendCommand(string command) => this.Write(command);

    public bool AnswerYesNo(bool yes)
    {
        if (!this.Windows.Remove("SelectYesno"))
            return false;
        this.Write($"answer {yes}");
        return true;
    }

    public bool PickOption(int index)
    {
        this.Write($"pick {index}");
        return true;
    }

    /// <summary>Lets time pass in steps of 100 ms.</summary>
    public RunnerState Play(PathRunner runner, double seconds, bool mayWalk = true)
    {
        var state = RunnerState.Running;
        for (var end = this.Now.AddSeconds(seconds); this.Now < end && state == RunnerState.Running;)
        {
            this.Now = this.Now.AddMilliseconds(100);
            state = runner.Update(this.Now, this, this, mayWalk);
        }

        return state;
    }

    private void Write(string line)
    {
        // What goes on for a while is written down once.
        if (this.Log.Count == 0 || this.Log[^1] != line)
            this.Log.Add(line);
    }
}
