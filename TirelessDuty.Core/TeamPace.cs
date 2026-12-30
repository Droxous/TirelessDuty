namespace TirelessDuty.Core;

/// <summary>Decides when the next step of a path begins, when several characters go through it together.</summary>
public interface IPathPace
{
    /// <summary>Asked before a step. Returns the step to do instead of it or the same one, or null to wait.</summary>
    int? Start(int step);

    /// <summary>Asked at the end of the path. Returns whether there is something new to do after all.</summary>
    bool HasMore();
}

/// <summary>What the leader knows about one of the others.</summary>
public sealed record Teammate(string Name)
{
    /// <summary>Whether this one goes through the path right now. Nobody waits for the others.</summary>
    public bool IsPlaying { get; init; }

    public bool IsDead { get; init; }

    /// <summary>The last announcement that is done.</summary>
    public int Done { get; init; }
}

/// <summary>Goes on once everyone has done the last step, and tells them what is next.</summary>
/// <param name="last">The number of the last announcement of the duty before, since they go on counting.</param>
/// <param name="announce">Gets the number of the announcement and the step.</param>
public sealed class LeaderPace(int last, Func<IEnumerable<Teammate>> members, Action<int, int> announce) : IPathPace
{
    public int Sequence { get; private set; } = last;

    public int? Start(int step)
    {
        if (members().Any(x => x is { IsPlaying: true, IsDead: false } && x.Done < this.Sequence))
            return null;
        announce(++this.Sequence, step);
        return step;
    }

    public bool HasMore() => false;
}

/// <summary>Does what the leader announces.</summary>
public sealed class MemberPace : IPathPace
{
    private int taken;
    private int announced;
    private int next;

    /// <summary>The last announcement that is done.</summary>
    public int Done { get; private set; }

    /// <summary>A new duty begins. What was announced before it doesn't count anymore.</summary>
    /// <param name="last">The number of the last announcement before it.</param>
    public void Begin(int last) => (this.taken, this.announced, this.Done) = (last, last, last);

    /// <summary>May be told the same several times.</summary>
    public void Announce(int sequence, int step)
    {
        if (sequence > this.announced)
            (this.announced, this.next) = (sequence, step);
    }

    public int? Start(int step)
    {
        this.Done = this.taken;
        if (this.announced <= this.taken)
            return null;
        this.taken = this.announced;
        return this.next;
    }

    public bool HasMore()
    {
        this.Done = this.taken;
        return this.announced > this.taken;
    }
}
