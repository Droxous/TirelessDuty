using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;
using TirelessDuty.Plugins;

namespace TirelessDuty.Game;

/// <summary>Every duty and roulette of the Duty Finder that can be played here.</summary>
internal sealed class Catalog
{
    private const byte InstanceContentLink = 1;

    public static bool IsQuestDone(uint quest) => QuestManager.IsQuestComplete(quest);

    /// <summary>The missions of a squadron, in the order of its window. The zero is one that has no dungeon of its own here.</summary>
    private static readonly uint[] SquadronMissions = [1245, 1039, 1041, 1042, 1330, 1331, 0, 160, 349, 362, 188, 1064, 1066, 430, 510];

    /// <summary>The variant dungeons, in the order of their window.</summary>
    private static readonly uint[] VariantDungeons = [1069, 1137, 1176, 1315];

    /// <summary>The lessons of the Hall of the Novice, in the order of the Tutorial sheet.</summary>
    private static readonly uint[] LessonRooms =
        [535, 537, 538, 539, 540, 541, 542, 543, 544, 545, 546, 547, 548, 549, 550, 551, 552, 1127, 1128, 1129];

    private const int TacticalLevel = 49;

    private readonly Dictionary<uint, uint> quests = [];
    private readonly Dictionary<uint, DutyInfo> duties = [];
    private readonly Dictionary<uint, uint> instances = [];
    private readonly Dictionary<byte, RouletteInfo> roulettes = [];

    /// <summary>The quest that opens each duty, by its instance.</summary>
    private readonly Dictionary<uint, uint> openers = [];

    /// <summary>The place of each roulette in the list of bonuses for a role.</summary>
    private readonly Dictionary<byte, int> bonuses = [];

    public Catalog()
    {
        var dawn = Svc.Data.GetExcelSheet<DawnContent>();
        var participants = Svc.Data.GetSubrowExcelSheet<DawnContentParticipable>();
        var supported = dawn.Where(x => participants.HasRow(x.RowId) && participants.GetSubrowCount(x.RowId) > 1).Select(x => x.Content.RowId).ToHashSet();
        var trusted = dawn.Where(x => x.Unknown13).Select(x => x.Content.RowId).ToHashSet();
        foreach (var row in Svc.Data.GetExcelSheet<VVDData>())
            this.quests[row.ContentFinderCondition.RowId] = row.UnlockQuest.RowId;

        foreach (var row in Svc.Data.GetExcelSheet<ContentFinderCondition>())
        {
            var name = row.Name.ExtractText();
            if (row.TerritoryType.RowId == 0 || name.Length == 0 || row.PvP)
                continue;

            var members = row.ContentMemberType.Value;
            var parties = Math.Max((int)members.PartyCount, 1);
            var kind = row.ContentType.RowId switch
            {
                2 => DutyKind.Dungeon,
                3 => DutyKind.Guildhest,
                4 => DutyKind.Trial,
                5 or 28 => parties > 1 ? DutyKind.AllianceRaid : DutyKind.Raid,
                37 => DutyKind.AllianceRaid,
                20 when LessonRooms.Contains(row.TerritoryType.RowId) => DutyKind.Lesson,
                30 when VariantDungeons.Contains(row.TerritoryType.RowId) => DutyKind.Variant,
                40 => DutyKind.Crucible,
                21 when DeepDungeonFloors.Find(row.RowId) is not null => DutyKind.DeepDungeon,
                _ => DutyKind.Other,
            };
            // These have their own ways in.
            var ownWay = kind is DutyKind.Lesson or DutyKind.Variant or DutyKind.Crucible or DutyKind.DeepDungeon;
            if (kind == DutyKind.Other || !ownWay && (row.ContentLinkType != InstanceContentLink || !row.IsInDutyFinder))
                continue;

            if (row.ContentLinkType == InstanceContentLink)
                this.instances[row.RowId] = row.Content.RowId;
            if (kind == DutyKind.DeepDungeon)
                this.quests[row.RowId] = row.UnlockCriteria.RowId;
            this.duties[row.RowId] = new DutyInfo(row.RowId, row.TerritoryType.RowId, char.ToUpperInvariant(name[0]) + name[1..], kind)
            {
                RequiredLevel = row.ClassJobLevelRequired,
                RequiredItemLevel = row.ItemLevelRequired,
                PartySize = Math.Max((int)members.MembersPerParty, 1),
                Parties = parties,
                Tanks = members.TanksPerParty,
                Healers = members.HealersPerParty,
                HasSupport = supported.Contains(row.RowId),
                HasTrust = trusted.Contains(row.RowId) && row.ClassJobLevelRequired >= Leveling.FirstTrustLevel,
                SquadronIndex = Array.IndexOf(SquadronMissions, row.TerritoryType.RowId),
                IsHighEnd = row.HighEndDuty || row.ContentType.RowId is 28 or 37,
                AllowsUnrestricted = row.AllowUndersized,
                Order = row.SortKey,
            };
        }

        foreach (var row in Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ContentRoulette>())
        {
            var name = row.Name.ExtractText();
            if (row.RowId is 0 or > byte.MaxValue || name.Length == 0 || !row.IsInDutyFinder || row.IsPvP || row.IsGoldSaucer)
                continue;

            this.bonuses[(byte)row.RowId] = (int)row.ContentRouletteRoleBonus.RowId;
            var members = row.ContentMemberType.Value;
            this.roulettes[(byte)row.RowId] = new RouletteInfo((byte)row.RowId, name)
            {
                RequiredLevel = row.RequiredLevel,
                RequiredItemLevel = row.ItemLevelRequired,
                PartySize = Math.Max((int)members.MembersPerParty, 1),
                Tanks = members.TanksPerParty,
                Healers = members.HealersPerParty,
                Order = row.SortKey,
            };
        }

        foreach (var row in Svc.Data.GetExcelSheet<Quest>())
        {
            if (row.InstanceContentUnlock.RowId != 0)
                this.openers.TryAdd(row.InstanceContentUnlock.RowId, row.RowId);
        }

        this.Duties = [.. this.duties.Values.OrderBy(x => x.Kind).ThenBy(x => x.RequiredLevel).ThenBy(x => x.Order)];
        this.Roulettes = [.. this.roulettes.Values.OrderBy(x => x.Order)];
    }

    public IReadOnlyList<DutyInfo> Duties { get; }

    public IReadOnlyList<RouletteInfo> Roulettes { get; }

    public DutyInfo? Duty(uint id) => this.duties.GetValueOrDefault(id);

    public DutyInfo? DutyIn(uint territory) => this.Duties.FirstOrDefault(x => x.TerritoryId == territory);

    /// <param name="instance">A row of the InstanceContent sheet.</param>
    public DutyInfo? DutyOf(uint instance) => this.Duties.FirstOrDefault(x => this.instances.GetValueOrDefault(x.Id) == instance && instance != 0);

    public RouletteInfo? Roulette(uint id) => id <= byte.MaxValue ? this.roulettes.GetValueOrDefault((byte)id) : null;

    public string Name(PlanEntry entry) => entry.IsWeekly ? "This week's tomestones" : entry.IsLeveling
        ? LevelingName(entry)
        : DeepDungeonFloors.RangeOf(entry) is { } floors && floors.To != floors.From ? $"{this.Duty(entry.Id)?.Name} to floor {floors.To.Last}"
        : (entry.IsRoulette ? this.Roulette(entry.Id)?.Name : this.Duty(entry.Id)?.Name) ?? "Unknown duty";

    /// <summary>Whole texts, so that they can be translated.</summary>
    private static string LevelingName(PlanEntry entry) => (entry.Mode == EntryMode.Trust, entry.AllJobs, entry.UntilLevel) switch
    {
        (false, false, 0) => "Leveling",
        (false, true, 0) => "Leveling of all jobs",
        (false, false, var level) => $"Leveling to level {level}",
        (false, true, var level) => $"Leveling of all jobs to level {level}",
        (true, false, 0) => "Trust leveling",
        (true, true, 0) => "Trust leveling of all jobs",
        (true, false, var level) => $"Trust leveling to level {level}",
        (true, true, var level) => $"Trust leveling of all jobs to level {level}",
    };

    /// <summary>Counts from 0, in the window of the variant dungeons.</summary>
    public static int VariantIndex(DutyInfo duty) => Array.IndexOf(VariantDungeons, duty.TerritoryId);

    /// <summary>The row of the Tutorial sheet.</summary>
    public static int LessonIndex(DutyInfo duty) => Array.IndexOf(LessonRooms, duty.TerritoryId);

    /// <summary>What isn't known is left to the game, which says it at the door.</summary>
    public bool IsUnlocked(DutyInfo duty) => duty.Kind switch
    {
        DutyKind.Variant or DutyKind.DeepDungeon => !this.quests.TryGetValue(duty.Id, out var quest) || quest == 0 || QuestManager.IsQuestComplete(quest),
        DutyKind.Lesson or DutyKind.Crucible => true,
        _ => !this.instances.TryGetValue(duty.Id, out var instance) || UIState.IsInstanceContentUnlocked(instance),
    };

    /// <summary>The quest that has to be done for it, or null when it isn't known.</summary>
    public Quest? OpenerOf(DutyInfo duty)
    {
        var quest = duty.Kind is DutyKind.Variant or DutyKind.DeepDungeon ? this.quests.GetValueOrDefault(duty.Id) :
            this.instances.TryGetValue(duty.Id, out var instance) ? this.openers.GetValueOrDefault(instance) : 0;
        return quest == 0 ? null : Svc.Data.GetExcelSheet<Quest>().GetRowOrDefault(quest);
    }

    /// <summary>The role that gets a bonus in this roulette now.</summary>
    public RoleNeed NeedFor(byte roulette) => DutyFinder.NeedFor(this.bonuses.GetValueOrDefault(roulette));

    /// <summary>Adds the gearset to an entry that leaves the choice open. It stays as it is when nothing fits better.</summary>
    /// <param name="unfit">Gearsets that didn't work.</param>
    public PlanEntry Fit(PlanEntry entry, IReadOnlySet<int>? unfit = null)
    {
        if (entry is { IsLeveling: true, AllJobs: true })
            return NextJob(entry, unfit) is { } set ? entry with { Gearset = set.Gearset } : entry;
        if (entry is { IsRoulette: true, AsNeeded: true } && this.Roulette(entry.Id) is { } roulette && Player.PartySize <= 1)
        {
            // In a party the others count on the role that is there.
            return JobChoice.ForRole(Gearsets.Sets().Where(x => unfit?.Contains(x.Gearset) != true), this.NeedFor(roulette.Id), roulette.RequiredLevel, roulette.RequiredItemLevel, Gearsets.Current) is { } fitting
                ? entry with { Gearset = fitting.Gearset }
                : entry;
        }

        return entry;
    }

    /// <summary>The next job for leveling with all of them, or null when all are done.</summary>
    public static JobSet? NextJob(PlanEntry entry, IReadOnlySet<int>? unfit = null) =>
        JobChoice.ForLeveling(Gearsets.Sets().Where(x => unfit?.Contains(x.Gearset) != true), Math.Min(entry.UntilLevel > 0 ? entry.UntilLevel : int.MaxValue, Player.MostLevel), entry.Order, Gearsets.Current);

    /// <summary>All lessons with a job for each role, in order. The tactical ones are the same for everyone, so they come once.</summary>
    /// <param name="onlyNow">Only with the job that is worn.</param>
    public List<PlanEntry> LessonPlan(bool onlyNow)
    {
        var own = new JobSet(Gearsets.Current, Player.JobId, Player.Level, 0);
        // The best gearset of each role. Gear doesn't matter much, since the level is lowered.
        IEnumerable<JobSet> sets = onlyNow ? [own] : Gearsets.Sets().Prepend(own).Where(x => x.Gearset > 0).OrderByDescending(x => x.Level >= TacticalLevel).ThenBy(x => x.Gearset != Gearsets.Current);
        var rooms = new HashSet<uint>();
        var plan = new List<PlanEntry>();
        foreach (var group in sets.GroupBy(x => JobGroups.RoleOf(x.Job) is var role && role is JobRole.Tank or JobRole.Healer ? role : JobRole.Melee).ToList())
        {
            // The newest jobs only have the tactical ones.
            var (set, lessons) = group.Select(x => (Set: x, Lessons: this.PlayableLessons(x))).OrderByDescending(x => x.Lessons.Count).First();
            plan.AddRange(lessons.Where(x => Lessons.KindOf(x.TerritoryId) != LessonKind.Tactical || rooms.Add(x.TerritoryId))
                .Select(x => PlanEntry.Duty(x.Id, EntryMode.Lesson) with { Gearset = onlyNow ? 0 : set.Gearset }));
        }

        // The ones for everyone come last, as they need the highest level.
        return [.. plan.OrderBy(x => Lessons.KindOf(this.duties[x.Id].TerritoryId) == LessonKind.Tactical)];
    }

    private List<DutyInfo> PlayableLessons(JobSet set)
    {
        var rooms = LessonsFor(set.Job, set.Level).Where(x => x >= 0 && x < LessonRooms.Length).Select(x => (uint)LessonRooms[x]);
        return [.. rooms.Select(room => this.duties.Values.FirstOrDefault(x => x.Kind == DutyKind.Lesson && x.TerritoryId == room)).OfType<DutyInfo>().Where(x => x.RequiredLevel <= set.Level)];
    }

    /// <summary>The lessons for the job the character has now.</summary>
    public static IReadOnlyList<int> LessonsFor(uint job, int level)
    {
        // The newer jobs have no lessons.
        IEnumerable<uint> rows = job switch
        {
            1 or 3 or 19 or 21 or 32 => Svc.Data.GetExcelSheet<TutorialTank>().Select(x => x.Objective.RowId),
            6 or 24 or 28 or 33 => Svc.Data.GetExcelSheet<TutorialHealer>().Select(x => x.Objective.RowId),
            2 or 4 or 5 or 7 or 20 or 22 or 23 or 25 or 26 or 27 or 29 or 30 or 31 => Svc.Data.GetExcelSheet<TutorialDPS>().Select(x => x.Objective.RowId),
            _ => [],
        };
        if (level >= TacticalLevel && JobGroups.RoleOf(job) != JobRole.None)
            rows = rows.Concat(Svc.Data.GetExcelSheet<TutorialGimmick>().Select(x => x.Objective.RowId));
        return [.. rows.Select(x => (int)x).Distinct()];
    }

    /// <summary>Why this can't be queued for now, or null.</summary>
    public string? FindProblem(PlanEntry entry)
    {
        if (!Player.IsLoggedIn)
            return "You aren't logged in.";
        if (entry.UntilCollected && !GlamourLog.IsAvailable)
            return "GlamourLog isn't installed, and only it knows what is missing.";
        if (entry.IsOpen && Player.PartySize > 1)
            return "A duty with NPCs is only for one player. Leave the party first.";
        // The gearset decides about the job and the level, so the rest is looked at once it is worn.
        if (entry.Gearset > 0 && !Gearsets.IsWorn(entry.Gearset))
            return Gearsets.Exists(entry.Gearset) ? null : $"There is no gearset {entry.Gearset}.";
        if (entry.IsLeveling)
        {
            return Player.Role == JobRole.None ? "Change to a combat job first." :
                Player.Level < Leveling.FirstLevel ? "Your level is too low for this kind of leveling." : null;
        }

        if (entry.IsWeekly)
        {
            return Player.Role == JobRole.None ? "Change to a combat job first." :
                Player.WeeklyTomestones.Most <= 0 ? "There are no limited tomestones for you yet." :
                Player.Level < Player.MostLevel ? "The limited tomestones need a job at the highest level." : null;
        }

        if (entry.IsRoulette && JobGroups.IsLimited(Player.JobId))
            return "Your job can't take part in roulettes.";
        if (entry.IsRoulette)
            return this.Roulette(entry.Id) is { } roulette ? QueueRules.FindProblem(roulette, Player.Facts(true)) : "This roulette doesn't exist anymore.";
        return this.Duty(entry.Id) is { } duty ? this.FindProblem(duty, entry.Mode) : "This duty doesn't exist anymore.";
    }

    private string? FindProblem(DutyInfo duty, EntryMode mode) =>
        QueueRules.FindProblem(duty, mode, Player.Facts(this.IsUnlocked(duty))) ??
        (duty.Kind == DutyKind.Lesson && !LessonsFor(Player.JobId, Player.Level).Contains(LessonIndex(duty)) ? $"{duty.Name} isn't for your job." : null) ??
        (mode == EntryMode.Squadron && Places.OwnCompany is null ? "You aren't in a Grand Company, so you have no squadron." : null);

    public static unsafe bool HasBonus(byte roulette) => FFXIVClientStructs.FFXIV.Client.Game.UI.InstanceContent.Instance()->IsRouletteIncomplete(roulette);
}
