using System.Runtime.InteropServices;
using Dalamud.Utility.Signatures;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using TirelessDuty.Core;
using TirelessDuty.Crucible;
using TirelessDuty.DeepDungeons;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>The ways into duties that aren't in the Duty Finder. They end once the game asks whether to enter.</summary>
internal sealed class Entrances
{
    private const string TrustWindow = "Dawn";
    private const string VariantWindow = "VVDFinder";
    private const string SquadronWindow = "GcArmyCapture";
    private const string MemberWindow = "GcArmyMemberList";
    private const string ReportWindow = "GcArmyExpeditionResult";

    private const string ReadyProblem = "The game didn't let you in. Its message in the chat says why.";

    private delegate byte StartLessonDelegate(uint lesson);

#pragma warning disable CS0649 // Set by the signature.
    [Signature("E8 ?? ?? ?? ?? 48 8B 07 48 8B CF C7 47 ?? ?? ?? ?? ?? FF 50 28 40 B6 01")]
    private readonly StartLessonDelegate? startLesson;
#pragma warning restore CS0649

    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly Errands errands;
    private readonly CrucibleEntrance crucible;

    public Entrances(Configuration config, Catalog catalog, Errands errands)
    {
        this.config = config;
        this.catalog = catalog;
        this.errands = errands;
        this.crucible = new CrucibleEntrance(config, errands);
        this.DeepDungeon = new DeepDungeonEntrance(config, errands);
        try
        {
            Svc.Interop.InitializeFromAttributes(this);
        }
        catch (Exception e)
        {
            // After a game update only the lessons don't work.
            Svc.Log.Error(e, "The Hall of the Novice can't be opened");
        }
    }

    public DeepDungeonEntrance DeepDungeon { get; }

    /// <summary>Everyone who can come along with Trust. Empty until it was read once.</summary>
    public IReadOnlyList<TrustMember> Scions { get; private set; } = [];

    /// <summary>Whether this kind of entry has its way in here.</summary>
    public static bool Has(EntryMode mode) => mode is EntryMode.Trust or EntryMode.Squadron or EntryMode.Variant or EntryMode.Lesson or EntryMode.Crucible or EntryMode.DeepDungeon;

    public IEnumerable<Step> Enter(PlanEntry entry, DutyInfo duty) => entry.Mode switch
    {
        EntryMode.Trust => this.WithTrust(duty),
        EntryMode.Squadron => this.WithSquadron(duty),
        EntryMode.Variant => IntoVariant(duty),
        EntryMode.Lesson => this.IntoLesson(duty),
        EntryMode.Crucible => this.crucible.Enter(duty),
        EntryMode.DeepDungeon => this.DeepDungeon.Enter(entry),
        _ => throw new ArgumentOutOfRangeException(nameof(entry), entry.Mode, null),
    };

    /// <summary>Levels of the Scions are only known to their window.</summary>
    public IEnumerable<Step> ReadScions()
    {
        if (this.catalog.Duties.Where(x => x.HasTrust && this.catalog.IsUnlocked(x)).MaxBy(x => x.RequiredLevel) is not { } any)
            throw new RoutineException("Trust isn't unlocked yet.");
        try
        {
            OpenTrust(any.Id);
            yield return Step.Until(IsTrustReady, 10, "The Trust window didn't open.");
            yield return Step.Wait(0.5);
            this.Scions = ReadAllScions();
        }
        finally
        {
            GameUi.Close(TrustWindow);
        }

        yield return Step.Until(() => !GameUi.IsOpen(TrustWindow), 3);
    }

    /// <summary>They have grown in the meantime.</summary>
    public void ForgetScions() => this.Scions = [];

    private static bool IsAsking => GameUi.IsOpen(GameUi.DutyReady);

    private IEnumerable<Step> WithTrust(DutyInfo duty)
    {
        OpenTrust(duty.Id);
        yield return Step.Until(IsTrustReady, 10, "The Trust window didn't open.");
        yield return Step.Until(() => SelectedTrustDuty() == duty.Id, 4);
        if (SelectedTrustDuty() != duty.Id)
        {
            OpenTrust(duty.Id);
            yield return Step.Until(() => SelectedTrustDuty() == duty.Id, 4, $"The Trust window doesn't show {duty.Name}.");
        }

        if (this.config.Trust != TrustChoice.Game)
        {
            this.Scions = ReadAllScions();
            var party = CompanionRules.Choose(ReadScionsHere(), Player.Role, duty.RequiredLevel, this.config.Trust, this.config.TrustMembers);
            if (party.Count < 3)
                throw new RoutineException($"Not enough Scions have the level for {duty.Name}.");
            ClearTrustParty();
            yield return Step.Wait(0.3);
            foreach (var member in party)
            {
                if (!AddScion(member.Index))
                    throw new RoutineException($"The game doesn't let {member.Name} into this party.");
                yield return Step.Wait(0.1);
            }

            ShowTrustParty();
            yield return Step.Wait(0.4);
        }
        else
        {
            UseGameTrustParty();
            yield return Step.Wait(0.4);
        }

        if (!IsTrustPartyFull())
            throw new RoutineException("The Trust party isn't complete.");
        RegisterTrust();
        yield return Step.Until(() => IsAsking, 10, ReadyProblem);
    }

    private IEnumerable<Step> WithSquadron(DutyInfo duty)
    {
        if (Places.OwnCompany is not { } company)
            throw new RoutineException("You aren't in a Grand Company, so you have no squadron.");

        yield return this.errands.GoHome(Home.Barracks);
        yield return this.errands.Use([company.Sergeant], () =>
        {
            // What the squadron did in the meantime comes first.
            if (GameUi.IsOpen(ReportWindow))
                GameUi.Send(ReportWindow, 0);
            return GameUi.IsOpen(SquadronWindow);
        }, "The squadron's missions didn't open. Is your squadron ready for command missions?");

        yield return Step.Wait(0.5);
        GameUi.Send(SquadronWindow, 11, duty.SquadronIndex);
        yield return Step.Wait(0.5);
        if (this.config.LevelSquadron)
        {
            GameUi.Send(SquadronWindow, 12, duty.SquadronIndex);
            yield return Step.Until(() => GameUi.IsOpen(MemberWindow), 5, "The squadron's member list didn't open.");
            yield return Step.Wait(0.4);
            var members = ReadSquadron();
            var wanted = CompanionRules.Choose(members, Player.Role, duty.RequiredLevel);
            if (wanted.Count < 3)
                throw new RoutineException($"Not enough of your squadron have the level for {duty.Name}.");
            // Room has to be made first.
            foreach (var member in members.Where(x => x.IsSelected && wanted.All(y => y.Index != x.Index)))
            {
                GameUi.Send(MemberWindow, 11, member.Index);
                yield return Step.Wait(0.3);
            }

            foreach (var member in wanted.Where(x => !x.IsSelected))
            {
                GameUi.Send(MemberWindow, 11, member.Index);
                yield return Step.Wait(0.3);
            }
        }

        GameUi.Send(SquadronWindow, 13);
        yield return Step.Until(() => IsAsking, 10, ReadyProblem);
    }

    private static IEnumerable<Step> IntoVariant(DutyInfo duty)
    {
        ShowVariantWindow();
        yield return Step.Until(() => GameUi.IsOpen(VariantWindow), 10, "The window of the variant dungeons didn't open.");
        yield return Step.Wait(0.5);
        GameUi.Send(VariantWindow, 13, Catalog.VariantIndex(duty) + 1);
        yield return Step.Wait(0.5);
        GameUi.Send(VariantWindow, 12, 1);
        yield return Step.Wait(0.5);
        GameUi.Send(VariantWindow, 4, 0);
        yield return Step.Until(() => IsAsking || GameUi.Answer(true), 10, ReadyProblem);
        yield return Step.Until(() => IsAsking, 20, ReadyProblem);
    }

    private IEnumerable<Step> IntoLesson(DutyInfo duty)
    {
        if (this.startLesson is not { } start)
            throw new RoutineException("The Hall of the Novice can't be opened since the last game update.");
        start((uint)Catalog.LessonIndex(duty));
        yield return Step.Until(() => IsAsking, 10, ReadyProblem);
    }

    private static List<SquadronMember> ReadSquadron()
    {
        const int countAt = 4;
        const int first = 4;
        const int size = 15;
        const int most = 8;
        const int selectedBit = 2;

        var members = new List<SquadronMember>();
        var count = Math.Clamp((int)(GameUi.Number(MemberWindow, countAt) ?? 0), 0, most);
        for (var i = 0; i < count; i++)
        {
            var at = first + (i * size);
            if (GameUi.Number(MemberWindow, at + 1) is { } state && GameUi.Number(MemberWindow, at + 5) is { } job && GameUi.Number(MemberWindow, at + 6) is { } level)
                members.Add(new SquadronMember(i, (int)job, (int)level, (state & selectedBit) != 0));
        }

        return members;
    }

    private static unsafe void ShowVariantWindow() => AgentModule.Instance()->GetAgentByInternalId(AgentId.VVDFinder)->Show();

    private static unsafe void OpenTrust(uint duty) => RaptureAtkModule.Instance()->OpenDawn(duty);

    private static unsafe bool IsTrustReady() => AgentDawn.Instance()->IsAddonReady() && AgentDawn.Instance()->Data != null;

    private static unsafe uint SelectedTrustDuty()
    {
        if (!IsTrustReady())
            return 0;
        ref var content = ref AgentDawn.Instance()->Data->ContentData;
        return content.SelectedContentEntry < content.ContentEntries.Length ? content.ContentEntries[content.SelectedContentEntry].ContentFinderConditionId : 0;
    }

    private static unsafe List<TrustMember> ReadScionsHere() => ReadScions(AgentDawn.Instance()->Data->MemberData.CurrentMembersIndex);

    /// <summary>Every expansion has its own list. Whoever is in several of them counts once.</summary>
    private static unsafe List<TrustMember> ReadAllScions()
    {
        var lists = AgentDawn.Instance()->Data->MemberData.MemberCounts.Length;
        return [.. Enumerable.Range(0, lists).SelectMany(x => ReadScions((byte)x)).GroupBy(x => x.Name).Select(x => x.MaxBy(y => y.Level)!)];
    }

    private static unsafe List<TrustMember> ReadScions(byte list)
    {
        ref var data = ref AgentDawn.Instance()->Data->MemberData;
        var members = data.GetMembers(list);
        var found = new List<TrustMember>();
        for (var i = 0; members != null && i < data.GetMemberCount(list); i++)
        {
            var member = members[i];
            var name = Marshal.PtrToStringUTF8((nint)member.Name.StringPtr.Value) ?? "";
            if (name.Length > 0 && member.Level > 0)
                found.Add(new TrustMember(i, member.MemberId, name, member.ClassJob, member.Level, member.MaxExp == 0));
        }

        return found;
    }

    private static unsafe void ClearTrustParty() => AgentDawn.Instance()->Data->PartyData.ClearParty();

    private static unsafe bool AddScion(int index)
    {
        ref var data = ref *AgentDawn.Instance()->Data;
        var member = data.MemberData.GetMembers(data.MemberData.CurrentMembersIndex) + index;
        return data.PartyData.CanAddMember((byte)index, member) && data.PartyData.AddMember((byte)index, member);
    }

    private static unsafe void ShowTrustParty() => AgentDawn.Instance()->UpdateAddon();

    private static unsafe void UseGameTrustParty()
    {
        if (!AgentDawn.Instance()->Data->PartyData.IsFull())
            AgentDawn.Instance()->SetupDefaultParty();
    }

    private static unsafe bool IsTrustPartyFull() => IsTrustReady() && AgentDawn.Instance()->Data->PartyData.IsFull();

    private static unsafe void RegisterTrust() => AgentDawn.Instance()->RegisterForDuty();
}
