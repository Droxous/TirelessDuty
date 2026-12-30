using System.Numerics;

namespace TirelessDuty.Core;

/// <summary>What a lesson in the Hall of the Novice asks for.</summary>
public enum LessonKind
{
    /// <summary>Fight, and whatever else the role does anyway.</summary>
    Fight,

    /// <summary>The attention of several dummies at once, so only attacks on all of them count.</summary>
    AllAtOnce,

    /// <summary>The attention of someone who is far away.</summary>
    FromAfar,

    /// <summary>The ones that arrive later come first.</summary>
    Reinforcements,

    /// <summary>A lever has to be pulled during the fight.</summary>
    Lever,

    /// <summary>All of it, on the way through a real landscape.</summary>
    Final,

    /// <summary>Only dodging. Three of them, for every job.</summary>
    Tactical,
}

/// <param name="IsWithAllies">Someone on the own side attacks it.</param>
/// <param name="HuntsAlly">It attacks someone on the own side, but not the character.</param>
public sealed record LessonEnemy(ulong Id, uint BaseId, float Distance, bool IsWithAllies, bool HuntsAlly);

public static class Lessons
{
    public const uint Lever = 2007008;

    private const uint FirstOpponent = 5498;
    private const uint Leader = 5521;

    /// <summary>One for each role, and the one for the tactical lessons.</summary>
    public static readonly IReadOnlyList<uint> Masters = [1016806, 1016994, 1016995, 1051510];

    /// <summary>The room of each lesson that isn't only a fight.</summary>
    public static LessonKind KindOf(uint territory) => territory switch
    {
        540 => LessonKind.AllAtOnce,
        542 => LessonKind.FromAfar,
        543 or 547 => LessonKind.Reinforcements,
        548 => LessonKind.Lever,
        552 => LessonKind.Final,
        1127 or 1128 or 1129 => LessonKind.Tactical,
        _ => LessonKind.Fight,
    };

    /// <summary>The attack on everyone around that each tank has at that level, or 0.</summary>
    public static uint AttackOnAll(uint job) => job switch
    {
        1 or 19 => 7381,
        3 or 21 => 41,
        32 => 3621,
        _ => 0,
    };

    /// <summary>The attack from afar that each tank has at that level, or 0.</summary>
    public static uint AttackFromAfar(uint job) => job switch
    {
        1 or 19 => 24,
        3 or 21 => 46,
        32 => 3624,
        _ => 0,
    };

    /// <summary>Whom to attack, or null when there is nobody.</summary>
    /// <param name="current">Whom it attacked until now. It stays with that one when nobody is more urgent.</param>
    public static LessonEnemy? Choose(LessonKind kind, JobRole role, IReadOnlyList<LessonEnemy> enemies, ulong current) => enemies
        .OrderByDescending(x => Urgency(kind, role, x))
        .ThenByDescending(x => x.Id == current)
        .ThenBy(x => x.Distance)
        .FirstOrDefault();

    private static int Urgency(LessonKind kind, JobRole role, LessonEnemy enemy)
    {
        // A tank frees the others. Everyone else helps, and leaves alone what nobody holds.
        if (role == JobRole.Tank)
            return enemy.HuntsAlly ? 2 : 0;
        return (kind == LessonKind.Reinforcements && enemy.BaseId != FirstOpponent || kind == LessonKind.Final && enemy.BaseId == Leader ? 4 : 0) +
               (enemy.HuntsAlly ? 2 : 0) + (enemy.IsWithAllies ? 1 : 0);
    }
}

public enum LessonAnswer
{
    None,
    Yes,
    No,

    /// <summary>The first line of the menu.</summary>
    First,

    /// <summary>Takes the reward, which ends the lesson.</summary>
    Reward,
}

public sealed record LessonView
{
    public DateTime Now { get; init; }

    public bool HasReward { get; init; }

    public bool HasMenu { get; init; }

    public bool HasQuestion { get; init; }

    /// <summary>The master is there and can be spoken to.</summary>
    public bool CanTalk { get; init; }

    /// <summary>The sign above the master.</summary>
    public uint Icon { get; init; }

    /// <summary>There are places left to go to, so waiting for the master would be too early.</summary>
    public bool IsUnderway { get; init; }

    /// <summary>There is a fight, or an enemy that could be attacked or prepares something.</summary>
    public bool IsBusy { get; init; }
}

/// <summary>Knows when the master wants to be spoken to, and what to answer.</summary>
public sealed class LessonTalk(bool isTactical)
{
    /// <summary>The signs for "go on" and "done".</summary>
    private static readonly uint[] Signs = [61721, 71325];

    /// <summary>When the sign isn't one of those, it asks at last anyway.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>The tactical ones have long breaks between the exercises.</summary>
    private static readonly TimeSpan TacticalPatience = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(1);

    /// <summary>So often it says no to the question before the menu. After that something else was asked.</summary>
    private const int MostRefusals = 3;

    private DateTime? quietSince;
    private DateTime nextAnswer;
    private bool hasTalked;
    private bool hasChosen;
    private int refusals;

    /// <summary>How often it talked to the master without anything happening in between.</summary>
    public int TalksInVain { get; private set; }

    /// <summary>How long nothing has happened.</summary>
    public TimeSpan QuietFor(DateTime now) => now - this.quietSince ?? TimeSpan.Zero;

    /// <summary>Whether to go to the master now.</summary>
    public bool WantsToTalk(LessonView view)
    {
        if (view.IsBusy || view.HasQuestion || view.HasMenu || view.HasReward)
        {
            this.quietSince = null;
            if (view.IsBusy)
                this.TalksInVain = 0;
            return false;
        }

        this.quietSince ??= view.Now;
        return view.CanTalk && (Signs.Contains(view.Icon) || !this.hasTalked && !isTactical || !view.IsUnderway && this.QuietFor(view.Now) >= (isTactical ? TacticalPatience : Patience));
    }

    public LessonAnswer Answer(LessonView view)
    {
        var answer = view.HasReward ? LessonAnswer.Reward :
            view.HasMenu ? LessonAnswer.First :
            !view.HasQuestion ? LessonAnswer.None :
            // It asks whether to practice once more. Without that there is a menu, and the final challenge is on top.
            isTactical && !this.hasChosen && this.refusals < MostRefusals ? LessonAnswer.No : LessonAnswer.Yes;
        if (answer == LessonAnswer.None || view.Now < this.nextAnswer)
            return LessonAnswer.None;
        this.nextAnswer = view.Now + Between;
        this.quietSince = null;
        this.hasTalked = true;
        this.refusals = answer == LessonAnswer.No ? this.refusals + 1 : 0;
        this.hasChosen = answer == LessonAnswer.First;
        return answer;
    }

    /// <summary>To be called as long as there is a dialogue.</summary>
    public void Talked()
    {
        this.hasTalked = true;
        if (this.quietSince is null)
            return;
        this.quietSince = null;
        this.TalksInVain++;
    }
}

/// <summary>The places of the final lesson, where nobody shows the way.</summary>
public sealed class LessonTour(IReadOnlyList<Vector3> places, TimeSpan stay)
{
    private int index;
    private DateTime? arrived;

    public bool IsAtLast => this.index >= places.Count - 1;

    /// <summary>Where to go next when there is nothing to do here.</summary>
    /// <param name="isThere">Whether the character is at the place from before.</param>
    public Vector3? Next(DateTime now, bool isThere)
    {
        if (this.index >= places.Count)
            return null;
        if (isThere)
        {
            this.arrived ??= now;
            if (now - this.arrived >= stay && this.index < places.Count - 1)
                (this.index, this.arrived) = (this.index + 1, null);
        }

        return places[this.index];
    }

    /// <summary>Something happened here, so the time starts over.</summary>
    public void Wait() => this.arrived = null;
}
