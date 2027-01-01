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

    public bool IsBossBack { get; set; }

    public int Attackers { get; set; }

    public bool IsReady { get; set; } = true;

    public bool IsDead { get; set; }

    public int Enemies { get; set; }

    public int Coffers { get; set; }

    public WalkState? Walks { get; set; }

    public bool IsSearching { get; set; }

    public bool IsMapGrowing { get; set; }

    public bool HasUsed { get; set; } = true;

    public uint? LastUsed { get; private set; }

    public Vector3? EngagedAround { get; private set; }

    /// <summary>Places without a way, by their first coordinate.</summary>
    public HashSet<float> Unreachable { get; } = [];

    /// <summary>How far from them the character can get.</summary>
    public float ReachableFrom { get; set; } = float.MaxValue;

    public Action<FakeWorld>? OnInteract { get; set; }

    public float Health { get; set; } = 1;

    public int Route { get; set; }

    public Dictionary<uint, float> Friends { get; } = [];

    public HashSet<ulong> Walls { get; } = [];

    public List<int> Objectives { get; } = [];

    public Dictionary<uint, uint> Actions { get; } = [];

    public bool Votes { get; set; }

    public float HealthOf(uint baseId, int count) => this.Friends.GetValueOrDefault(baseId, 1);

    public bool IsBlocked(string type, ulong id) => type == "CollisionBox" && this.Walls.Contains(id);

    public int? Objective(int index) => index < this.Objectives.Count ? this.Objectives[index] : null;

    public uint ActionStatus(string type, uint id) => this.Actions.GetValueOrDefault(id);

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
        if (this.Unreachable.Contains(point.X) && within < this.ReachableFrom)
            return WalkState.Failed;
        this.Position = point;
        return WalkState.Arrived;
    }

    public void StopWalking() => this.Write("stop");

    public bool Interact(IReadOnlyList<uint> baseIds)
    {
        if (!baseIds.Any(x => this.Find(x) is { IsTargetable: true }))
            return false;
        this.LastUsed = this.HasUsed ? baseIds.First(x => this.Find(x) is { IsTargetable: true }) : null;
        this.Write("use " + string.Join(",", baseIds));
        this.OnInteract?.Invoke(this);
        return true;
    }

    public void RebuildMap() => this.Write("rebuild");

    /// <summary>Coffers that need a longer way than the path has.</summary>
    public int CoffersFarOff { get; set; }

    public bool OpenCoffer(float radius, bool beside = false)
    {
        if (this.InCombat)
            this.Write("coffer in a fight");
        if (this.Coffers == 0 || beside && this.Coffers <= this.CoffersFarOff)
            return false;
        this.Coffers--;
        this.Write("coffer");
        return true;
    }

    public bool Engage(float radius, Vector3? around = null)
    {
        this.EngagedAround = around;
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

    public void AdvanceTalk()
    {
        if (this.Windows.Remove("Talk"))
            this.Write("talk");
    }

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

    public bool AnswerReward(bool accept)
    {
        if (!this.Windows.Remove("JournalResult"))
            return false;
        this.Write($"reward {accept}");
        return true;
    }

    public WalkState WalkStraight(Vector3 point)
    {
        this.Write($"straight {point.X}");
        if (this.Walks is null && this.Unreachable.Contains(point.X))
            return WalkState.Failed;
        return this.Walks ?? WalkState.Arrived;
    }

    public void UseAction(string type, uint id) => this.Write($"action {type} {id}");

    public void Face(Vector3 point) => this.Write($"face {point.X}");

    public bool Vote(int option)
    {
        if (!this.Votes)
            return false;
        this.Votes = false;
        this.Write($"vote {option}");
        return true;
    }

    public void SetBlueSpell(int number, bool on) => this.Write($"spell {number} {on}");

    public void SetBossModule(string name, bool on) => this.Write($"module {name} {on}");

    public void MarkNext(string sign) => this.Write($"mark {sign}");

    public void Shoot(bool on) => this.Write($"shoot {on}");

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
