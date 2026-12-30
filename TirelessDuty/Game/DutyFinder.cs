using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using TirelessDuty.Core;

namespace TirelessDuty.Game;

/// <summary>The game's own queue. Changes the Duty Finder settings only while it queues.</summary>
internal sealed unsafe class DutyFinder : IDisposable
{
    private const int CommenceButton = 8;
    private const uint DutySupportCommand = 91;
    private const string SupportWindow = "DawnStory";

    private readonly record struct Settings(bool Unrestricted, bool MinimumItemLevel, bool NoEcho, bool Explorer, bool LevelSync);

    private Settings? own;
    private PlanEntry? support;
    private DateTime supportUntil;
    private DateTime nextTry;

    public static ClientQueue State
    {
        get
        {
            // Duty Support asks with the same window, whatever its queue state is.
            if (GameUi.IsOpen(GameUi.DutyReady) && Info->QueueState != ContentsFinderQueueState.Accepted)
                return ClientQueue.Ready;
            return Info->QueueState switch
            {
                ContentsFinderQueueState.Pending => ClientQueue.Pending,
                ContentsFinderQueueState.Queued => ClientQueue.Queued,
                ContentsFinderQueueState.Ready => ClientQueue.Ready,
                ContentsFinderQueueState.Accepted => ClientQueue.Accepted,
                ContentsFinderQueueState.InContent => ClientQueue.InContent,
                _ => ClientQueue.None,
            };
        }
    }

    public static int PenaltyMinutes => (int)InstanceContent.Instance()->GetPenaltyRemainingInMinutes(0);

    /// <param name="kind">The number that the roulette has in the list of bonuses.</param>
    public static RoleNeed NeedFor(int kind)
    {
        var agent = AgentContentsFinder.Instance();
        return agent == null ? RoleNeed.Unknown : JobChoice.ReadNeed(System.Runtime.InteropServices.MemoryMarshal.AsBytes(agent->ContentRouletteRoleBonuses), kind);
    }

    private static ContentsFinderQueueInfo* Info => ContentsFinder.Instance()->GetQueueInfo();

    /// <param name="others">More duties to ask for along with it. Whichever comes up first is played.</param>
    public void Submit(PlanEntry entry, IReadOnlyList<uint> others)
    {
        switch (entry)
        {
            case { IsRoulette: true }:
                this.Apply(default);
                Info->QueueRoulette((byte)entry.Id);
                break;
            case { Mode: EntryMode.Support }:
                this.support = entry;
                this.supportUntil = DateTime.UtcNow.AddSeconds(10);
                break;
            default:
                this.Apply(new Settings { Unrestricted = entry.Mode == EntryMode.Unrestricted });
                uint[] ids = [entry.Id, .. others];
                fixed (uint* first = ids)
                    Info->QueueDuties(first, ids.Length);
                break;
        }
    }

    /// <summary>Duty Support has a window of its own, which takes a moment.</summary>
    public void Update()
    {
        if (this.support is not { } entry || DateTime.UtcNow < this.nextTry)
            return;
        this.nextTry = DateTime.UtcNow.AddMilliseconds(500);
        if (DateTime.UtcNow > this.supportUntil || State != ClientQueue.None)
        {
            this.support = null;
            return;
        }

        var agent = AgentDawnStory.Instance();
        if (!agent->IsAddonReady() || agent->Data == null)
        {
            if (AgentHUD.Instance()->IsMainCommandEnabled(DutySupportCommand))
                RaptureAtkModule.Instance()->OpenDawnStory(entry.Id);
            return;
        }

        ref var content = ref agent->Data->ContentData;
        if (content.SelectedContentEntry >= content.ContentEntries.Length || content.ContentEntries[content.SelectedContentEntry].ContentFinderConditionId != entry.Id)
        {
            RaptureAtkModule.Instance()->OpenDawnStory(entry.Id);
            return;
        }

        agent->RegisterForDuty();
        this.support = null;
    }

    public static void Accept() => GameUi.Send(GameUi.DutyReady, CommenceButton);

    public static void Withdraw() => Info->CancelQueue();

    /// <summary>Compares what is ready with what was asked for. Null when it is right or can't be told.</summary>
    public static string? FindPopProblem(PlanEntry entry, IReadOnlyList<uint> others)
    {
        if (entry.Mode is not (EntryMode.Matched or EntryMode.Unrestricted or EntryMode.DeepDungeon) || Info->QueueState != ContentsFinderQueueState.Ready)
            return null;

        var popped = Info->PoppedQueueEntry;
        // Which floors come up is up to the save.
        if (entry.Mode == EntryMode.DeepDungeon)
            return popped.ContentType == ContentsType.Regular && popped.Id != 0 ? DeepDungeonFloors.FindProblem(entry, popped.Id) : null;
        if (popped.ContentType == ContentsType.Regular && !entry.IsRoulette && popped.Id != 0 && popped.Id != entry.Id && !others.Contains(popped.Id))
            return "Another duty came up than the one that was asked for, so it wasn't accepted.";
        if (Info->PoppedContentIsUnrestrictedParty != (entry.Mode == EntryMode.Unrestricted))
        {
            return entry.Mode == EntryMode.Unrestricted
                ? "The duty came up without an unrestricted party, so it wasn't accepted."
                : "The duty came up as an unrestricted party, so it wasn't accepted.";
        }

        return Info->PoppedContentIsExplorerMode ? "The duty came up in explorer mode, so it wasn't accepted." : null;
    }

    public static string Describe()
    {
        var info = Info;
        if (info->QueueState != ContentsFinderQueueState.Queued)
            return "";
        var state = info->InfoState;
        var average = state.AverageWaitTime > 0 ? $", about {state.AverageWaitTime} min on average" : "";
        return $"Tanks {state.TanksFound}/{state.TanksNeeded}, healers {state.HealersFound}/{state.HealersNeeded}, damage {state.DPSFound}/{state.DPSNeeded}{average}";
    }

    /// <summary>Gives the player's own Duty Finder settings back.</summary>
    public void Finish()
    {
        this.support = null;
        GameUi.Close(SupportWindow);
        if (this.own is not { } settings)
            return;
        this.own = null;
        Set(settings);
    }

    public void Dispose() => this.Finish();

    private void Apply(Settings settings)
    {
        var finder = ContentsFinder.Instance();
        this.own ??= new Settings(finder->IsUnrestrictedParty, finder->IsMinimalIL, finder->IsSilenceEcho, finder->IsExplorerMode, finder->IsLevelSync);
        Set(settings);
    }

    private static void Set(Settings settings)
    {
        var finder = ContentsFinder.Instance();
        finder->IsUnrestrictedParty = settings.Unrestricted;
        finder->IsMinimalIL = settings.MinimumItemLevel;
        finder->IsSilenceEcho = settings.NoEcho;
        finder->IsExplorerMode = settings.Explorer;
        finder->IsLevelSync = settings.LevelSync;
    }
}
