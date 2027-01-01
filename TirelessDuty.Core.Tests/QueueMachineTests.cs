namespace TirelessDuty.Core.Tests;

public class QueueMachineTests
{
    private DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private QueueMachine machine = new(new QueueOptions());

    private List<QueueCommand> Play(ClientQueue queue, double seconds = 0.5, Func<QueueSnapshot, QueueSnapshot>? change = null)
    {
        var commands = new List<QueueCommand>();
        for (var end = this.now.AddSeconds(seconds); this.now < end;)
        {
            this.now = this.now.AddMilliseconds(250);
            var snapshot = new QueueSnapshot { Now = this.now, Queue = queue };
            if (this.machine.Update(change?.Invoke(snapshot) ?? snapshot) is var command and not QueueCommand.None)
                commands.Add(command);
        }

        return commands;
    }

    [Fact]
    public void QueuesWaitsAndAccepts()
    {
        Assert.Equal([QueueCommand.Submit], this.Play(ClientQueue.None, 1));
        Assert.Empty(this.Play(ClientQueue.Pending, 1));
        Assert.Empty(this.Play(ClientQueue.Queued, 3600));
        Assert.Empty(this.Play(ClientQueue.Ready, 2.5));
        Assert.Equal([QueueCommand.Accept], this.Play(ClientQueue.Ready, 2));
        Assert.Empty(this.Play(ClientQueue.Accepted, 5));
        Assert.Empty(this.Play(ClientQueue.None, 60, x => x with { IsLoading = true }));
        this.Play(ClientQueue.InContent, change: x => x with { InDuty = true });
        Assert.Equal(QueueOutcome.Entered, this.machine.Outcome);
    }

    [Fact]
    public void GoesBackIntoTheQueueWhenSomeoneDeclines()
    {
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Single(this.Play(ClientQueue.Ready, 4));
        this.Play(ClientQueue.Accepted);
        Assert.Empty(this.Play(ClientQueue.Queued, 60));
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
        Assert.Equal([QueueCommand.Accept], this.Play(ClientQueue.Ready, 4));
    }

    [Fact]
    public void RespectsAPlayerWhoLeavesTheQueue()
    {
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Empty(this.Play(ClientQueue.None, 60));
        Assert.Equal(QueueOutcome.CancelledByPlayer, this.machine.Outcome);
    }

    [Fact]
    public void TheLoadingScreenMayTakeAWhileAfterAccepting()
    {
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Single(this.Play(ClientQueue.Ready, 4));
        this.Play(ClientQueue.None, 20);
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
        // Then the game lost it, and it is asked for again.
        Assert.Single(this.Play(ClientQueue.None, 15), x => x == QueueCommand.Submit);
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
    }

    [Fact]
    public void ADutyThatNeverStartsIsNotAskedForForever()
    {
        this.Play(ClientQueue.None);
        for (var i = 0; i < 3; i++)
        {
            this.Play(ClientQueue.Queued);
            this.Play(ClientQueue.Ready, 4);
            this.Play(ClientQueue.None, 40);
        }

        // Nobody left the queue, so the rest of the list goes on.
        Assert.Equal((QueueOutcome.Failed, true, false), (this.machine.Outcome, this.machine.MayWorkLater, this.machine.WasRefused));
    }

    [Fact]
    public void TriesAgainWhenTheGameRefuses()
    {
        Assert.Equal(3, this.Play(ClientQueue.None, 200).Count(x => x == QueueCommand.Submit));
        Assert.Equal(QueueOutcome.Failed, this.machine.Outcome);
    }

    [Fact]
    public void WaitsForACharacterWhoIsStillOnTheWay()
    {
        this.Play(ClientQueue.None);
        Assert.Empty(this.Play(ClientQueue.None, 300, x => x with { IsRegistering = true }));
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
        Assert.Single(this.Play(ClientQueue.Ready, 4));
    }

    [Fact]
    public void SaysWhyItCouldNotRegister()
    {
        this.Play(ClientQueue.None);
        Assert.Empty(this.Play(ClientQueue.None, 1, x => x with { RegisterProblem = "No squadron." }));
        Assert.Equal((QueueOutcome.Failed, "No squadron."), (this.machine.Outcome, this.machine.Problem));
    }

    [Fact]
    public void NeverAcceptsTheWrongDuty()
    {
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Equal([QueueCommand.Withdraw], this.Play(ClientQueue.Ready, 30, x => x with { PopProblem = "Not unrestricted." }));
        this.Play(ClientQueue.None);
        Assert.Equal((QueueOutcome.Failed, "Not unrestricted."), (this.machine.Outcome, this.machine.Problem));
    }

    [Fact]
    public void LeavesAcceptingToThePlayer()
    {
        this.machine = new QueueMachine(new QueueOptions { AutoAccept = false });
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Empty(this.Play(ClientQueue.Ready, 40));
        // The player may have accepted it, and then it loads.
        this.Play(ClientQueue.None, 20);
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
        this.Play(ClientQueue.None, 10);
        Assert.Equal(QueueOutcome.CancelledByPlayer, this.machine.Outcome);
    }

    [Fact]
    public void ADutyThatSomeoneElseAcceptedMayTakeAWhileToLoad()
    {
        this.Play(ClientQueue.None);
        this.Play(ClientQueue.Queued);
        Assert.Empty(this.Play(ClientQueue.Ready, 1));
        Assert.Empty(this.Play(ClientQueue.None, 15));
        this.Play(ClientQueue.None, 30, x => x with { IsLoading = true });
        this.Play(ClientQueue.InContent, change: x => x with { InDuty = true });
        Assert.Equal(QueueOutcome.Entered, this.machine.Outcome);
    }

    [Fact]
    public void WaitsForThePenalty()
    {
        Assert.Empty(this.Play(ClientQueue.None, 60, x => x with { PenaltyMinutes = 12 }));
        Assert.Empty(this.Play(ClientQueue.None, 60, x => x with { CanQueue = false }));
        Assert.Equal([QueueCommand.Submit], this.Play(ClientQueue.None));
    }

    [Fact]
    public void LeavesAfterTheLongestWait()
    {
        this.machine = new QueueMachine(new QueueOptions { LongestWait = TimeSpan.FromMinutes(1) });
        this.Play(ClientQueue.None);
        Assert.Equal([QueueCommand.Withdraw], this.Play(ClientQueue.Queued, 90));
        this.Play(ClientQueue.None);
        Assert.Equal(QueueOutcome.Failed, this.machine.Outcome);
    }

    [Fact]
    public void KeepsOutOfAQueueOfThePlayer()
    {
        Assert.Empty(this.Play(ClientQueue.Queued));
        Assert.Equal(QueueOutcome.Failed, this.machine.Outcome);
    }

    [Fact]
    public void WaitsForTheLeaderAndNeverQueuesItself()
    {
        this.machine = new QueueMachine(new QueueOptions { OnlyAccepts = true });
        Assert.Empty(this.Play(ClientQueue.None, 600));
        Assert.Empty(this.Play(ClientQueue.Queued, 30));
        // The leader left the queue and tries again.
        Assert.Empty(this.Play(ClientQueue.None, 60));
        Assert.Equal(QueueOutcome.Running, this.machine.Outcome);
        Assert.Equal([QueueCommand.Accept], this.Play(ClientQueue.Ready, 4));
        Assert.Equal([QueueCommand.Withdraw], this.Play(ClientQueue.Ready, 1, x => x with { PopProblem = "Another duty" }));
    }
}
