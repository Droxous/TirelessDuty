using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using TirelessDuty.Core;
using TirelessDuty.Driving;

namespace TirelessDuty.Game;

/// <summary>The character and their party.</summary>
internal static unsafe class Player
{
    private const uint RepairAction = 6;
    private const uint MateriaAction = 14;
    private const uint DismountAction = 23;
    private const uint FullCondition = 30000;

    /// <summary>An enemy farther from an NPC than this isn't the one it fights.</summary>
    private const float FightReach = 30;

    /// <summary>Conditions in which the character can't act.</summary>
    private static readonly ConditionFlag[] Busy =
    [
        ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene,
        ConditionFlag.WatchingCutscene78, ConditionFlag.Occupied, ConditionFlag.Occupied30, ConditionFlag.Occupied33, ConditionFlag.Occupied38,
        ConditionFlag.Occupied39, ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent, ConditionFlag.OccupiedSummoningBell,
        ConditionFlag.Unconscious,
    ];

    public static bool IsLoggedIn => Svc.ClientState.IsLoggedIn && Svc.Objects.LocalPlayer is not null;

    public static bool IsLoading => Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51] || Svc.Objects.LocalPlayer is null;

    /// <summary>In a cast outside a fight something is being used, so walking would cancel it.</summary>
    public static bool IsReady => Svc.Objects.LocalPlayer is not null && !Busy.Any(x => Svc.Condition[x]) &&
        (Svc.Condition[ConditionFlag.InCombat] || !Svc.Condition[ConditionFlag.Casting] && !Svc.Condition[ConditionFlag.Casting87]);

    public static bool InDuty => Svc.Condition[ConditionFlag.BoundByDuty] || Svc.Condition[ConditionFlag.BoundByDuty56] || Svc.Condition[ConditionFlag.BoundByDuty95];

    public static bool InCutscene => Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Svc.Condition[ConditionFlag.WatchingCutscene] || Svc.Condition[ConditionFlag.WatchingCutscene78];

    public static bool InCombat => Svc.Condition[ConditionFlag.InCombat];

    public static bool IsDead => Svc.Condition[ConditionFlag.Unconscious];

    public static Vector3 Position => Svc.Objects.LocalPlayer?.Position ?? default;

    public static uint JobId => Svc.Objects.LocalPlayer?.ClassJob.RowId ?? 0;

    public static JobRole Role => JobGroups.RoleOf(JobId);

    public static int Level => Svc.PlayerState.Level;

    public static int ItemLevel => UIState.Instance()->CurrentItemLevel;

    /// <summary>What the player's version of the game allows.</summary>
    public static int MostLevel => PlayerState.Instance()->MaxLevel is > 0 and var most ? most : int.MaxValue;

    /// <summary>The limited tomestones of this week, and how many there can be.</summary>
    public static (int Have, int Most) WeeklyTomestones =>
        (InventoryManager.Instance()->GetWeeklyAcquiredTomestoneCount(), InventoryManager.GetLimitedTomestoneWeeklyLimit());

    /// <summary>Everything the job has earned so far, over all levels.</summary>
    public static long Experience
    {
        get
        {
            if (Svc.PlayerState.ClassJob.ValueNullable is not { } job)
                return 0;
            var levels = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ParamGrow>();
            long sum = Svc.PlayerState.GetClassJobExperience(job);
            for (var level = 1u; level < Level; level++)
                sum += levels.GetRowOrDefault(level)?.ExpToNext ?? 0;
            return sum;
        }
    }

    public static bool IsRested => AgentHUD.Instance()->ExpRestedExperience > 0;

    public static uint CurrentDuty => GameMain.Instance()->CurrentContentFinderConditionId;

    /// <summary>Until the game ends the duty. Null when it doesn't say.</summary>
    public static float? DutySecondsLeft
    {
        get
        {
            var director = FFXIVClientStructs.FFXIV.Client.Game.Event.EventFramework.Instance()->GetContentDirector();
            return director == null || director->ContentTimeLeft <= 0 ? null : director->ContentTimeLeft;
        }
    }

    public static int FreeSlots => (int)InventoryManager.Instance()->GetEmptySlotsInBag();

    public static int PartySize => Facts(true).PartySize;

    public static PlayerFacts Facts(bool isUnlocked)
    {
        var leads = true;
        JobRole[] party = [.. Svc.Party.Select(x => JobGroups.RoleOf(x.ClassJob.RowId))];
        if (party.Length > 1)
            leads = GroupManager.Instance()->MainGroup.IsEntityIdPartyLeader(Svc.Objects.LocalPlayer?.EntityId ?? 0);
        return new PlayerFacts
        {
            Level = Level,
            ItemLevel = ItemLevel,
            Role = Role,
            Party = party,
            LeadsParty = leads,
            IsUnlocked = isUnlocked,
        };
    }

    /// <summary>The other players of the party.</summary>
    public static List<Companion> Companions()
    {
        var own = Svc.Objects.LocalPlayer?.EntityId ?? 0;
        // Duty Support's NPCs aren't in this list.
        return [.. Svc.Party.Where(x => x.EntityId != own && x.ContentId != 0 && x.Territory.RowId == Svc.ClientState.TerritoryType)
            .Select(x => new Companion(x.GameObject?.GameObjectId ?? x.EntityId, JobGroups.RoleOf(x.ClassJob.RowId), x.GameObject?.Position ?? x.Position, x.CurrentHP > 0)
            {
                Health = x.MaxHP > 0 ? (float)x.CurrentHP / x.MaxHP : 1,
                Mana = x.MaxMP > 0 ? (float)x.CurrentMP / x.MaxMP : 1,
            })];
    }

    /// <summary>The game's NPCs that came along: Duty Support, Trust or a squadron.</summary>
    public static List<Companion> Npcs()
    {
        var ids = Svc.Buddies.Select(x => x.EntityId).ToHashSet();
        var npcs = Svc.Objects.OfType<IBattleNpc>().Where(x => ids.Contains(x.EntityId) || x.BattleNpcKind == BattleNpcSubKind.NpcPartyMember).ToList();
        if (npcs.Count == 0)
            return [];
        var fights = World.Enemies(100).Where(x => x.StatusFlags.HasFlag(StatusFlags.InCombat)).Select(x => x.Position).ToList();
        return [.. npcs.Select(x => new Companion(x.GameObjectId, JobGroups.RoleOf(x.ClassJob.RowId), x.Position, !x.IsDead)
        {
            Health = x.MaxHp > 0 ? (float)x.CurrentHp / x.MaxHp : 1,
            IsFighting = !x.IsDead && fights.Any(y => Vector3.Distance(x.Position, y) <= FightReach),
        })];
    }

    /// <summary>The condition of the most worn piece of gear, in percent. Only zero when it is broken.</summary>
    public static int WorstGear()
    {
        var worn = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || !worn->IsLoaded)
            return 100;

        var worst = FullCondition;
        for (var i = 0; i < worn->Size; i++)
        {
            var item = worn->GetInventorySlot(i);
            if (item != null && item->ItemId != 0)
                worst = Math.Min(worst, item->Condition);
        }

        return (int)(((worst * 100) + FullCondition - 1) / FullCondition);
    }

    public static bool IsMounted => Svc.Condition[ConditionFlag.Mounted];

    public static void OpenRepair() => UseGeneral(RepairAction);

    public static void OpenMateria() => UseGeneral(MateriaAction);

    public static void Dismount() => UseGeneral(DismountAction);

    private static void UseGeneral(uint action) => ActionManager.Instance()->UseAction(ActionType.GeneralAction, action);
}
