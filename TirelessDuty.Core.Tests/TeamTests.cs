using System.Net.Sockets;
using System.Numerics;

namespace TirelessDuty.Core.Tests;

public class TeamTests
{
    private const string Password = "correct horse";

    private static readonly TeamIdentity Leader = new("Lea Der", 21, 1);
    private static readonly TeamIdentity Friend = new("Fri End", 22, 2);

    [Fact]
    public async Task MessagesGoBothWays()
    {
        using var server = new TeamServer(Leader, 0, false, Password);
        using var client = new TeamClient(Friend, "127.0.0.1", server.Port, Password);
        await Until(() => client.Link is not null && server.Links.Count == 1);
        Assert.Equal(Leader, client.Link!.Other);
        Assert.Equal(Friend, server.Links[0].Other);

        var path = new string('x', 300_000);
        server.Send(new TeamMessage(TeamTopic.Enter) { Entry = PlanEntry.Duty(4, EntryMode.Unrestricted), Path = path });
        server.Send(new TeamMessage(TeamTopic.Step) { Sequence = 3, Step = 7 });
        client.Link.Send(new TeamMessage(TeamTopic.State) { IsPlaying = true, Sequence = 2 });
        var enter = await Next(client.Link);
        Assert.Equal((4u, EntryMode.Unrestricted, path), (enter.Entry!.Id, enter.Entry.Mode, enter.Path));
        Assert.Equal((3, 7), (await Next(client.Link)) is var step ? (step.Sequence, step.Step) : default);
        Assert.True((await Next(server.Links[0])).IsPlaying);
    }

    [Fact]
    public async Task NobodyComesInWithoutThePassword()
    {
        using var server = new TeamServer(Leader, 0, false, Password);
        using var client = new TeamClient(Friend, "127.0.0.1", server.Port, "wrong");
        await Until(() => client.Problem is not null);
        Assert.Contains("password", client.Problem);
        Assert.Empty(server.Links);
        Assert.Null(client.Link);
    }

    [Fact]
    public async Task ALeaderWithoutThePasswordIsNotFollowed()
    {
        // Lets everyone in, and hopes that they don't look.
        using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TeamClient(Friend, "127.0.0.1", ((System.Net.IPEndPoint)listener.LocalEndpoint).Port, Password);
        using var fake = await listener.AcceptTcpClientAsync();
        await fake.GetStream().WriteAsync("{\"Topic\":0,\"Nonce\":\"00\"}\n{\"Topic\":0,\"Proof\":\"00\",\"From\":{\"Name\":\"x\",\"World\":1,\"ContentId\":1}}\n"u8.ToArray());
        await Until(() => client.Problem is not null);
        Assert.Null(client.Link);
    }

    [Fact]
    public async Task OtherProgramsAreTurnedAway()
    {
        using var server = new TeamServer(Leader, 0, false, Password);
        using var browser = new TcpClient("127.0.0.1", server.Port);
        await browser.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        var answer = await new StreamReader(browser.GetStream()).ReadToEndAsync();
        Assert.DoesNotContain(Leader.Name, answer);
        Assert.Empty(server.Links);
    }

    [Fact]
    public async Task WhoeverIsGoneIsMissedAndComesBack()
    {
        using var server = new TeamServer(Leader, 0, false, Password);
        var client = new TeamClient(Friend, "127.0.0.1", server.Port, Password);
        await Until(() => server.Links.Count == 1);
        client.Dispose();
        await Until(() => server.Links.Count == 0);
        using var again = new TeamClient(Friend, "127.0.0.1", server.Port, Password);
        await Until(() => server.Links.Count == 1);
    }

    [Fact]
    public void EveryoneIsAtTheSameStep()
    {
        var steps = Enumerable.Range(0, 5).Select(x => new PathStep(StepKind.Move) { At = new Vector3(x + 1, 0, 0) }).ToList();
        // One of them has a step less to do, and the leader jumps back once.
        steps[1] = steps[1] with { Scope = StepScope.Loot };
        var path = new DutyPath(1036, "Test", steps);
        var leading = new FakeWorld();
        var following = new FakeWorld();
        var member = new MemberPace();
        var pace = new LeaderPace(40, () => [new Teammate("a") { IsPlaying = true, Done = member.Done == 0 ? 40 : member.Done }], member.Announce);
        var leader = new PathRunner(new PathCursor(path, new RunStyle(false, false, true)), pace);
        var follower = new PathRunner(new PathCursor(path, new RunStyle(false, false, false)), member);

        following.Walks = WalkState.Walking;
        for (var i = 0; i < 20; i++)
        {
            leading.Play(leader, 0.1);
            following.Play(follower, 0.1);
        }

        // The leader waits at its second step, because the other one is still walking to the first.
        Assert.Equal(1, leader.Index);
        Assert.Equal(["walk 1"], leading.Log.Where(x => x.StartsWith("walk")));

        following.Walks = null;
        var state = RunnerState.Running;
        for (var i = 0; i < 100 && state == RunnerState.Running; i++)
        {
            state = leading.Play(leader, 0.1);
            following.Play(follower, 0.1);
        }

        Assert.Equal(["walk 1", "walk 2", "walk 3", "walk 4", "walk 5"], leading.Log.Where(x => x.StartsWith("walk")));
        Assert.Equal(["walk 1", "walk 3", "walk 4", "walk 5"], following.Log.Where(x => x.StartsWith("walk")));
        Assert.Equal(RunnerState.Done, state);
    }

    [Fact]
    public void AMemberWhoJoinsLaterStartsWithTheDuty()
    {
        var member = new MemberPace();
        member.Announce(12, 99);
        member.Begin(30);
        Assert.Equal(30, member.Done);
        Assert.Null(member.Start(0));
        // Told twice, but done once.
        member.Announce(31, 4);
        member.Announce(31, 4);
        Assert.Equal(4, member.Start(0));
        Assert.Null(member.Start(5));
        Assert.Equal(31, member.Done);
    }

    [Fact]
    public void AMemberAtTheEndGoesBackWithTheLeader()
    {
        var path = new DutyPath(1036, "Test", [.. Enumerable.Range(1, 3).Select(x => new PathStep(StepKind.Move) { At = new Vector3(x, 0, 0) })]);
        var member = new MemberPace();
        var world = new FakeWorld();
        var runner = new PathRunner(new PathCursor(path, new RunStyle(false, false, false)), member);
        member.Announce(1, 3);
        Assert.Equal(RunnerState.Done, world.Play(runner, 1));
        Assert.Equal(1, member.Done);
        member.Announce(2, 1);
        world.Play(runner, 1);
        Assert.Contains("walk 2", world.Log);
        Assert.Equal(2, member.Done);
    }

    [Fact]
    public void NobodyWaitsForTheDeadOrTheAbsent()
    {
        List<Teammate> members = [new("a") { IsPlaying = true, IsDead = true }, new("b")];
        var pace = new LeaderPace(5, () => members, (_, _) => { });
        Assert.Equal(3, pace.Start(3));
        Assert.Equal(6, pace.Sequence);
        members.Add(new Teammate("c") { IsPlaying = true, Done = 5 });
        Assert.Null(pace.Start(4));
    }

    private static async Task<TeamMessage> Next(TeamLink link)
    {
        TeamMessage? message = null;
        await Until(() => link.TryReceive(out message));
        return message!;
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 400; i++)
        {
            if (done())
                return;
            await Task.Delay(20);
        }

        Assert.Fail("It didn't happen in time.");
    }
}
