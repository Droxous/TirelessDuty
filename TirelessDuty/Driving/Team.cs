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

    /// <summary>A leader who says nothing for this long doesn't lead anymore.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(15);

    private readonly Dictionary<ulong, TeamMessage> states = [];
    private readonly Dictionary<ulong, DateTime> invited = [];
    private TeamServer? server;
    private TeamClient? client;
    private TeamLink? link;
    private readonly MemberPace pace = new();
    private readonly HashSet<TeamLink> known = [];
    private int sequence;
    private int step;

    /// <summary>For the leader what it said last, and for a member what it heard last.</summary>
    private TeamMessage? course;
    private DateTime ledAt;
    private TeamMessage? sent;
    private DateTime sentAt;
    private PlanEntry? next;

    public TeamRole Role { get; private set; }

    /// <summary>For a member: whom it follows, or null without a connection.</summary>
    public string? LeaderName => this.link?.Other.Name;

    public string? Problem => this.client?.Problem;

    /// <summary>For a member: whether the leader walks a path in this duty and says where to go.</summary>
    public bool IsLed => this.Role == TeamRole.Member && this.course?.Path is not null && !this.IsLeaderSilent;

    public bool IsLeaderSilent => DateTime.UtcNow - this.ledAt > Silence;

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
        this.course = null;
        this.sequence = this.step = 0;
        this.known.Clear();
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

    /// <summary>Tells the others what the leader queues for.</summary>
    public void Enter(PlanEntry entry)
    {
        if (this.server is null)
            return;
        // A gearset is the leader's own business. Until they say something new, nobody is free anymore.
        this.states.Clear();
        this.course = null;
        this.server.Send(new TeamMessage(TeamTopic.Enter) { Entry = entry with { Gearset = 0 } });
    }

    /// <summary>Tells the others which path the leader walks in this duty, or that it doesn't walk one.</summary>
    public void Lead(uint territory, DutyPath? path)
    {
        if (this.server is null)
            return;
        this.course = new TeamMessage(TeamTopic.Course)
        {
            Course = Guid.NewGuid().ToString("N"),
            Territory = territory,
            Path = path is null ? null : PathFile.Write(path),
            Sequence = this.sequence,
        };
        this.server.Send(this.course);
    }

    /// <summary>For a member: whether the leader said by now how it goes through this duty, and the path if it has one.</summary>
    public bool TryFindCourse(uint territory, out DutyPath? path)
    {
        path = null;
        if (this.course is not { } heard || heard.Territory != territory)
            return false;
        path = ReadPath(heard.Path);
        if (path is null)
            this.course = heard with { Path = null };
        return true;
    }

    public void Send(TeamTopic topic) => this.server?.Send(new TeamMessage(topic));

    /// <summary>How a path is walked with the others, or null when there are none.</summary>
    public IPathPace? Pace() => this.Role switch
    {
        TeamRole.Leader => new LeaderPace(this.sequence, this.Playing, (number, step) =>
        {
            (this.sequence, this.step) = (number, step);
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
        var links = this.server!.Links;
        this.known.IntersectWith(links);
        foreach (var member in links)
        {
            // Whoever comes back in the middle of a duty has to know the way, too.
            if (this.known.Add(member) && this.course is not null && session.IsLeading)
                member.Send(this.course);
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
            var isLeading = session.IsLeading;
            // The step again, for those who were away when it was announced.
            this.server.Send(new TeamMessage(TeamTopic.State) { IsPlaying = isLeading, Sequence = isLeading ? this.sequence : 0, Step = isLeading ? this.step : 0 });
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
            if (this.IsLeaderSilent)
            {
                this.next = null;
                session.LoseLeader();
            }

            return;
        }

        if (open != this.link)
        {
            this.link = open;
            this.sent = null;
            this.ledAt = DateTime.UtcNow;
        }

        while (open.TryReceive(out var message))
            this.Obey(message, session);

        if (this.next is { } wanted && IsFree(session))
        {
            this.next = null;
            if (session.Join(wanted) is { } problem)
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
                this.next = PlanEntry.Duty(entry.Id, entry.Mode) with { IsRoulette = entry.IsRoulette };
                this.course = null;
                this.ledAt = DateTime.UtcNow;
                break;
            case TeamTopic.Course:
                this.ledAt = DateTime.UtcNow;
                if (message.Course == this.course?.Course)
                    break;
                this.course = message;
                this.pace.Begin(message.Sequence);
                break;
            case TeamTopic.State when message.IsPlaying:
            case TeamTopic.Step:
                this.ledAt = DateTime.UtcNow;
                this.pace.Announce(message.Sequence, message.Step);
                break;
            case TeamTopic.State when !session.IsInDuty:
                this.ledAt = DateTime.UtcNow;
                break;
            case TeamTopic.Leave:
                this.next = null;
                session.GiveUp("The leader gave up.");
                break;
            case TeamTopic.Stop:
                this.next = null;
                session.StopComingAlong("Stopped, because the leader stopped.");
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
