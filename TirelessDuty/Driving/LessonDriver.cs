using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Driving;

/// <summary>Plays a lesson in the Hall of the Novice: talks to the master, does what is asked, and takes the reward.</summary>
/// <param name="done">To be called once the reward is taken.</param>
internal sealed class LessonDriver(uint territory, World world, Character character, Navigation navigation, Rotation rotation, BossMod bossMod, Action done) : IDriver
{
    private const float SeesEnemies = 100;
    private const float AllAtOnceRange = 4;
    private const float FromAfarRange = 18;
    private const float HealRange = 12;

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);

    /// <summary>A healer lets the others begin.</summary>
    private static readonly TimeSpan HealerWaits = TimeSpan.FromSeconds(12);

    /// <summary>When the others get nowhere, the healer attacks as well.</summary>
    private static readonly TimeSpan HealerHelps = TimeSpan.FromSeconds(20);

    /// <summary>The reward comes long before that, if there is one at all.</summary>
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RewardLimit = TimeSpan.FromSeconds(20);

    /// <summary>After that talking to the master doesn't count as progress.</summary>
    private const int MostTalksInVain = 6;
    private static readonly TimeSpan AttackAgain = TimeSpan.FromSeconds(0.5);

    private readonly LessonKind kind = Lessons.KindOf(territory);
    private readonly LessonTalk talk = new(Lessons.KindOf(territory) == LessonKind.Tactical);

    /// <summary>The first meadow with enemies, the second one, and the way back to the master.</summary>
    private readonly LessonTour tour = new(Lessons.KindOf(territory) == LessonKind.Final
        ? [new Vector3(423, -6.8f, 228), new Vector3(384, -13.3f, 207), new Vector3(457, 5.5f, 273)]
        : [new Vector3(0, -1, 0)], TimeSpan.FromSeconds(12));

    private Vector3? heading;
    private DateTime lastProgress = DateTime.UtcNow;
    private DateTime nextAttack;
    private DateTime? enemiesSince;
    private bool rests;
    private DateTime? endedAt;
    private DateTime? rewardedAt;
    private (int Count, long Health) enemiesBefore;

    public string Status { get; private set; } = "Looking for the master";

    public string? Problem => DateTime.UtcNow - this.lastProgress > Limit ? "The lesson doesn't go on." :
        DateTime.UtcNow - this.rewardedAt > RewardLimit ? "The reward can't be taken. Are your bags full?" : null;

    /// <summary>Only once the reward is taken.</summary>
    public bool MayEnd => false;

    public bool IsLeaving => this.endedAt is not null;

    /// <summary>The game says that the duty is over. The reward may still be to come.</summary>
    public void End() => this.endedAt ??= DateTime.UtcNow;

    /// <summary>Whether the plugin that dodges has the character, also outside of a fight.</summary>
    public bool IsDodging { get; private set; }

    public void Restart() => (this.lastProgress, this.heading, this.enemiesSince) = (DateTime.UtcNow, null, null);

    public void Update()
    {
        this.IsDodging = false;
        var enemies = World.Enemies(SeesEnemies).ToList();
        var master = World.Closest(Svc.Objects.Where(x => Lessons.Masters.Contains(x.BaseId) && x.IsTargetable));
        var view = new LessonView
        {
            Now = DateTime.UtcNow,
            HasReward = GameUi.IsOpen(Character.RewardWindow),
            HasMenu = GameUi.MenuEntries() is { Length: > 0 },
            HasQuestion = GameUi.IsOpen(GameUi.YesNo),
            CanTalk = master is not null,
            Icon = master is null ? 0 : world.Find(master.BaseId)?.MarkerIcon ?? 0,
            IsUnderway = !this.tour.IsAtLast,
            IsBusy = this.kind == LessonKind.Tactical ? IsAnyoneCasting() : Player.InCombat || enemies.Count > 0,
        };

        // The window only closes once the reward is there.
        if (!view.HasReward && (this.rewardedAt is not null || DateTime.UtcNow - this.endedAt > EndLimit && !view.HasMenu && !view.HasQuestion && !GameUi.IsOpen(GameUi.Talk)))
        {
            done();
            return;
        }

        if (view.HasReward || view.HasMenu || view.HasQuestion)
        {
            navigation.Stop();
            this.Answer(this.talk.Answer(view));
            return;
        }

        if (GameUi.IsOpen(GameUi.Talk))
        {
            navigation.Stop();
            this.talk.Talked();
            this.Talks();
            this.Status = "Listening to the master";
            if (DateTime.UtcNow >= this.nextAttack)
            {
                this.nextAttack = DateTime.UtcNow + AttackAgain;
                GameUi.AdvanceDialogue();
            }

            return;
        }

        if (!Player.IsReady)
            return;

        if (this.talk.WantsToTalk(view))
        {
            this.Status = "Going to the master";
            character.Interact([master!.BaseId]);
            return;
        }

        if (this.kind == LessonKind.Tactical ? view.IsBusy : this.IsWinning(enemies))
            this.lastProgress = DateTime.UtcNow;

        if (this.kind == LessonKind.Tactical)
        {
            // It is told where to stand, and moves there by itself.
            navigation.Stop();
            this.IsDodging = true;
            this.Status = "Doing the exercise";
            return;
        }

        if (this.kind == LessonKind.Lever && character.Interact([Lessons.Lever]))
        {
            this.Status = "Pulling the lever";
            return;
        }

        if (view.IsBusy)
        {
            this.tour.Wait();
            this.Fight(enemies);
            return;
        }

        this.enemiesSince = null;
        this.Status = "Waiting for the exercise";
        var isThere = this.heading is { } place && navigation.WalkTo(place, 3) == WalkState.Arrived;
        this.heading = this.tour.Next(DateTime.UtcNow, isThere);
    }

    private void Talks()
    {
        if (this.talk.TalksInVain < MostTalksInVain)
            this.lastProgress = DateTime.UtcNow;
    }

    /// <summary>Whether there are others than before, or they have less health.</summary>
    private bool IsWinning(List<IBattleNpc> enemies)
    {
        var (count, health) = (enemies.Count, enemies.Sum(x => (long)x.CurrentHp));
        var wins = count != this.enemiesBefore.Count || health < this.enemiesBefore.Health;
        this.enemiesBefore = (count, health);
        return wins;
    }

    private void Answer(LessonAnswer answer)
    {
        this.Status = "Talking to the master";
        if (answer != LessonAnswer.None)
            this.Talks();
        switch (answer)
        {
            case LessonAnswer.Yes or LessonAnswer.No:
                GameUi.Answer(answer == LessonAnswer.Yes);
                break;
            case LessonAnswer.First:
                character.PickOption(0);
                break;
            case LessonAnswer.Reward when character.AnswerReward(true):
                this.rewardedAt ??= DateTime.UtcNow;
                break;
        }
    }

    private void Fight(List<IBattleNpc> enemies)
    {
        this.enemiesSince ??= DateTime.UtcNow;
        this.Status = "Fighting";
        var allies = Allies().ToList();
        if (Player.Role == JobRole.Healer && this.HelpAllies(allies))
            return;
        if (this.kind == LessonKind.AllAtOnce && this.AttackAll(enemies))
            return;

        var known = enemies.Select(x => new LessonEnemy(x.GameObjectId, x.BaseId, Vector3.Distance(x.Position, Player.Position),
            allies.Any(y => y.TargetObjectId == x.GameObjectId), allies.Any(y => y.GameObjectId == x.TargetObjectId))).ToList();
        if (Lessons.Choose(this.kind, Player.Role, known, Svc.Targets.Target?.GameObjectId ?? 0) is not { } chosen)
        {
            this.IsDodging = true;
            return;
        }

        var enemy = enemies.First(x => x.GameObjectId == chosen.Id);
        if (Svc.Targets.Target?.GameObjectId != chosen.Id)
            Svc.Targets.Target = enemy;
        if (this.kind is LessonKind.FromAfar or LessonKind.Reinforcements && chosen.Distance is > 5 and <= FromAfarRange && this.Use(Lessons.AttackFromAfar(Player.JobId)))
            return;
        // A fight is begun by going there. After that the others move and attack.
        if (Player.InCombat && bossMod.IsAvailable)
        {
            navigation.Stop();
            this.IsDodging = true;
            return;
        }

        character.Attack(enemy);
    }

    /// <summary>Stays close to whoever has the least health, and attacks only when nobody else begins.</summary>
    private bool HelpAllies(List<IBattleNpc> allies)
    {
        if (allies.Where(x => x is { IsDead: false, MaxHp: > 0 }).MinBy(x => (float)x.CurrentHp / x.MaxHp) is not { } ally)
            return false;
        if (!Player.InCombat && DateTime.UtcNow - this.enemiesSince > HealerWaits || DateTime.UtcNow - this.lastProgress > HealerHelps)
            return false;
        this.Status = "Healing";
        if (Vector3.Distance(ally.Position, Player.Position) > HealRange)
        {
            navigation.WalkTo(ally.Position, HealRange - 2);
            return true;
        }

        navigation.Stop();
        this.IsDodging = true;
        return true;
    }

    /// <summary>Goes into the middle of all of them, since a single attack on one doesn't count.</summary>
    private bool AttackAll(List<IBattleNpc> enemies)
    {
        var attack = Lessons.AttackOnAll(Player.JobId);
        if (enemies.Count < 2 || attack == 0)
        {
            this.LetFight(true);
            return false;
        }

        this.LetFight(false);
        var middle = enemies.Aggregate(Vector3.Zero, (sum, x) => sum + x.Position) / enemies.Count;
        if (navigation.WalkTo(middle, 1) != WalkState.Walking || enemies.All(x => Vector3.Distance(x.Position, Player.Position) - x.HitboxRadius < AllAtOnceRange))
        {
            navigation.Stop();
            this.Use(attack);
        }

        return true;
    }

    private void LetFight(bool on)
    {
        if (this.rests != on)
            return;
        this.rests = !on;
        rotation.Set(on);
    }

    private bool Use(uint action)
    {
        if (action == 0 || world.ActionStatus("Action", action) != 0 || DateTime.UtcNow < this.nextAttack)
            return false;
        this.nextAttack = DateTime.UtcNow + AttackAgain;
        character.UseAction("Action", action);
        return true;
    }

    private static bool IsAnyoneCasting() => Player.InCombat || Svc.Objects.OfType<IBattleNpc>().Any(x => x.IsCasting);

    /// <summary>The game's characters on the own side.</summary>
    private static IEnumerable<IBattleNpc> Allies() => Svc.Objects.OfType<IBattleNpc>()
        .Where(x => x.IsTargetable && !x.StatusFlags.HasFlag(StatusFlags.Hostile) && x.OwnerId == 0xE0000000 && x.MaxHp > 0);
}
