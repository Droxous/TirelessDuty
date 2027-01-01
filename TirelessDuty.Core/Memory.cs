using System.Text.Json;

namespace TirelessDuty.Core;

/// <summary>Another way to get past a step that can't be reached.</summary>
public enum Detour
{
    None,

    /// <summary>Close to it is good enough.</summary>
    Near,

    /// <summary>Straight on to the next step.</summary>
    Skip,

    /// <summary>Done from where the character stands.</summary>
    Here,
}

/// <summary>What happened at one step of a path.</summary>
public sealed class StepNote
{
    public int Stuck { get; set; }

    public int Deaths { get; set; }

    /// <summary>What got past it the last time.</summary>
    public Detour Works { get; set; }
}

/// <summary>What was learned about one path.</summary>
public sealed class PathNotes
{
    /// <summary>After as many defeats at the same place it is worth being careful there.</summary>
    private const int Dangerous = 2;

    /// <summary>Another path is better after as many runs in a row that got nowhere.</summary>
    private const int Hopeless = 2;

    public Dictionary<string, StepNote> Steps { get; set; } = [];

    /// <summary>Runs in a row that ended because there was no way on.</summary>
    public int Failures { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsHopeless => this.Failures >= Hopeless;

    /// <summary>Whether the way itself is dangerous, and not just a boss.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDangerous => this.Steps.Any(x => x.Value.Deaths >= Dangerous && !x.Key.Contains(nameof(StepKind.Boss)));

    public StepNote? Find(DutyPath path, int index) => this.Steps.GetValueOrDefault(Key(path, index));

    public bool IsDangerousAt(DutyPath path, int index) => this.Find(path, index) is { Deaths: >= Dangerous };

    public void Stuck(DutyPath path, int index) => this.Note(path, index).Stuck++;

    public void Died(DutyPath path, int index) => this.Note(path, index).Deaths++;

    public void Worked(DutyPath path, int index, Detour detour) => this.Note(path, index).Works = detour;

    /// <summary>A run is over that went along this path.</summary>
    /// <param name="gotThrough">False when there was no way on.</param>
    public void Finish(bool gotThrough)
    {
        this.Failures = gotThrough ? 0 : this.Failures + 1;
        if (!gotThrough)
            return;
        // What went well once isn't that dangerous anymore.
        foreach (var note in this.Steps.Values.Where(x => x.Deaths > 0))
            note.Deaths--;
        foreach (var key in this.Steps.Where(x => x.Value is { Deaths: 0, Works: Detour.None }).Select(x => x.Key).ToList())
            this.Steps.Remove(key);
    }

    private StepNote Note(DutyPath path, int index)
    {
        var key = Key(path, index);
        return this.Steps.TryGetValue(key, out var note) ? note : this.Steps[key] = new StepNote();
    }

    /// <summary>With the place, so that nothing is mixed up once the path was changed.</summary>
    private static string Key(DutyPath path, int index)
    {
        if (index < 0 || index >= path.Steps.Count)
            return "end";
        var step = path.Steps[index];
        return FormattableString.Invariant($"{index} {step.Kind} {step.At?.X:0} {step.At?.Y:0} {step.At?.Z:0}");
    }
}

/// <summary>What to do differently after a defeat.</summary>
[Flags]
public enum Care
{
    None = 0,

    /// <summary>Waits until the strong actions are ready again.</summary>
    WaitForActions = 1,
    Eat = 2,
    WearBetterGear = 4,
    SmallPulls = 8,
}

/// <summary>An enemy that won.</summary>
public sealed class EnemyNote
{
    private const int Serious = 2;

    public string Name { get; set; } = "";

    /// <summary>Since the duty was finished the last time.</summary>
    public int Defeats { get; set; }

    public int Total { get; set; }

    public DateTime Last { get; set; }

    /// <summary>What went wrong, when Tireless Boss could tell.</summary>
    public string Reason { get; set; } = "";

    public static Care CareAfter(int defeats) =>
        defeats <= 0 ? Care.None :
        defeats < Serious ? Care.WaitForActions :
        Care.WaitForActions | Care.Eat | Care.WearBetterGear | Care.SmallPulls;
}

/// <summary>What was learned from runs before. Kept in a file.</summary>
public sealed class Memory
{
    public Dictionary<string, PathNotes> Paths { get; set; } = [];

    /// <summary>By duty and enemy.</summary>
    public Dictionary<uint, Dictionary<uint, EnemyNote>> Enemies { get; set; } = [];

    /// <summary>What was found in each duty: the items, and how often.</summary>
    public Dictionary<uint, Dictionary<uint, int>> Drops { get; set; } = [];

    public PathNotes PathNotes(string id) => this.Paths.TryGetValue(id, out var notes) ? notes : this.Paths[id] = new PathNotes();

    public void Defeated(uint duty, uint enemy, string name, string reason, DateTime now)
    {
        if (!this.Enemies.TryGetValue(duty, out var enemies))
            this.Enemies[duty] = enemies = [];
        if (!enemies.TryGetValue(enemy, out var note))
            enemies[enemy] = note = new EnemyNote();
        note.Name = name;
        note.Defeats++;
        note.Total++;
        note.Last = now;
        if (reason.Length > 0)
            note.Reason = reason;
    }

    /// <summary>Nobody is afraid of an enemy anymore once the duty is done.</summary>
    public void Won(uint duty)
    {
        foreach (var note in this.Enemies.GetValueOrDefault(duty)?.Values.AsEnumerable() ?? [])
            note.Defeats = 0;
    }

    public Care CareIn(uint duty) => EnemyNote.CareAfter(this.Enemies.GetValueOrDefault(duty)?.Values.Select(x => x.Defeats).DefaultIfEmpty(0).Max() ?? 0);

    public void Found(uint duty, uint item, int count)
    {
        if (!this.Drops.TryGetValue(duty, out var drops))
            this.Drops[duty] = drops = [];
        drops[item] = drops.GetValueOrDefault(item) + count;
    }

    /// <summary>The duties an item was found in before, the best one first.</summary>
    public List<uint> SourcesOf(uint item) =>
        [.. this.Drops.Where(x => x.Value.ContainsKey(item)).OrderByDescending(x => x.Value[item]).Select(x => x.Key)];

    /// <summary>A file that can't be read is as good as none.</summary>
    public static Memory Read(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<Memory>(File.ReadAllText(file)) ?? new Memory() : new Memory();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Memory();
        }
    }

    /// <exception cref="IOException">It counts, but isn't saved.</exception>
    public void Write(string file)
    {
        // A game that closes in the middle of it leaves the old one.
        var next = file + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(this));
        File.Move(next, file, true);
    }
}
