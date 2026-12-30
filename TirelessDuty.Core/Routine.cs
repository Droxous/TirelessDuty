namespace TirelessDuty.Core;

/// <summary>Ends a routine, and tells the player why.</summary>
public sealed class RoutineException(string message) : Exception(message);

/// <summary>What a routine wants before it goes on.</summary>
public sealed class Step
{
    private Step()
    {
    }

    internal TimeSpan Length { get; private init; }

    internal Func<bool>? Condition { get; private init; }

    internal string? Problem { get; private init; }

    internal IEnumerable<Step>? Inner { get; private init; }

    internal Action<string>? OnProblem { get; private init; }

    public static Step Wait(double seconds) => new() { Length = TimeSpan.FromSeconds(seconds) };

    /// <summary>
    /// Goes on as soon as the condition holds, or when the time is up. With a problem the routine ends then, without one it has to
    /// look again itself.
    /// </summary>
    public static Step Until(Func<bool> condition, double seconds, string? problem = null) =>
        new() { Condition = condition, Length = TimeSpan.FromSeconds(seconds), Problem = problem };

    /// <summary>Does other steps first.</summary>
    public static Step Do(IEnumerable<Step> steps) => new() { Inner = steps };

    /// <summary>Does other steps first, and goes on after them even when they fail.</summary>
    /// <param name="onProblem">Gets the reason.</param>
    public static Step Try(IEnumerable<Step> steps, Action<string> onProblem) => new() { Inner = steps, OnProblem = onProblem };
}

/// <summary>
/// Plays a sequence of steps over many frames. A finally block in the steps also runs when the routine is stopped, so that is the
/// place to clean up.
/// </summary>
public sealed class Routine : IDisposable
{
    private readonly Stack<(IEnumerator<Step> Steps, Action<string>? OnProblem)> stack = new();
    private Step? waiting;
    private DateTime since;

    public Routine(IEnumerable<Step> steps) => this.stack.Push((steps.GetEnumerator(), null));

    public bool IsDone { get; private set; }

    /// <summary>Why it ended early, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>To be called on every frame. Returns true when it is over.</summary>
    public bool Update(DateTime now)
    {
        // Several steps may be done at once, but never endlessly many.
        for (var i = 0; i < 100 && !this.IsDone; i++)
        {
            if (this.waiting is { } step)
            {
                var over = now - this.since >= step.Length;
                try
                {
                    if (step.Condition?.Invoke() != true && (!over || step is { Condition: not null, Problem: not null }))
                    {
                        if (over)
                            this.Fail(step.Problem!);
                        return this.IsDone;
                    }
                }
                catch (RoutineException e)
                {
                    this.Fail(e.Message);
                    return this.IsDone;
                }

                this.waiting = null;
            }

            this.Advance(now);
        }

        return this.IsDone;
    }

    public void Dispose()
    {
        if (!this.IsDone)
            this.End(null);
    }

    private void Advance(DateTime now)
    {
        try
        {
            var current = this.stack.Peek().Steps;
            if (!current.MoveNext())
            {
                this.stack.Pop().Steps.Dispose();
                this.IsDone = this.stack.Count == 0;
                return;
            }

            if (current.Current.Inner is { } inner)
            {
                this.stack.Push((inner.GetEnumerator(), current.Current.OnProblem));
                return;
            }

            this.waiting = current.Current;
            this.since = now;
        }
        catch (RoutineException e)
        {
            this.Fail(e.Message);
        }
    }

    /// <summary>Goes back to the steps that can live with it, or ends.</summary>
    private void Fail(string problem)
    {
        if (this.stack.All(x => x.OnProblem is null))
        {
            this.End(problem);
            return;
        }

        this.waiting = null;
        Action<string>? handler = null;
        while (handler is null)
        {
            var (steps, onProblem) = this.stack.Pop();
            handler = onProblem;
            try
            {
                steps.Dispose();
            }
            catch (RoutineException)
            {
                // The first problem is the one that counts.
            }
        }

        handler(problem);
    }

    private void End(string? problem)
    {
        this.IsDone = true;
        this.Problem = problem;
        this.waiting = null;
        Exception? failure = null;
        while (this.stack.TryPop(out var frame))
        {
            try
            {
                frame.Steps.Dispose();
            }
            catch (Exception e)
            {
                // The others still have to clean up.
                failure ??= e;
            }
        }

        if (failure is not null and not RoutineException)
            throw failure;
    }
}
