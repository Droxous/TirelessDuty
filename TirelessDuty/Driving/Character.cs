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
    private const string MoveMode = "MoveMode";
    private static readonly TimeSpan FaceCounts = TimeSpan.FromSeconds(5);

    private bool walksForward;

    /// <summary>The way of moving that the player chose, while another one is on.</summary>
    private uint? moveMode;
    private DateTime facedAt;
    private const uint AutoAttack = 1;
    private const uint JumpAction = 2;
    private const float Reach = 3;
    private const float SeesObjects = 60;
    /// <summary>The game only opens a coffer from close by.</summary>
    private const float AtCoffer = 1;
    private const float OpensCoffer = 2.5f;
    private const float SameFloor = 10;

    /// <summary>One that the path leads to, or a boss left behind, needs no look at the way when it is as close as this.</summary>
    private const float CloseBy = 10;

    /// <summary>The way to any other may be this much longer than the straight line.</summary>
    private const float Winding = 1.5f;
    private const float MeasureAgain = 10;

    private static readonly TimeSpan Again = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan MeasurePause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan OpenAgain = TimeSpan.FromSeconds(1);

    private readonly CofferTries coffers = new();
    private readonly EnemyTries enemies = new();
    private readonly Dictionary<ulong, (Task<float?>? Way, Vector3 From, DateTime At)> ways = [];
    private ulong wanted;
    private DateTime soughtAt;
    private DateTime walkAgain;
    private string? news;
    private DateTime nextUse;
    private DateTime nextAttack;
    private DateTime engageAgain;
    private Vector3? engagedAround;

    public WalkState WalkTo(Vector3 point, float within) => navigation.WalkTo(point, within);

    public bool IsSearching => navigation.IsSearching;

    public bool IsMapGrowing => navigation.IsMapGrowing;

    public uint? LastUsed { get; private set; }

    public void StopWalking() => navigation.Stop();

    public bool Interact(IReadOnlyList<uint> baseIds)
    {
        this.LastUsed = null;
        var here = Player.Position;
        var found = World.Closest(Svc.Objects.Where(x => x.IsTargetable && baseIds.Contains(x.BaseId) && Vector3.Distance(x.Position, here) <= SeesObjects));
        if (found is null)
            return false;
        if (this.TryUse(found))
            this.LastUsed = found.BaseId;
        return true;
    }

    public void RebuildMap() => navigation.RebuildMap();

    public bool OpenCoffer(float radius, bool beside = false)
    {
        if (Player.InCombat)
            return false;
        var here = Player.Position;
        // It stays with the one it goes to, even when another one gets closer.
        var coffer = Svc.Objects.Where(x => x.ObjectKind == ObjectKind.Treasure && x.IsTargetable && !this.coffers.GaveUp(x.GameObjectId) && !this.IsOpen(x) &&
                                            Vector3.Distance(x.Position, here) <= radius && Math.Abs(x.Position.Y - here.Y) <= SameFloor)
            .OrderBy(x => x.GameObjectId == this.wanted ? 0 : 1).ThenBy(x => Vector3.Distance(x.Position, here))
            .FirstOrDefault(x => x.GameObjectId == this.wanted || !beside && Vector3.Distance(x.Position, here) <= CloseBy || this.IsWorthIt(x, here, radius));
        if (coffer is null)
        {
            this.wanted = 0;
            return false;
        }

        this.Open(coffer);
        return true;
    }

    /// <summary>Whether it is on the way to a coffer right now, whatever the path says.</summary>
    public bool IsOpening => DateTime.UtcNow - this.soughtAt < TimeSpan.FromSeconds(0.5);

    /// <summary>A problem to tell the player. Only tells it once.</summary>
    public string? TakeNews()
    {
        var text = this.news;
        this.news = null;
        return text;
    }

    /// <summary>Everything about the last duty is over.</summary>
    public void EnterDuty()
    {
        this.coffers.Clear();
        this.enemies.Clear();
        this.ways.Clear();
        this.wanted = 0;
        this.news = null;
    }

    private unsafe void Open(IGameObject coffer)
    {
        var id = coffer.GameObjectId;
        var now = DateTime.UtcNow;
        if (id != this.wanted)
        {
            this.wanted = id;
            this.walkAgain = default;
            Svc.Log.Information("Going to the coffer {Id:X} at {Position}", id, coffer.Position);
        }

        this.coffers.Seek(id, now);
        this.soughtAt = now;
        var state = now < this.walkAgain ? WalkState.Failed : navigation.WalkTo(coffer.Position, AtCoffer);
        if (state == WalkState.Failed && now >= this.walkAgain)
            this.walkAgain = now + Again;
        // It goes on until the game says that the coffer is open. A try from too far away does nothing.
        if (now >= this.nextUse && Player.IsReady && (state == WalkState.Arrived || Vector3.Distance(coffer.Position, Player.Position) <= OpensCoffer))
        {
            this.nextUse = now + OpenAgain;
            this.coffers.Tried(id);
            TargetSystem.Instance()->InteractWithObject((GameObject*)coffer.Address, false);
        }

        if (!this.coffers.GaveUp(id))
            return;
        navigation.Stop();
        this.news = this.coffers.WasTried(id) ? "A coffer didn't open, so it was left behind." : "There was no way to a coffer, so it was left behind.";
        Svc.Log.Warning("Gave up on the coffer {Id:X} at {Position}, standing at {Here}", id, coffer.Position, Player.Position);
    }

    /// <summary>The flag comes a moment after the coffer begins to open, and until then it must not be tried again.</summary>
    private unsafe bool IsOpen(IGameObject coffer) => IsOpenCoffer(coffer) || this.coffers.WasTried(coffer.GameObjectId) &&
        ((FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure*)coffer.Address)->State != FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure.TreasureState.Unopened;

    /// <summary>One behind a wall can be close and still be a long way off, past enemies that nobody has to fight.</summary>
    private bool IsWorthIt(IGameObject coffer, Vector3 here, float radius)
    {
        // The map can change after a boss, so no way now doesn't mean that there is none in a moment.
        var now = DateTime.UtcNow;
        var isKnown = this.ways.TryGetValue(coffer.GameObjectId, out var known);
        var found = isKnown && known.Way is { IsCompletedSuccessfully: true, Result: not null };
        if (!isKnown || known.Way is not { IsCompleted: false } && (Vector3.Distance(known.From, here) > MeasureAgain || !found && now - known.At > MeasurePause))
            this.ways[coffer.GameObjectId] = known = (navigation.Measure(coffer.Position), here, now);
        return known.Way is { IsCompletedSuccessfully: true, Result: { } length } && length <= radius * Winding;
    }

    public bool Engage(float radius, Vector3? around = null)
    {
        var now = DateTime.UtcNow;
        if (around != this.engagedAround)
        {
            this.engagedAround = around;
            this.enemies.Clear();
        }

        // Around a place of the path, those without a way stay left alone until the next place.
        var forGood = around is not null;
        if (World.Enemies(radius, around).FirstOrDefault(x => !this.enemies.GaveUp(x.GameObjectId, now, forGood)) is not { } enemy)
            return false;
        if (now < this.engageAgain || this.Attack(enemy) != WalkState.Failed)
            return true;
        this.engageAgain = now + MeasurePause;
        // Nothing goes on without a boss, and a map that isn't finished says nothing.
        if (!world.IsBoss(enemy) && !navigation.IsMapGrowing && this.enemies.Failed(enemy.GameObjectId, now, forGood))
            Svc.Log.Information("There is no way to {Name} at {Position}, so it is left alone for a while", enemy.Name.TextValue, enemy.Position);
        return true;
    }

    /// <summary>Joins the fight at this place. Returns false when there is nobody to attack.</summary>
    public bool Help(Vector3 place)
    {
        var enemy = World.Enemies(60).Where(x => x.StatusFlags.HasFlag(StatusFlags.InCombat)).MinBy(x => Vector3.Distance(x.Position, place));
        return enemy is not null && this.Attack(enemy) != WalkState.Failed;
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
        if (on)
        {
            // It goes where the camera looks, and with legacy movement anywhere else.
            if (DateTime.UtcNow - this.facedAt > FaceCounts)
                Look(Svc.Objects.LocalPlayer?.Rotation ?? 0);
            if (Svc.GameConfig.UiControl.TryGetUInt(MoveMode, out var mode) && mode != 0)
            {
                this.moveMode = mode;
                Svc.GameConfig.UiControl.Set(MoveMode, 0);
            }
        }
        else if (this.moveMode is { } before)
        {
            this.moveMode = null;
            Svc.GameConfig.UiControl.Set(MoveMode, before);
        }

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

    public void AdvanceTalk() => GameUi.AdvanceDialogue();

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
