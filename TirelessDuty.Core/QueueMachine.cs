namespace TirelessDuty.Core;

/// <summary>The states the game gives a queue.</summary>
public enum ClientQueue
{
    None,
    Pending,
    Queued,
    Ready,
    Accepted,
    InContent,
}

public sealed record QueueSnapshot
{
    public DateTime Now { get; init; }

    public ClientQueue Queue { get; init; }

    public bool InDuty { get; init; }

    public bool IsLoading { get; init; }

    /// <summary>The character is free to queue: no fight, cutscene or dialogue.</summary>
    public bool CanQueue { get; init; } = true;

    public int PenaltyMinutes { get; init; }

    /// <summary>Why the duty that is ready isn't what was asked for.</summary>
    public string? PopProblem { get; init; }

    /// <summary>The character is still on the way to whoever lets it in, or picks a party.</summary>
    public bool IsRegistering { get; init; }

    /// <summary>Why that didn't work.</summary>
    public string? RegisterProblem { get; init; }

    /// <summary>False while the character has to finish something before it can go, like a craft.</summary>
    public bool CanAccept { get; init; } = true;
}

public sealed record QueueOptions
{
    public bool AutoAccept { get; init; } = true;

    public TimeSpan AcceptDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Zero waits as long as it takes.</summary>
    public TimeSpan LongestWait { get; init; }

    public int Attempts { get; init; } = 3;

    /// <summary>The leader of the party queues, so this only waits for it.</summary>
    public bool OnlyAccepts { get; init; }
}

public enum QueueCommand
{
    None,
    Submit,
    Accept,
    Withdraw,
}

public enum QueueOutcome
{
    Running,
    Entered,

    /// <summary>The player left the queue or declined, so it isn't started again.</summary>
    CancelledByPlayer,
    Failed,
}

public enum QueuePhase
{
    Submitting,
    Submitted,
    Waiting,
    Ready,
}

/// <summary>Gets into one duty: queues, waits, checks what came up and accepts it.</summary>
public sealed class QueueMachine(QueueOptions options)
{
    private static readonly TimeSpan SubmitLimit = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan GoneFor = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan GoneAfterAccepting = TimeSpan.FromSeconds(25);
    /// <summary>The game gives 45 seconds, so waiting any longer would lose the duty.</summary>
    private static readonly TimeSpan BusyLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AcceptAgain = TimeSpan.FromSeconds(3);

    private DateTime since;
    private DateTime? queuedSince;
    private DateTime? goneSince;
    private DateTime? accepted;
    private DateTime submitAt;
    private int attempts;
    private string? leaving;

    public QueuePhase Phase { get; private set; }

    public QueueOutcome Outcome { get; private set; }

    public string? Problem { get; private set; }

    /// <summary>Whether it failed because the game never took the queue at all.</summary>
    public bool WasRefused { get; private set; }

    /// <summary>Whether the way in is to blame, such as a door that couldn't be reached. Later it may work.</summary>
    public bool MayWorkLater { get; private set; }

    public string Status { get; private set; } = "Getting ready to queue";

    /// <summary>What the caller has to do now.</summary>
    public QueueCommand Update(QueueSnapshot game)
    {
        if (this.Outcome != QueueOutcome.Running)
            return QueueCommand.None;

        if (game.InDuty)
        {
            this.Outcome = QueueOutcome.Entered;
            this.Status = "In the duty";
            return QueueCommand.None;
        }

        if (this.leaving is not null)
            return this.Leave(game);

        if (game.RegisterProblem is { } refused)
        {
            this.MayWorkLater = true;
            return this.Fail(refused);
        }

        // The queue is empty for a moment between accepting and the loading screen.
        if (game.IsLoading)
        {
            this.goneSince = null;
            return QueueCommand.None;
        }

        return this.Phase == QueuePhase.Submitting ? this.Submit(game) : this.Follow(game);
    }

    private QueueCommand Submit(QueueSnapshot game)
    {
        if (options.OnlyAccepts)
        {
            this.Status = "Waiting for the leader to queue";
            if (game.Queue is ClientQueue.None or ClientQueue.InContent)
                return QueueCommand.None;
            this.Go(QueuePhase.Submitted, game.Now);
            return this.Follow(game);
        }

        if (this.attempts == 0 && game.Queue is not (ClientQueue.None or ClientQueue.InContent))
            return this.Fail("You are already in a queue.");

        if (game.PenaltyMinutes > 0)
        {
            this.Status = $"Waiting for the Duty Finder penalty to end: {game.PenaltyMinutes} min";
            return QueueCommand.None;
        }

        if (!game.CanQueue || game.Now < this.submitAt)
            return QueueCommand.None;

        this.attempts++;
        this.Go(QueuePhase.Submitted, game.Now);
        this.Status = "Asking the game to queue";
        return QueueCommand.Submit;
    }

    private QueueCommand Follow(QueueSnapshot game)
    {
        switch (game.Queue)
        {
            case ClientQueue.Pending:
                this.goneSince = null;
                this.queuedSince ??= game.Now;
                return this.WaitedTooLong(game.Now) ? this.StartLeaving("Nobody was found in time.") : QueueCommand.None;

            case ClientQueue.Queued:
                this.goneSince = null;
                this.queuedSince ??= game.Now;
                if (this.Phase == QueuePhase.Ready)
                    this.Status = "Someone declined. Back in the queue";
                else if (this.Phase != QueuePhase.Waiting)
                    this.Status = "In the queue";
                if (this.Phase != QueuePhase.Waiting)
                    this.Go(QueuePhase.Waiting, game.Now);
                return this.WaitedTooLong(game.Now) ? this.StartLeaving("Nobody was found in time.") : QueueCommand.None;

            case ClientQueue.Ready:
                return this.Answer(game);

            case ClientQueue.Accepted:
                this.goneSince = null;
                if (this.Phase != QueuePhase.Ready)
                    this.Go(QueuePhase.Ready, game.Now);
                this.accepted ??= game.Now;
                this.Status = "Waiting for the others to accept";
                return QueueCommand.None;

            default:
                return this.Gone(game);
        }
    }

    private QueueCommand Answer(QueueSnapshot game)
    {
        this.goneSince = null;
        if (this.Phase != QueuePhase.Ready)
            this.Go(QueuePhase.Ready, game.Now);

        if (game.PopProblem is { } problem)
            return this.StartLeaving(problem);

        if (!options.AutoAccept)
        {
            this.Status = "The duty is ready. Accept it to go on";
            return QueueCommand.None;
        }

        this.Status = "The duty is ready";
        if (game.Now - this.since < options.AcceptDelay || this.accepted is { } last && game.Now - last < AcceptAgain)
            return QueueCommand.None;
        if (!game.CanAccept && game.Now - this.since < BusyLimit)
        {
            this.Status = "The duty is ready. Finishing what is in hand first";
            return QueueCommand.None;
        }

        this.accepted = game.Now;
        return QueueCommand.Accept;
    }

    private QueueCommand Gone(QueueSnapshot game)
    {
        if (this.Phase == QueuePhase.Submitted)
        {
            if (game.IsRegistering)
            {
                this.since = game.Now;
                return QueueCommand.None;
            }

            if (game.Now - this.since < SubmitLimit)
                return QueueCommand.None;
            this.WasRefused = this.attempts >= options.Attempts;
            this.MayWorkLater = this.WasRefused;
            if (this.WasRefused)
                return this.Fail("The game didn't accept the queue. Its message in the chat says why.");
            this.submitAt = game.Now + TimeSpan.FromSeconds(5 * this.attempts);
            this.Go(QueuePhase.Submitting, game.Now);
            this.Status = "The game didn't accept the queue. Trying again";
            return QueueCommand.None;
        }

        this.goneSince ??= game.Now;
        // Once accepted, the loading screen can take a while. Somebody else may have accepted it too, without a word.
        if (game.Now - this.goneSince < (this.accepted is null && this.Phase != QueuePhase.Ready ? GoneFor : GoneAfterAccepting))
            return QueueCommand.None;

        if (options.OnlyAccepts)
        {
            this.Go(QueuePhase.Submitting, game.Now);
            return QueueCommand.None;
        }

        // Accepted, and still nothing came. The game lost it, or another player didn't accept.
        if (this.accepted is not null && options.AutoAccept)
        {
            if (this.attempts >= options.Attempts)
            {
                this.MayWorkLater = true;
                return this.Fail("The duty was accepted several times, but it never started.");
            }

            this.accepted = this.goneSince = this.queuedSince = null;
            this.submitAt = game.Now + TimeSpan.FromSeconds(5);
            this.Go(QueuePhase.Submitting, game.Now);
            this.Status = "The duty didn't start. Asking for it again";
            return QueueCommand.None;
        }

        this.Outcome = QueueOutcome.CancelledByPlayer;
        this.Problem = this.Status = "The queue was left, so nothing more is queued.";
        return QueueCommand.None;
    }

    private bool WaitedTooLong(DateTime now) =>
        options.LongestWait > TimeSpan.Zero && this.queuedSince is { } start && now - start >= options.LongestWait;

    private QueueCommand StartLeaving(string reason)
    {
        this.leaving = this.Status = reason;
        this.accepted = null;
        return QueueCommand.Withdraw;
    }

    private QueueCommand Leave(QueueSnapshot game) =>
        game.Queue is ClientQueue.None && !game.IsLoading ? this.Fail(this.leaving!) : QueueCommand.None;

    private QueueCommand Fail(string reason)
    {
        this.Outcome = QueueOutcome.Failed;
        this.Problem = this.Status = reason;
        return QueueCommand.None;
    }

    private void Go(QueuePhase phase, DateTime now)
    {
        this.Phase = phase;
        this.since = now;
        this.goneSince = null;
        this.accepted = null;
    }
}
