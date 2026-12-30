using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace TirelessDuty.Driving;

/// <summary>What the character sees in a duty.</summary>
internal sealed class World(BossMod bossMod) : IPathWorld
{
    /// <summary>The ranks the game gives bosses.</summary>
    private static readonly byte[] BossRanks = [2, 6];

    private readonly Dictionary<uint, bool> bosses = [];

    public Vector3 Position => Player.Position;

    public uint JobId => Player.JobId;

    public bool InCombat => Player.InCombat;

    public bool InBossFight => this.InCombat && Enemies(60).Any(x => x.StatusFlags.HasFlag(StatusFlags.InCombat) && this.IsBoss(x));

    public int Attackers => Enemies(60).Count(x => x.StatusFlags.HasFlag(StatusFlags.InCombat));

    public bool IsReady => Player.IsReady;

    public bool IsDead => Player.IsDead;

    public bool HasFlag(string name) => Enum.TryParse<ConditionFlag>(name, true, out var flag) && Svc.Condition[flag];

    public unsafe int CountItem(uint itemId) => InventoryManager.Instance()->GetInventoryItemCount(itemId);

    public bool IsWindowOpen(string name) => GameUi.IsOpen(name);

    public int EnemiesWithin(float radius) => Enemies(radius).Count();

    public float Health => Svc.Objects.LocalPlayer is { MaxHp: > 0 } own ? (float)own.CurrentHp / own.MaxHp : 1;

    /// <summary>Comes from the list, or from the vote in the duty.</summary>
    public int Route { get; set; }

    public float HealthOf(uint baseId, int count) => Svc.Objects.OfType<ICharacter>().Where(x => x.BaseId == baseId && x.MaxHp > 0)
        .OrderBy(x => Vector3.Distance(x.Position, Player.Position)).Take(count).Select(x => (float)x.CurrentHp / x.MaxHp).DefaultIfEmpty(1).Min();

    public unsafe bool IsBlocked(string type, ulong id)
    {
        var layout = LayoutWorld.Instance()->ActiveLayout;
        return Enum.TryParse<InstanceType>(type, true, out var kind) && layout != null &&
               layout->InstancesByType.TryGetValue(kind, out var instances, false) && instances.Value != null &&
               instances.Value->TryGetValue(id, out var wall, false) && wall.Value != null && wall.Value->IsColliderActive();
    }

    public unsafe int? Objective(int index)
    {
        var director = EventFramework.Instance()->GetContentDirector();
        if (director == null)
            return null;
        var objectives = director->GetDirectorTodos();
        return objectives != null && index >= 0 && index < objectives->Count ? (*objectives)[index].CurrentCount : null;
    }

    public unsafe uint ActionStatus(string type, uint id) =>
        Enum.TryParse<ActionType>(type, true, out var kind) ? ActionManager.Instance()->GetActionStatus(kind, id) : uint.MaxValue;

    public unsafe WorldObject? Find(uint baseId)
    {
        if (Closest(Svc.Objects.Where(x => x.BaseId == baseId)) is not { } found)
            return null;
        var native = (GameObject*)found.Address;
        return new WorldObject(found.Position, found.IsTargetable, native->EventState, native->NamePlateIconId);
    }

    public bool IsBoss(IBattleNpc npc)
    {
        if (this.bosses.TryGetValue(npc.BaseId, out var boss))
            return boss;
        var ranked = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.BNpcBase>().GetRowOrDefault(npc.BaseId) is { } row && BossRanks.Contains(row.Rank);
        return this.bosses[npc.BaseId] = ranked || bossMod.Knows(npc.BaseId);
    }

    /// <summary>Whom the character fights, or the strongest of them. Null outside of fights.</summary>
    public static IBattleNpc? Opponent() => Enemies(60).Where(x => x.StatusFlags.HasFlag(StatusFlags.InCombat)).MaxBy(x => x.MaxHp);

    /// <summary>Enemies that can be attacked, the closest first.</summary>
    public static IEnumerable<IBattleNpc> Enemies(float radius)
    {
        var here = Player.Position;
        return Svc.Objects.OfType<IBattleNpc>()
            .Where(x => x is { IsDead: false, IsTargetable: true } && x.StatusFlags.HasFlag(StatusFlags.Hostile) &&
                        Vector3.Distance(x.Position, here) - x.HitboxRadius <= radius)
            .OrderBy(x => Vector3.Distance(x.Position, here));
    }

    public static IGameObject? Closest(IEnumerable<IGameObject> objects)
    {
        var here = Player.Position;
        return objects.OrderByDescending(x => x.IsTargetable).ThenBy(x => Vector3.Distance(x.Position, here)).FirstOrDefault();
    }

    /// <summary>The closest object that does this when it is used.</summary>
    public static unsafe uint? FindByEvent(uint eventId) => Closest(Svc.Objects.Where(x =>
    {
        var handler = ((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)x.Address)->EventHandler;
        return x.IsTargetable && handler != null && handler->Info.EventId.Id == eventId;
    }))?.BaseId;
}
