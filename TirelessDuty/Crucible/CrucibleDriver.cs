using System.Numerics;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Crucible;

/// <summary>
/// Plays a board: walks from square to square along a path or by the board's own map, fights in the arenas, and answers the windows.
/// </summary>
internal sealed class CrucibleDriver : IDriver
{
    private const float ArenaSize = 100;

    /// <summary>Someone who moved this far at once is in an arena now, or back from one.</summary>
    private const float Leap = 100;

    private const float FangReach = 20;
    private const int WalkTries = 4;
    private const int MenuTries = 3;

    private static readonly TimeSpan WalkPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MenuPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ItemPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ItemLook = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);

    private readonly CrucibleSettings settings;
    private readonly World world;
    private readonly Character character;
    private readonly Navigation navigation;
    private readonly CrucibleMenus menus;
    private readonly CrucibleCare care;
    private readonly CrucibleBoard? board;
    private readonly CrucibleWalk? walk;
    private readonly DutyPath? path;
    private readonly RunStyle style;

    private PathRunner? runner;
    private Routine? menu;
    private DateTime nextMenu;
    private int menuFailures;
    private DateTime nextItem;
    private DateTime nextLook;
    private DateTime walkAgain;
    private int walkFailures;
    private DateTime? idleSince;
    private bool wasInArena;
    private bool wasDead;
    private Vector3 lastPosition;

    public CrucibleDriver(CrucibleSettings settings, DutyInfo duty, DutyPath? path, RunStyle style, World world, Character character, Navigation navigation, bool leaves, Action finished)
    {
        this.settings = settings;
        // The chests here are stops on the board, so nothing shows up after a fight.
        this.style = style with { LootPatience = TimeSpan.Zero };
        this.world = world;
        this.character = character;
        this.navigation = navigation;
        this.menus = new CrucibleMenus(settings, leaves, finished);
        this.care = new CrucibleCare(settings.HealInFights, settings.HealOnBoard, settings.BlockedItems);
        this.board = ReadBoard(duty);
        this.path = settings.Way == CrucibleWay.Path || this.board is null ? path : null;
        this.lastPosition = Player.Position;
        this.wasInArena = this.board?.StopAt(Flat(Player.Position)) is null && this.board is not null;

        if (this.path is not null)
        {
            this.runner = this.StartAt(0);
            if (Svc.DutyState.IsDutyStarted)
                this.runner.StartNear(Player.Position);
        }
        else if (this.board is not null)
        {
            this.walk = new CrucibleWalk(this.board, settings.Way);
        }
        else
        {
            this.Problem = $"There is no path for {duty.Name}, and its map can't be read.";
        }
    }

    public string Status { get; private set; } = "";

    public string? Problem { get; private set; }

    public void Update()
    {
        var now = DateTime.UtcNow;
        if (Player.IsDead)
        {
            this.StopMenu();
            this.wasDead = true;
            return;
        }

        if (this.wasDead)
        {
            if (!Player.IsReady)
                return;
            // Goes on where it was, wherever the character got up.
            this.wasDead = false;
            if (this.runner is { } before)
                this.runner = this.StartAt(before.Index);
        }

        var inArena = this.LooksAround();
        if (this.AnswerWindows(now))
        {
            this.navigation.Stop();
            this.idleSince = null;
            if (!inArena)
                this.walk?.OnBoard(now, Flat(Player.Position), true);
            return;
        }

        this.UseItems(now, inArena);
        if (this.runner is { } along)
            this.FollowPath(now, along);
        else if (inArena)
            this.Fight(now);
        else
            this.WalkOn(now);
    }

    public void Restart()
    {
        this.StopMenu();
        // Only the fight starts again, not the whole board.
        if (this.runner is { } before)
            this.runner = this.StartAt(before.Index);
    }

    public static CrucibleBoard? ReadBoard(DutyInfo duty)
    {
        try
        {
            return CrucibleSheets.ReadBoard(duty);
        }
        catch (Exception e)
        {
            // A game update may change these sheets. A path works without them.
            Svc.Log.Error(e, "The map of the board can't be read");
            return null;
        }
    }

    /// <summary>Where the walk across the board leads next, when it doesn't follow a path.</summary>
    public CrucibleStop? Goal => this.walk?.Goal;

    private static Vector2 Flat(Vector3 position) => new(position.X, position.Z);

    private PathRunner StartAt(int index)
    {
        var cursor = new PathCursor(this.path!, this.style);
        cursor.Jump(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new PathRunner(cursor);
    }

    /// <summary>Returns whether the player is in an arena, and keeps the path in step with it.</summary>
    private bool LooksAround()
    {
        var position = Player.Position;
        var inArena = this.board is not null ? this.board.StopAt(Flat(position)) is null :
            Vector3.Distance(position, this.lastPosition) > Leap ? !this.wasInArena : this.wasInArena;
        this.lastPosition = position;
        if (inArena == this.wasInArena)
            return inArena;

        this.wasInArena = inArena;
        this.idleSince = null;
        this.navigation.Stop();
        if (this.runner is { } old && CruciblePaths.After(this.path!, old.Index, inArena) is { } next)
            this.runner = this.StartAt(next);
        return inArena;
    }

    /// <summary>Returns true while a window has to be answered.</summary>
    private bool AnswerWindows(DateTime now)
    {
        if (this.menu is null)
        {
            if (now < this.nextMenu || this.menus.Find() is not { } steps)
                return false;
            this.menu = new Routine(steps);
        }

        this.menu.Update(now);
        this.Status = this.menus.Status;
        if (!this.menu.IsDone)
            return true;

        // Windows can close by themselves in the wrong moment, so there is a second try.
        this.menuFailures = this.menu.Problem is null ? 0 : this.menuFailures + 1;
        if (this.menu.Problem is { } problem)
        {
            Svc.Log.Warning($"A window of the Crucible: {problem}");
            if (this.menuFailures >= MenuTries)
                this.Problem = problem;
        }

        this.StopMenu();
        this.nextMenu = now + MenuPause;
        return true;
    }

    private void StopMenu()
    {
        this.menu?.Dispose();
        this.menu = null;
    }

    private void FollowPath(DateTime now, PathRunner along)
    {
        var state = along.Update(now, this.world, this.character);
        this.Problem ??= along.Problem;
        this.IdleWhile(now, state == RunnerState.Done && !Player.InCombat, "The path is over, but the board isn't done.");
        this.Status = Player.InCombat ? "Fighting" :
            state == RunnerState.Done ? "At the end of the path" :
            $"Step {along.Progress.Number} of {along.Progress.Count}{(along.Step?.Note is { Length: > 0 } note ? $": {note}" : "")}";
    }

    private void Fight(DateTime now)
    {
        this.walk!.InArena();
        if (Player.InCombat)
        {
            this.navigation.Stop();
            this.idleSince = null;
            this.Status = "Fighting";
            return;
        }

        if (!Player.IsReady)
            return;
        var engages = this.character.Engage(ArenaSize);
        this.IdleWhile(now, !engages, "There is nothing to fight here.");
        this.Status = engages ? "Starting the fight" : "Waiting in the arena";
    }

    private void WalkOn(DateTime now)
    {
        var here = Player.Position;
        this.walk!.OnBoard(now, Flat(here), !Player.IsReady || Player.InCombat);
        this.IdleWhile(now, this.walk.IsAtEnd, "All squares are done, but the board isn't.");
        if (this.walk.Goal is not { } goal)
        {
            this.Status = "At the end of the board";
            return;
        }

        this.Status = goal.Kind switch
        {
            CrucibleStopKind.Enemy => "Going to a fight",
            CrucibleStopKind.Elite => "Going to an elite fight",
            CrucibleStopKind.Boss => "Going to the boss",
            CrucibleStopKind.Shop => "Going to the shop",
            CrucibleStopKind.Camp => "Going to a camp",
            CrucibleStopKind.Treasure => "Going to a chest",
            _ => "Going to the next square",
        };
        if (!Player.IsReady || now < this.walkAgain)
            return;

        switch (this.navigation.WalkTo(new Vector3(goal.At.X, here.Y, goal.At.Y), 0.5f))
        {
            case WalkState.Arrived:
                this.walkFailures = 0;
                break;
            case WalkState.Failed:
                this.walkAgain = now + WalkPause;
                if (++this.walkFailures >= WalkTries)
                    this.Problem = "There is no way to the next square.";
                break;
        }
    }

    private void IdleWhile(DateTime now, bool isIdle, string problem)
    {
        this.idleSince = isIdle ? this.idleSince ?? now : null;
        if (now - this.idleSince > IdleLimit)
            this.Problem ??= problem;
    }

    private void UseItems(DateTime now, bool inArena)
    {
        if (!this.settings.UseItems || now < this.nextItem || now < this.nextLook || !Player.IsReady || Svc.Objects.LocalPlayer is not { MaxHp: > 0 } me)
            return;
        this.nextLook = now + ItemLook;

        CrucibleSlot? chosen;
        var target = inArena && Player.InCombat ? FindCrowd() : null;
        try
        {
            if (CrucibleWindows.ReadItems() is not { } items)
                return;
            var stop = this.board?.StopAt(Flat(me.Position));
            chosen = this.care.Choose(items, new CrucibleMoment
            {
                Health = me.CurrentHp * 100f / me.MaxHp,
                IsInArena = inArena,
                InCombat = Player.InCombat,
                CampAhead = stop is not null && this.board!.HasCampAhead(stop),
                SeesCrowd = target is not null,
                Statuses = [.. me.StatusList.Select(x => x.StatusId)],
            });
        }
        catch (RoutineException e)
        {
            // Everything else works without items.
            Svc.Log.Warning($"No items are used anymore: {e.Message}");
            this.nextItem = DateTime.MaxValue;
            return;
        }

        if (chosen is null)
            return;
        if (target is not null && CrucibleGoods.Damage.Contains(chosen.Item))
            Svc.Targets.Target = target;
        if (!CrucibleWindows.UseItem(chosen.Index))
            return;
        this.nextItem = now + ItemPause;
        Svc.Log.Information($"Used {CrucibleSheets.Item(chosen.Item)?.Name} in the Crucible");
    }

    /// <summary>An enemy with enough others around it for a fang, but not the strongest one.</summary>
    private static Dalamud.Game.ClientState.Objects.Types.IBattleNpc? FindCrowd()
    {
        var enemies = World.Enemies(FangReach).ToList();
        if (enemies.Count < CrucibleCare.Crowd)
            return null;
        enemies.Remove(enemies.MaxBy(x => x.MaxHp)!);
        return enemies.FirstOrDefault(x => enemies.Count(y => Vector2.Distance(Flat(x.Position), Flat(y.Position)) < CrucibleCare.CrowdRadius) >= CrucibleCare.Crowd - 1);
    }
}
