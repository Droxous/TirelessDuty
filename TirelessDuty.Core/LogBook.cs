namespace TirelessDuty.Core;

public sealed record LogLine(DateTime Time, string Text, bool IsProblem)
{
    public override string ToString() => $"{this.Time:yyyy-MM-dd HH:mm:ss} {(this.IsProblem ? "! " : "")}{this.Text}";
}

/// <summary>What happened since the plugin was started, the latest last.</summary>
public sealed class LogBook
{
    private const int Most = 2000;

    private readonly List<LogLine> lines = [];

    public IReadOnlyList<LogLine> Lines => this.lines;

    /// <summary>Goes up with every line, also once old ones are left out.</summary>
    public int Written { get; private set; }

    public void Add(DateTime time, string text, bool isProblem = false)
    {
        if (this.lines.Count == Most)
            this.lines.RemoveAt(0);
        this.lines.Add(new LogLine(time, text, isProblem));
        this.Written++;
    }

    public void Clear()
    {
        this.lines.Clear();
        this.Written++;
    }

    public List<LogLine> Find(string search, bool onlyProblems) =>
        [.. this.lines.Where(x => (x.IsProblem || !onlyProblems) && x.Text.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))];
}
