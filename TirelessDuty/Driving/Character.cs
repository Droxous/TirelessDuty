using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace TirelessDuty.Driving;

/// <summary>What the character does in a duty.</summary>
internal sealed partial class Character(Navigation navigation, BossMod bossMod, Rotation rotation, World world) : IPathActions
{
    private bool walksForward;
    private const uint AutoAttack = 1;
    private const uint JumpAction = 2;
    private const float Reach = 3;
    private const float SeesObjects = 60;
    private const float SeesCoffers = 40;

    private static readonly TimeSpan Again = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan CofferLimit = TimeSpan.FromSeconds(15);

    private readonly HashSet<ulong> opened = [];
    private ulong wanted;
    private DateTime wantedSince;
    private DateTime nextUse;
    private DateTime nextAttack;

    public WalkState WalkTo(Vector3 point, float within) => navigation.WalkTo(point, within);

    public bool IsSearching => navigation.IsSearching;

    public void StopWalking() => navigation.Stop();

    public bool Interact(IReadOnlyList<uint> baseIds)
    {
        var here = Player.Position;
        var found = World.Closest(Svc.Objects.Where(x => x.IsTargetable && baseIds.Contains(x.BaseId) && Vector3.Distance(x.Position, here) <= SeesObjects));
        if (found is null)
            return false;
        this.TryUse(found);
        return true;
    }

    public void RebuildMap() => navigation.RebuildMap();

    public bool OpenCoffer(float radius)
    {
        var here = Player.Position;
        var coffer = World.Closest(Svc.Objects.Where(x => x.ObjectKind == ObjectKind.Treasure && x.IsTargetable && !this.opened.Contains(x.GameObjectId) &&
                                                          Vector3.Distance(x.Position, here) <= radius && !IsOpenCoffer(x)));
        if (coffer is null)
            return false;
        if (coffer.GameObjectId != this.wanted)
            (this.wanted, this.wantedSince) = (coffer.GameObjectId, DateTime.UtcNow);
        // One that can't be reached doesn't stop everything.
        if (this.TryUse(coffer) || DateTime.UtcNow - this.wantedSince > CofferLimit)
            this.opened.Add(coffer.GameObjectId);
        return true;
    }

    /// <summary>All that a finished duty left behind.</summary>
    public bool OpenLastCoffers() => this.OpenCoffer(SeesCoffers);

    public bool Engage(float radius)
    {
        if (World.Enemies(radius).FirstOrDefault() is not { } enemy)
            return false;
        this.Attack(enemy);
        return true;
    }

    /// <summary>Walks up to this enemy and attacks it.</summary>
    public WalkState Attack(IBattleNpc enemy)
    {
        if (Svc.Targets.Target?.GameObjectId != enemy.GameObjectId)
            Svc.Targets.Target = enemy;
        var state = navigation.WalkTo(enemy.Position, enemy.HitboxRadius + Reach - 0.5f);
        if (state == WalkState.Arrived && DateTime.UtcNow >= this.nextAttack)
        {
            this.nextAttack = DateTime.UtcNow + Again;
            UseGeneral(AutoAttack);
        }

        return state;
    }

    public void Target(uint baseId)
    {
        if (World.Closest(Svc.Objects.Where(x => x.IsTargetable && x.BaseId == baseId)) is { } found)
            Svc.Targets.Target = found;
    }

    public void SetRotation(bool on) => rotation.Set(on);

    public void SetDodging(bool on) => bossMod.Allow(on);

    public void WalkForward(bool on)
    {
        if (on == this.walksForward)
            return;
        this.walksForward = on;
        Run(on);
    }

    /// <summary>Stands still for a pause, and walks on afterwards.</summary>
    public void Rest(bool on)
    {
        if (this.walksForward)
            Run(!on);
    }

    private static void Run(bool on)
    {
        if (Svc.ClientState.IsLoggedIn)
            GameChat.Send(on ? "/automove on" : "/automove off");
    }

    public void Jump() => UseGeneral(JumpAction);

    public void SendCommand(string command)
    {
        // Those of plugins first. What is left belongs to the game: the allowed ones are actions and gestures.
        if (PathCommands.IsAllowed(command) && !Svc.Commands.ProcessCommand(command) && IsGameCommand(command))
            GameChat.Send(command);
    }

    public bool AnswerYesNo(bool yes) => GameUi.Answer(yes);

    public bool PickOption(int index) => GameUi.Send("SelectString", index) || GameUi.Send("SelectIconString", index);

    /// <summary>Walks up to an object and uses it. Returns true in the moment it is used.</summary>
    public unsafe bool TryUse(IGameObject target)
    {
        if (navigation.WalkTo(target.Position, target.HitboxRadius + Reach - 1) != WalkState.Arrived && Vector3.Distance(target.Position, Player.Position) > Reach + target.HitboxRadius)
            return false;
        navigation.Stop();
        if (DateTime.UtcNow < this.nextUse || !Player.IsReady)
            return false;
        this.nextUse = DateTime.UtcNow + Again;
        TargetSystem.Instance()->InteractWithObject((GameObject*)target.Address, false);
        return true;
    }

    public static unsafe bool IsOpenCoffer(IGameObject coffer)
    {
        if (coffer.ObjectKind != ObjectKind.Treasure)
            return false;
        var flags = ((FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure*)coffer.Address)->Flags;
        return flags.HasFlag(FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure.TreasureFlags.Opened) ||
               flags.HasFlag(FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure.TreasureFlags.FadedOut);
    }

    private static unsafe void UseGeneral(uint id) => ActionManager.Instance()->UseAction(ActionType.GeneralAction, id);

    private static bool IsGameCommand(string command) =>
        command.Trim().Split(' ')[0].ToLowerInvariant() is "/ac" or "/action" or "/bow" or "/ebow" or "/kneel" or "/respect" or "/vpose" or "/s";
}
