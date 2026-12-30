using System.Net.Sockets;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using TirelessDuty.Core;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

internal enum TeamRole
{
    Alone,
    Leader,
    Member,
}

/// <summary>Several characters of the player who go through duties together, each in its own game. Framework thread only.</summary>
internal sealed class Team(Configuration config) : IDisposable
{
    private static readonly TimeSpan StateEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan InviteEvery = TimeSpan.FromSeconds(20);

    private readonly Dictionary<ulong, TeamMessage> states = [];
    private readonly Dictionary<ulong, DateTime> invited = [];
    private TeamServer? server;
    private TeamClient? client;
    private TeamLink? link;
    private MemberPace pace = new();
    private int sequence;
    private TeamMessage? sent;
    private DateTime sentAt;
    private (PlanEntry Entry, string? Path)? next;

    public TeamRole Role { get; private set; }

    /// <summary>For a member: whom it follows, or null without a connection.</summary>
    public string? LeaderName => this.link?.Other.Name;

    public string? Problem => this.client?.Problem;

    /// <summary>For the leader: everyone who is connected, and how they are doing.</summary>
    public IEnumerable<(TeamIdentity Who, bool IsInParty, TeamMessage? State)> Members =>
        this.server?.Links.Select(x => (x.Other, IsInParty(x.Other.ContentId), this.states.GetValueOrDefault(x.Other.ContentId))) ?? [];

    /// <summary>Returns why it doesn't work, or null.</summary>
    public string? Start(TeamRole role)
    {
        this.Stop();
        if (role == TeamRole.Alone)
            return null;
        if (!Player.IsLoggedIn)
            return "Log in first.";
        if (config.TeamPassword.Length < 8)
            return "The password needs at least 8 characters.";

        var own = new TeamIdentity(Svc.PlayerState.CharacterName, (ushort)Svc.PlayerState.CurrentWorld.RowId, Svc.PlayerState.ContentId);
        try
        {
            if (role == TeamRole.Leader)
                this.server = new TeamServer(own, config.TeamPort, config.TeamFromOutside, config.TeamPassword);
            else
                this.client = new TeamClient(own, config.TeamAddress, config.TeamPort, config.TeamPassword);
        }
        catch (SocketException e)
        {
            Svc.Log.Error(e, "The team can't be led");
            return $"The port {config.TeamPort} can't be used: {e.Message}";
        }

        this.Role = role;
        return null;
    }

    public void Stop()
    {
        this.server?.Dispose();
        this.client?.Dispose();
        this.server = null;
        this.client = null;
        this.link = null;
        this.next = null;
        this.sent = null;
        this.sequence = 0;
        this.states.Clear();
        this.invited.Clear();
        this.Role = TeamRole.Alone;
    }

    /// <summary>Why the leader can't queue yet, or null.</summary>
    public string? FindDelay()
    {
        if (this.Role != TeamRole.Leader)
            return null;
        var members = this.Members.ToList();
        if (members.Count == 0)
            return "Waiting for the team to connect";
        if (members.Where(x => !x.IsInParty).Select(x => x.Who.Name).ToList() is { Count: > 0 } missing)
            return $"Waiting until {string.Join(" and ", missing)} joined the party";
        return members.Where(x => x.State is not { IsFree: true }).Select(x => x.Who.Name).ToList() is { Count: > 0 } busy
            ? $"Waiting until {string.Join(" and ", busy)} can go on"
            : null;
    }

    /// <summary>Tells the others what the leader queues for, and how to walk there.</summary>
    public void Enter(PlanEntry entry, DutyPath? path)
    {
        if (this.server is null)
            return;
        // Until they say something new, nobody is free anymore.
        this.states.Clear();
        this.server.Send(new TeamMessage(TeamTopic.Enter) { Entry = entry, Path = path is null ? null : PathFile.Write(path) });
    }

    public void Send(TeamTopic topic) => this.server?.Send(new TeamMessage(topic));

    /// <summary>How a path is walked with the others, or null when there are none.</summary>
    public IPathPace? Pace() => this.Role switch
    {
        TeamRole.Leader => new LeaderPace(this.sequence, this.Playing, (number, step) =>
        {
            this.sequence = number;
            this.server?.Send(new TeamMessage(TeamTopic.Step) { Sequence = number, Step = step });
        }),
        TeamRole.Member => this.pace,
        _ => null,
    };

    /// <summary>Whether nobody is left who could raise anyone.</summary>
    public bool AreAllDead() => this.Role switch
    {
        TeamRole.Leader => this.Playing().All(x => x.IsDead) && Player.IsDead,
        TeamRole.Member => Player.IsDead && Player.Companions().All(x => !x.IsAlive),
        _ => false,
    };

    public void Update(Session session)
    {
        switch (this.Role)
        {
            case TeamRole.Leader:
                this.Lead(session);
                break;
            case TeamRole.Member:
                this.Follow(session);
                break;
        }
    }

    public void Dispose() => this.Stop();

    private static unsafe bool IsInParty(ulong contentId) =>
        Svc.Party.Any(x => (ulong)x.ContentId == contentId) || InfoProxyCrossRealm.IsContentIdInParty(contentId);

    private IEnumerable<Teammate> Playing() => this.Members.Where(x => x.State is not null).Select(x => new Teammate(x.Who.Name)
    {
        IsPlaying = x.State!.IsPlaying,
        IsDead = x.State.IsDead,
        Done = x.State.Sequence,
    });

    private void Lead(Session session)
    {
        foreach (var member in this.server!.Links)
        {
            while (member.TryReceive(out var message))
            {
                if (message.Topic == TeamTopic.State)
                    this.states[member.Other.ContentId] = message;
            }
        }

        // The others notice from this that the leader is still there.
        if (DateTime.UtcNow - this.sentAt > StateEvery)
        {
            this.sentAt = DateTime.UtcNow;
            this.server.Send(new TeamMessage(TeamTopic.State));
        }

        if (Player.InDuty || !Player.IsReady)
            return;
        foreach (var (who, isInParty, _) in this.Members)
        {
            if (isInParty || DateTime.UtcNow - this.invited.GetValueOrDefault(who.ContentId) < InviteEvery)
                continue;
            this.invited[who.ContentId] = DateTime.UtcNow;
            Invite(who);
        }
    }

    private void Follow(Session session)
    {
        if (this.client!.Link is not { } open)
        {
            this.link = null;
            return;
        }

        if (open != this.link)
        {
            // The leader may be another one, who counts from the beginning.
            this.link = open;
            this.pace = new MemberPace();
            this.sent = null;
        }

        while (open.TryReceive(out var message))
            this.Obey(message, session);

        if (this.next is { } wanted && IsFree(session))
        {
            this.next = null;
            if (session.Join(wanted.Entry, ReadPath(wanted.Path)) is { } problem)
                Svc.Chat.PrintError($"This character can't come along: {problem}", "Tireless Duty");
        }

        this.AcceptInvitation(open.Other);
        var state = new TeamMessage(TeamTopic.State)
        {
            IsFree = this.next is null && IsFree(session),
            IsPlaying = session.PathDriver is not null && !session.IsPaused,
            IsDead = Player.IsDead,
            Sequence = this.pace.Done,
        };
        if (state == this.sent && DateTime.UtcNow - this.sentAt < StateEvery)
            return;
        this.sent = state;
        this.sentAt = DateTime.UtcNow;
        open.Send(state);
    }

    private void Obey(TeamMessage message, Session session)
    {
        switch (message.Topic)
        {
            // Only a duty that is played with a party.
            case TeamTopic.Enter when message.Entry is { Mode: EntryMode.Matched or EntryMode.Unrestricted } entry:
                this.next = (PlanEntry.Duty(entry.Id, entry.Mode) with { IsRoulette = entry.IsRoulette }, message.Path);
                break;
            case TeamTopic.Step:
                this.pace.Announce(message.Sequence, message.Step);
                break;
            case TeamTopic.Leave:
                session.GiveUp("The leader gave up.");
                break;
            case TeamTopic.Stop:
                this.next = null;
                session.Stop("Stopped, because the leader stopped.");
                break;
        }
    }

    private static bool IsFree(Session session) => !session.IsRunning && !Player.InDuty && Player.IsReady && !Player.InCombat;

    private static DutyPath? ReadPath(string? text)
    {
        try
        {
            return text is null ? null : PathFile.Read(text);
        }
        catch (FormatException e)
        {
            Svc.Log.Error(e, "The leader's path can't be read");
            return null;
        }
    }

    private static unsafe void Invite(TeamIdentity who)
    {
        var proxy = InfoProxyPartyInvite.Instance();
        if (proxy == null)
            return;
        if (who.World == Svc.PlayerState.CurrentWorld.RowId)
            proxy->InviteToParty(who.ContentId, who.Name, who.World);
        else
            proxy->InviteToPartyContentId(who.ContentId, 0);
    }

    /// <summary>Only ever accepts the leader, who proved to belong to the player.</summary>
    private unsafe void AcceptInvitation(TeamIdentity leader)
    {
        if (Player.InDuty || !GameUi.IsOpen(GameUi.YesNo))
            return;
        var proxy = InfoProxyPartyInvite.Instance();
        if (proxy == null || proxy->InviterWorldId == 0 || proxy->InviterName.ToString() != leader.Name || GameUi.Question()?.Contains(leader.Name) != true)
            return;
        GameUi.Answer(true);
    }
}
