using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.DeepDungeons;

/// <summary>Goes down ten floors: fights until the passage opens, opens chests on the way, and takes care of the boss.</summary>
internal sealed class DeepDungeonDriver : IDriver, IDisposable
{
    private const float Sight = 100;
    private const float Close = 30;
    private const float PotionBelow = 60;
    private const int WalkTries = 5;
    private const int ChestTries = 2;

    private const uint Pox = 1087;
    private const uint ItemPenalty = 1094;
    private const uint HealPenalty = 1097;
    private const uint Rehabilitation = 648;

    /// <summary>The objects of the last floor are gone by then, and the map of the new one has begun.</summary>
    private static readonly TimeSpan Arrival = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan WalkPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ItemPause = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ItemLook = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan TrapLook = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PotionPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ChestLimit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PartyLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);

    /// <summary>Without an update for this long, the player paused it.</summary>
    private static readonly TimeSpan Interruption = TimeSpan.FromSeconds(5);

    /// <summary>The game counts the floors a moment after the boss is dead.</summary>
    private static readonly TimeSpan CountsAfter = TimeSpan.FromSeconds(5);

    /// <summary>Objects that work by standing next to them are only used when that takes longer.</summary>
    private static readonly TimeSpan StandsFor = TimeSpan.FromSeconds(5);
    private const float PushedAway = 3;
    private static readonly TimeSpan AnswersFor = TimeSpan.FromSeconds(10);

    private readonly DeepDungeonSettings settings;
    private readonly DeepDungeonSet set;
    private readonly Character character;
    private readonly Navigation navigation;
    private readonly Action finished;
    private readonly DeepDungeonChests chests;
    private readonly PomanderRules pomanders;
    private readonly IReadOnlyList<DeepDungeonLayout> layouts;
    private readonly PartyPacer pacer = new();
    private readonly TrapAreas trapAreas = new();
    private readonly IReadOnlyList<Vector3> possibleTraps;

    private FloorVisit floor = new(0, default, new DeepDungeonWalk(false), new DeepDungeonRest(0));
    private DateTime lastProgress = DateTime.UtcNow;
    private DateTime lastUpdate;
    private DateTime nextLook;
    private DateTime nextItem;
    private DateTime nextPotion;
    private DateTime nextTraps;
    private DateTime walkAgain;
    private int walkFailures;
    private Vector3? goal;
    private DateTime usedAt;
    private DateTime? standsSince;
    private bool usedLastExit;

    public DeepDungeonDriver(DeepDungeonSettings settings, PlanEntry entry, DutyInfo duty, Character character, Navigation navigation, Action finished)
    {
        this.settings = settings;
        this.character = character;
        this.navigation = navigation;
        this.finished = finished;
        this.set = DeepDungeonFloors.Find(duty.Id)!;
        this.chests = new DeepDungeonChests(settings.OpenGold, settings.OpenSilver, settings.OpenBronze, settings.AvoidMimics);
        this.pomanders = new PomanderRules(settings.OpenGold || settings.OpenSilver || settings.OpenBronze);
        this.layouts = DeepDungeonRooms.Read(duty.TerritoryId);
        this.possibleTraps = settings.AvoidTraps ? this.trapAreas.ReadPossible() : [];
        this.Problem = DeepDungeonFloors.FindProblem(entry, duty.Id) ??
            (this.layouts.Count == 0 ? $"The rooms of {duty.Name} can't be read." : null);
    }

    /// <summary>What is known about the floor the character is on.</summary>
    private sealed record FloorVisit(int Number, DateTime Since, DeepDungeonWalk Walk, DeepDungeonRest Rest)
    {
        public DeepDungeonLayout? Layout { get; set; }

        public int Room { get; set; } = -1;

        public bool HasFought { get; set; }

        public bool UsedSafety { get; set; }

        /// <summary>The navigation has looked at the floor again.</summary>
        public bool WasRebuilt { get; set; }

        public DateTime? ClearedAt { get; set; }

        /// <summary>How often a chest was tried, and since when.</summary>
        public Dictionary<ulong, (int Tries, DateTime Since)> Chests { get; } = [];

        /// <summary>Enemies without a way to them.</summary>
        public HashSet<ulong> Unreachable { get; } = [];
    }

    public string Status { get; private set; } = "";

    public string? Problem { get; private set; }

    /// <summary>
    /// The set counts with the boss of every tenth floor. Leaving earlier throws it away, and on the last floor of a dungeon without a
    /// boss the way out has to be used.
    /// </summary>
    public bool MayEnd => this.floor.Number == this.set.Last && (!this.set.IsLast || this.usedLastExit);

    public bool IsLeaving => this.usedLastExit;

    public string? LeftProblem => this.floor.Number == 0 ? null :
        $"The run ended on floor {this.floor.Number}. A save that failed has to be reset before it can be used again.";

    public void Update()
    {
        var now = DateTime.UtcNow;
        if (now - this.lastUpdate > Interruption)
            this.Progress(now);
        this.lastUpdate = now;
        if (Player.IsDead)
        {
            this.navigation.Stop();
            this.Progress(now);
            return;
        }

        if (this.Problem is not null)
            return;
        if (now - this.lastProgress > IdleLimit)
        {
            this.Problem = this.floor.Number == 0 ? "The game doesn't show the floor." : $"Nothing has happened on floor {this.floor.Number} for a while.";
            return;
        }

        if (DeepDungeonState.Read() is not { } state)
        {
            this.Status = "Waiting for the floor";
            return;
        }

        if (state.Floor != this.floor.Number)
            this.Arrive(now, state.Floor);
        if (now - this.floor.Since < Arrival)
        {
            this.Status = $"Arriving on floor {state.Floor}";
            return;
        }

        GameUi.Close(DeepDungeonWindows.Result);
        if (Player.InCombat)
        {
            this.navigation.Stop();
            this.goal = null;
            this.standsSince = null;
            this.Progress(now);
            this.floor.HasFought = true;
            this.floor.Rest.Update(now, Health(), true, true);
            this.Status = $"Fighting on floor {state.Floor}";
            this.UsePotion(now, state);
            this.UsePomander(now, state);
            return;
        }

        // The character isn't free while the game asks.
        if (this.AnswersExit(now) || !Player.IsReady)
            return;
        if (this.UsePomander(now, state) || now < this.nextItem)
        {
            this.navigation.Stop();
            return;
        }

        if (state.Floor == this.set.Dungeon.LastFloor)
            this.LeaveLastFloor(now, state);
        else if (this.set.Dungeon.IsBossFloor(state.Floor))
            this.PlayBoss(now, state);
        else
            this.PlayFloor(now, state);
    }

    public void Restart() => this.floor = this.floor with { Number = 0 };

    public void Dispose() => this.trapAreas.Dispose();

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));

    /// <summary>Of whoever in the party has the least, in percent. The dead don't count.</summary>
    private static float Health()
    {
        var own = Svc.Objects.LocalPlayer is { MaxHp: > 0 } me ? me.CurrentHp * 100f / me.MaxHp : 100;
        return Svc.Party.Where(x => x.MaxHP > 0 && x.CurrentHP > 0 && x.Territory.RowId == Svc.ClientState.TerritoryType)
            .Select(x => x.CurrentHP * 100f / x.MaxHP).Append(own).Min();
    }

    private static bool HasStatus(uint status) => Svc.Objects.LocalPlayer?.StatusList.Any(x => x.StatusId == status) == true;

    private static bool IsSomebodyDead() => Player.Companions().Any(x => !x.IsAlive);

    private static IGameObject? FindThing(uint[] ids) => World.Closest(Svc.Objects.Where(x =>
        x.ObjectKind == ObjectKind.EventObj && ids.Contains(x.BaseId) && Flat(x.Position, Player.Position) <= Sight));

    private void Arrive(DateTime now, int number)
    {
        this.navigation.Stop();
        this.goal = null;
        this.standsSince = null;
        this.walkFailures = 0;
        this.floor = new FloorVisit(number, now, new DeepDungeonWalk(this.settings.Clears), new DeepDungeonRest(this.settings.RestBelow));
        this.trapAreas.Set([]);
        this.Progress(now);
    }

    private void Progress(DateTime now) => this.lastProgress = now;

    private void PlayFloor(DateTime now, DeepDungeonState state)
    {
        var here = Player.Position;
        this.floor.Layout ??= DeepDungeonLayout.Find(this.layouts, state.Room, here);
        if (this.floor.Layout is not { } layout)
        {
            this.Status = "Looking for the room on the map";
            return;
        }

        var room = state.Room >= 0 ? state.Room : layout.RoomAt(here);
        if (room != this.floor.Room)
        {
            this.floor.Room = room;
            this.walkFailures = 0;
            this.Progress(now);
        }

        if (layout[room]?.DistanceTo(here) <= 0)
            this.floor.Walk.Visit(room);
        this.AvoidTraps(now);

        var moment = new DeepDungeonMoment(state.Map, room)
        {
            IsPassageOpen = state.IsPassageOpen,
            IsReturnOpen = state.IsReturnOpen,
            SomebodyIsDead = IsSomebodyDead(),
        };
        if (this.Rests(now) || this.OpensChest(now, state, layout, room))
            return;

        if (!this.pacer.MayWalk(now, here, Player.Companions()))
        {
            this.navigation.Stop();
            this.Status = "Waiting for the party";
            return;
        }

        if (this.Hunts(now, layout, moment))
            return;
        var goal = this.floor.Walk.Choose(moment);
        // Rooms that weren't seen yet may lead around it.
        if (goal?.Kind != DeepDungeonGoalKind.Explore && this.floor.Walk.IsCutOff(moment))
            this.OpenWay(state);
        else if (goal is { } next)
            this.GoOn(now, state, layout, next);
        else
            this.TryAgain(now, "There is nowhere to go");
    }

    private bool Rests(DateTime now)
    {
        if (!this.floor.Rest.Update(now, Health(), false, !HasStatus(Pox) && !HasStatus(HealPenalty)))
            return false;
        this.navigation.Stop();
        this.goal = null;
        this.Progress(now);
        this.Status = "Resting";
        return true;
    }

    private bool OpensChest(DateTime now, DeepDungeonState state, DeepDungeonLayout layout, int room)
    {
        var health = Svc.Objects.LocalPlayer is { MaxHp: > 0 } me ? me.CurrentHp * 100f / me.MaxHp : 0;
        var chest = World.Closest(Svc.Objects.Where(x => x.IsTargetable && DeepDungeonThings.ChestOf(x) is { } kind && !this.IsDone(now, x) &&
            this.chests.Wants(kind, state.Dungeon, state.Floor, state.Gear, health) && layout.RoomAt(x.Position) == room && !Character.IsOpenCoffer(x)));
        if (chest is null)
            return false;

        this.goal = chest.Position;
        this.Status = "Opening a chest";
        var (tries, since) = this.floor.Chests.GetValueOrDefault(chest.GameObjectId, (0, now));
        if (this.character.TryUse(chest))
        {
            tries++;
            this.Progress(now);
        }

        this.floor.Chests[chest.GameObjectId] = (tries, since);
        return true;
    }

    /// <summary>A full bag leaves a chest closed, and some can't be reached.</summary>
    private bool IsDone(DateTime now, IGameObject chest) =>
        this.floor.Chests.TryGetValue(chest.GameObjectId, out var known) && (known.Tries >= ChestTries || now - known.Since > ChestLimit);

    private bool Hunts(DateTime now, DeepDungeonLayout layout, DeepDungeonMoment moment)
    {
        if (!this.floor.Walk.Hunts(moment))
            return false;
        var enemies = World.Enemies(Sight).ToList();
        var chosen = this.floor.Walk.ChooseEnemy(moment, enemies.Select(x => new DeepDungeonEnemy(x.GameObjectId, layout.RoomAt(x.Position),
            Vector3.Distance(x.Position, Player.Position), this.floor.Unreachable.Contains(x.GameObjectId) || DeepDungeonThings.IsDreadful(x) ||
            this.settings.AvoidMimics && DeepDungeonThings.IsMimic(x))));
        if (chosen is null)
            return false;

        var enemy = enemies.First(x => x.GameObjectId == chosen.Id);
        this.goal = enemy.Position;
        this.Status = $"Going to a fight on floor {this.floor.Number}";
        if (now < this.walkAgain || this.character.Attack(enemy) != WalkState.Failed)
            return true;
        this.walkAgain = now + WalkPause;
        if (++this.walkFailures < WalkTries)
            return true;
        this.walkFailures = 0;
        this.floor.Unreachable.Add(chosen.Id);
        return true;
    }

    private void GoOn(DateTime now, DeepDungeonState state, DeepDungeonLayout layout, DeepDungeonGoal next)
    {
        this.Status = next.Kind switch
        {
            DeepDungeonGoalKind.Passage => $"Going down from floor {state.Floor}",
            DeepDungeonGoalKind.Return => "Going to raise the party",
            DeepDungeonGoalKind.Explore => $"Exploring floor {state.Floor}",
            _ => $"Looking for enemies on floor {state.Floor}",
        };
        if (next.Way.Count > 0)
        {
            this.WalkInto(now, layout, next.Way[0]);
            return;
        }

        if (next.Kind == DeepDungeonGoalKind.Explore)
        {
            this.WalkInto(now, layout, this.floor.Room);
            return;
        }

        if (FindThing(next.Kind == DeepDungeonGoalKind.Return ? DeepDungeonThings.Returns : DeepDungeonThings.Passages) is { } thing)
            this.StandAt(now, thing);
        else
            this.WalkInto(now, layout, this.floor.Room);
    }

    /// <summary>One room after the other, because only there it is known that the way is open.</summary>
    private void WalkInto(DateTime now, DeepDungeonLayout layout, int room)
    {
        this.standsSince = null;
        if (now < this.walkAgain)
            return;
        if (layout[room] is not { } box)
        {
            this.floor.Walk.Block(room);
            return;
        }

        // The areas reach far up and down, so their middle isn't the ground.
        var spot = box.Spot(this.walkFailures, Player.Position.Y);
        // Walking up a slope is no reason to look for a new way.
        if (this.goal is { } old && Flat(old, spot) < 0.1f)
            spot = old;
        this.goal = spot;
        if (this.navigation.WalkTo(spot, 2) != WalkState.Failed)
            return;
        this.walkAgain = now + WalkPause;
        this.goal = null;
        if (++this.walkFailures < WalkTries)
            return;
        this.walkFailures = 0;
        this.floor.Walk.Block(room);
    }

    /// <summary>The passage is known, but there was no way to it. That is tried once more with a new map.</summary>
    private void OpenWay(DeepDungeonState state)
    {
        this.navigation.Stop();
        if (this.floor.WasRebuilt)
        {
            this.Problem = $"There is no way to the passage on floor {state.Floor}.";
            return;
        }

        this.floor.Walk.Unblock();
        this.walkFailures = 0;
        this.floor.WasRebuilt = true;
        this.navigation.RebuildMap();
    }

    private void TryAgain(DateTime now, string status)
    {
        this.navigation.Stop();
        this.Status = status;
        if (now < this.walkAgain || !this.floor.Walk.Unblock())
            return;
        this.walkAgain = now + WalkPause;
        if (this.floor.WasRebuilt)
            return;
        // Its map must be wrong when rooms that are connected can't be reached.
        this.floor.WasRebuilt = true;
        this.navigation.RebuildMap();
    }

    /// <summary>Only the question that belongs to the way out. Returns true while there is one.</summary>
    private bool AnswersExit(DateTime now)
    {
        if (!GameUi.IsOpen(GameUi.YesNo))
            return false;
        if (now - this.usedAt < AnswersFor)
            GameUi.Answer(true);
        return true;
    }

    /// <summary>These work by themselves for whoever stands there. Some have to be used.</summary>
    private void StandAt(DateTime now, IGameObject thing)
    {
        this.goal = thing.Position;
        var distance = Flat(thing.Position, Player.Position);
        // Something pushed the character away, or it stepped out of an attack.
        if (distance > PushedAway)
            this.standsSince = null;
        if (distance > 1.5f && this.standsSince is null)
        {
            if (now < this.walkAgain)
                return;
            switch (this.navigation.WalkTo(thing.Position, 1))
            {
                case WalkState.Walking:
                    return;
                case WalkState.Failed:
                    this.walkAgain = now + WalkPause;
                    return;
            }
        }

        this.standsSince ??= now;
        if (now - this.standsSince < StandsFor || !thing.IsTargetable)
            return;
        if (!this.character.TryUse(thing))
            return;
        this.usedAt = now;
        this.standsSince = now;
        this.usedLastExit |= this.floor.Number == this.set.Dungeon.LastFloor;
    }

    private void PlayBoss(DateTime now, DeepDungeonState state)
    {
        var enemies = World.Enemies(Sight).Any();
        if (!enemies && this.floor.HasFought && (state.IsPassageOpen || FindThing(DeepDungeonThings.BossExits) is not null))
        {
            this.LeaveBoss(now, state);
            return;
        }

        this.floor.ClearedAt = null;
        if (this.Rests(now))
            return;
        var isApart = Player.Companions().Any(x => !x.IsAlive || Vector3.Distance(x.Position, Player.Position) > Close);
        if (isApart && now - this.floor.Since < PartyLimit)
        {
            this.Status = "Giving the party time to get ready";
            return;
        }

        this.Status = this.character.Engage(Sight) ? "Starting the fight" : $"Waiting for the boss of floor {state.Floor}";
    }

    private void LeaveBoss(DateTime now, DeepDungeonState state)
    {
        this.floor.ClearedAt ??= now;
        this.Status = $"Floor {state.Floor} is done";
        if (now - this.floor.ClearedAt < CountsAfter)
            return;
        if (state.Floor == this.set.Last)
        {
            this.navigation.Stop();
            this.finished();
        }
        else if (FindThing(DeepDungeonThings.Passages) is { } passage)
        {
            this.StandAt(now, passage);
        }
    }

    private void LeaveLastFloor(DateTime now, DeepDungeonState state)
    {
        this.Status = $"Leaving floor {state.Floor}";
        if (FindThing(DeepDungeonThings.LastExits) is { } exit)
            this.StandAt(now, exit);
    }

    /// <summary>Returns true in the moment one is used.</summary>
    private bool UsePomander(DateTime now, DeepDungeonState state)
    {
        if (!this.settings.UsePomanders || now < this.nextItem || now < this.nextLook)
            return false;
        this.nextLook = now + ItemLook;
        if (HasStatus(ItemPenalty))
            return false;

        var chosen = this.pomanders.Choose(state.Items, new PomanderMoment(this.set.Dungeon, state.Floor)
        {
            Health = Health(),
            InCombat = Player.InCombat,
            Attackers = Player.InCombat ? World.Enemies(Close).Count(x => x.StatusFlags.HasFlag(StatusFlags.InCombat)) : 0,
            IsPassageOpen = state.IsPassageOpen,
            IsReturnOpen = state.IsReturnOpen,
            SomebodyIsDead = IsSomebodyDead(),
            HasPox = HasStatus(Pox),
            CantRecover = HasStatus(HealPenalty),
            SeesFalsePassage = state.Map.Count(DeepDungeonRoom.Passage) > 1 && !this.floor.UsedSafety,
        });
        if (chosen is null || this.set.Dungeon.IsBossFloor(state.Floor) && this.floor.HasFought && !Player.InCombat)
            return false;
        DeepDungeonState.Use(chosen);
        this.nextItem = now + ItemPause;
        this.floor.UsedSafety |= chosen.Item == Pomander.Safety;
        this.Status = "Using a pomander";
        Svc.Log.Information($"Used {chosen.Item} on floor {state.Floor}");
        return true;
    }

    private void UsePotion(DateTime now, DeepDungeonState state)
    {
        if (!this.settings.UsePotions || now < this.nextPotion || Svc.Objects.LocalPlayer is not { MaxHp: > 0 } me || me.CurrentHp * 100f / me.MaxHp >= PotionBelow)
            return;
        this.nextPotion = now + PotionPause;
        var potion = DeepDungeonThings.PotionOf(state.Dungeon);
        if (potion != 0 && !HasStatus(Rehabilitation) && !HasStatus(ItemPenalty) && Bags.Count(potion) > 0)
            Bags.Use(potion);
    }

    private void AvoidTraps(DateTime now)
    {
        if (!this.settings.AvoidTraps || now < this.nextTraps)
            return;
        this.nextTraps = now + TrapLook;
        var seen = Svc.Objects.Where(DeepDungeonThings.IsTrap).Select(x => new DeepDungeonTrap(x.Position, true)).ToList();
        var possible = this.possibleTraps.Where(x => seen.All(y => Flat(x, y.At) > DeepDungeonTraps.Radius)).Select(x => new DeepDungeonTrap(x, false));
        this.trapAreas.Set(DeepDungeonTraps.ToAvoid(seen.Concat(possible), Player.Position, this.goal, this.floor.UsedSafety));
    }
}
