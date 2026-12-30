namespace TirelessDuty.Core;

/// <summary>One duty that is over.</summary>
public sealed record RunRecord
{
    public DateTime At { get; init; }

    public int Seconds { get; init; }

    public uint Duty { get; init; }

    public string Name { get; init; } = "";

    public EntryMode Mode { get; init; }

    public uint Job { get; init; }

    public int Level { get; init; }

    public int ItemLevel { get; init; }

    public int Deaths { get; init; }

    public bool Success { get; init; }

    public string Character { get; init; } = "";
}

/// <summary>What to look at. Empty values take everything.</summary>
public sealed record RunFilter
{
    public string Name { get; init; } = "";

    public uint Job { get; init; }

    public string Character { get; init; } = "";

    public DateTime Since { get; init; }

    public bool Matches(RunRecord run) =>
        run.Name.Contains(this.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
        (this.Job == 0 || run.Job == this.Job) &&
        (this.Character.Length == 0 || run.Character == this.Character) &&
        run.At >= this.Since;
}

public sealed record RunTotals(int Runs, int Done, int Deaths, TimeSpan Time, TimeSpan Average, TimeSpan Fastest)
{
    /// <summary>Only finished duties count for the times, except for the total.</summary>
    public static RunTotals Of(IReadOnlyCollection<RunRecord> runs)
    {
        var done = runs.Where(x => x.Success).ToList();
        return new RunTotals(runs.Count, done.Count, runs.Sum(x => x.Deaths), TimeSpan.FromSeconds(runs.Sum(x => (long)x.Seconds)),
            done.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(done.Average(x => x.Seconds)),
            done.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(done.Min(x => x.Seconds)));
    }
}

/// <summary>All duties so far, in a file with a line for each. A line that can't be read is left out and stays in the file.</summary>
public sealed class RunHistory(string file)
{
    private readonly List<RunRecord> runs = Read(file);

    /// <summary>The latest last.</summary>
    public IReadOnlyList<RunRecord> Runs => this.runs;

    /// <exception cref="IOException">It counts, but isn't saved.</exception>
    public void Add(RunRecord run)
    {
        this.runs.Add(run);
        File.AppendAllText(file, System.Text.Json.JsonSerializer.Serialize(run) + "\n");
    }

    public void Clear()
    {
        File.Delete(file);
        this.runs.Clear();
    }

    private static List<RunRecord> Read(string file)
    {
        var runs = new List<RunRecord>();
        if (!File.Exists(file))
            return runs;
        foreach (var line in File.ReadLines(file))
        {
            try
            {
                if (line.Length > 0 && System.Text.Json.JsonSerializer.Deserialize<RunRecord>(line) is { } run)
                    runs.Add(run);
            }
            catch (System.Text.Json.JsonException)
            {
                // Cut off when the game closed.
            }
        }

        return runs;
    }
}
