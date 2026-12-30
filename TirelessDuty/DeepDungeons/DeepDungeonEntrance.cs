using System.Numerics;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.DeepDungeons;

/// <summary>
/// Goes to the entrance of a deep dungeon and enters with a save. Every question is read first: what it doesn't know is answered with no,
/// because some of them delete or change a save for good.
/// </summary>
internal sealed class DeepDungeonEntrance(Configuration config, Errands errands)
{
    private const double TalkPause = 0.4;
    private const double ClickPause = 1.5;
    private const double TalkLimit = 40;
    private const double EnterLimit = 60;

    /// <summary>The window stays open when the game refuses a save.</summary>
    private const int MostClicks = 4;

    private const string ResetHint = "Reset it at the entrance, or allow that under Settings, Deep dungeons.";

    private const string Untouched = "The save wasn't reset, because it may have changed since, or because you don't allow it anymore.";

    /// <summary>Who lets the player in, by the number of the dungeon.</summary>
    private static readonly (uint Territory, uint Npc, Vector3 At)[] Doors =
    [
        (153, 1017323, new Vector3(187.55f, 7.21f, -39.25f)), (613, 1025846, new Vector3(-2, 3.03f, -611.34f)),
        (156, 1044504, new Vector3(670.06f, -1.19f, -112.02f)), (816, 1054942, new Vector3(424.12f, 89.43f, -772.24f)),
    ];

    /// <summary>The last floors that this session did, by character and dungeon, with the number of the save.</summary>
    private readonly Dictionary<(ulong Character, int Dungeon), (int Save, DeepDungeonSet Done)> progress = [];

    /// <summary>The save that the last entry went into.</summary>
    private (ulong Character, int Dungeon, int Save)? entered;

    private DeepDungeonSettings Settings => config.DeepDungeon;

    /// <summary>The game counts the saves from 0.</summary>
    private int Save => Math.Clamp(this.Settings.Save, 1, 2) - 1;

    /// <summary>To be called when ten floors are done.</summary>
    /// <param name="isWhole">Whether the entry of the list is done with them. A save that is only on its way is never one to reset.</param>
    public void Remember(uint duty, bool isWhole)
    {
        if (DeepDungeonFloors.Find(duty) is not { } set)
            return;
        // Whatever was known before, the save has changed.
        this.progress.Remove((Svc.PlayerState.ContentId, set.Dungeon.Id));
        if (isWhole && this.entered is { } used && used.Character == Svc.PlayerState.ContentId && used.Dungeon == set.Dungeon.Id)
            this.progress[(used.Character, used.Dungeon)] = (used.Save, set);
        this.entered = null;
    }

    /// <summary>
    /// To be called whenever the player could have played on their own, because the save may lead somewhere else afterwards. Then it is
    /// no longer known to be done, and stays.
    /// </summary>
    public void Forget()
    {
        this.progress.Clear();
        this.entered = null;
    }

    /// <summary>The player is in a duty that wasn't entered from here, so the saves may have changed.</summary>
    public void ForgetDone() => this.progress.Clear();

    /// <summary>Ends once the game asks whether to enter.</summary>
    public IEnumerable<Step> Enter(PlanEntry entry)
    {
        if (DeepDungeonFloors.RangeOf(entry) is not { } range)
            throw new RoutineException("Tireless Duty doesn't know this deep dungeon.");
        var dungeon = range.From.Dungeon;
        var door = Doors[dungeon.Id - 1];
        var talk = new DeepDungeonTalk(dungeon.Id);
        var save = this.Save;
        var key = (Svc.PlayerState.ContentId, dungeon.Id);
        var startsOver = this.progress.TryGetValue(key, out var known) && known.Save == save && DeepDungeonFloors.HasToStartOver(entry, known.Done);
        if (startsOver && !this.Settings.StartsOver)
            throw new RoutineException($"Save {save + 1} is done with floor {known.Done.Last}, so it has to be reset first. {ResetHint}");
        // Better known before anything is deleted.
        if (startsOver && !dungeon.Starts.Contains(range.From.First))
            throw new RoutineException(StartProblem(range.From));
        if (startsOver && range.From.First > 1 && known.Done.First < range.From.First)
        {
            throw new RoutineException($"Save {save + 1} is done with floor {known.Done.Last}. It isn't reset by itself, because the game may not let you begin on floor {range.From.First} yet. {ResetHint}");
        }

        GameUi.Close(DeepDungeonWindows.Result);
        yield return errands.Travel(door.Territory, (door.Npc, door.At));
        yield return errands.GetReady();
        try
        {
            if (startsOver)
            {
                yield return Step.Do(this.OpenMenu(door.Npc));
                yield return Step.Do(Reset(talk, save, () => this.Settings.StartsOver && this.progress.TryGetValue(key, out var still) && still == known, () => this.progress.Remove(key)));
                CloseAll();
                yield return Step.Wait(ClickPause);
            }

            yield return Step.Do(this.OpenMenu(door.Npc));
            this.entered = (key.ContentId, dungeon.Id, save);
            // From here on the save changes.
            this.progress.Remove(key);
            yield return Step.Do(GoIn(talk, range.From, save));
        }
        finally
        {
            if (!GameUi.IsOpen(GameUi.DutyReady))
                CloseAll();
        }
    }

    private static string StartProblem(DeepDungeonSet from) =>
        $"A new save can't start on floor {from.First}, only on {string.Join(", ", from.Dungeon.Starts)}.";

    private static void CloseAll()
    {
        Errands.CloseNow();
        GameUi.Close(DeepDungeonWindows.Saves);
        GameUi.Close(DeepDungeonWindows.Menu);
    }

    private IEnumerable<Step> OpenMenu(uint npc)
    {
        for (var tries = 0; !GameUi.IsOpen(DeepDungeonWindows.Menu); tries++)
        {
            if (tries * TalkPause > TalkLimit)
                throw new RoutineException("The menu of the deep dungeon didn't open. Is it unlocked?");
            RefuseQuestion(GameUi.Question());
            if (!GameUi.AdvanceDialogue() && Player.IsReady)
                errands.Interact(npc);
            yield return Step.Wait(TalkPause);
        }

        errands.Halt();
        yield return Step.Wait(0.5);
    }

    /// <param name="mayReset">Asked again before every click, since a pause or a changed setting may have come in between.</param>
    private static IEnumerable<Step> Reset(DeepDungeonTalk talk, int save, Func<bool> mayReset, Action done)
    {
        if (!mayReset())
            throw new RoutineException(Untouched);
        if (!DeepDungeonWindows.OpenReset(talk))
            throw new RoutineException($"The menu doesn't offer to reset a save. {ResetHint}");
        yield return Step.Until(() => GameUi.IsOpen(DeepDungeonWindows.Saves), 10, "The list of the saves didn't open.");
        yield return Step.Wait(0.5);
        if (!DeepDungeonWindows.IsResetting)
            throw new RoutineException("The list of the saves isn't the one to reset them, so nothing was changed.");
        if (!mayReset())
            throw new RoutineException(Untouched);
        DeepDungeonWindows.AskToReset(save);
        yield return Step.Until(() => GameUi.Question() is not null, 5, "The game didn't ask whether to reset the save. Reset it yourself.");
        yield return Step.Wait(0.3);
        if (GameUi.Question() is not { } question || !DeepDungeonWindows.AsksToReset(question))
        {
            RefuseQuestion(GameUi.Question());
            throw new RoutineException("The game didn't ask whether to reset the save. Reset it yourself.");
        }

        if (!mayReset())
        {
            GameUi.Answer(false);
            throw new RoutineException(Untouched);
        }

        GameUi.Answer(true);
        // Whatever comes now, it is never done twice.
        done();
        Svc.Log.Information($"Save {save + 1} was reset");
        yield return Step.Until(() => !GameUi.IsOpen(GameUi.YesNo), 10, "The question about the save didn't close.");
        yield return Step.Wait(ClickPause);
    }

    private static IEnumerable<Step> GoIn(DeepDungeonTalk talk, DeepDungeonSet from, int save)
    {
        DeepDungeonWindows.Enter();
        yield return Step.Wait(ClickPause);

        var clicks = 0;
        for (var tries = 0; !GameUi.IsOpen(GameUi.DutyReady); tries++)
        {
            if (tries * TalkPause > EnterLimit)
                throw new RoutineException("The game didn't let you in. Its message in the chat says why.");

            if (GameUi.Question() is { } question)
            {
                if (!talk.IsHarmless(question) && !DeepDungeonWindows.IsHarmless(question))
                    RefuseQuestion(question);
                GameUi.Answer(true);
            }
            else if (GameUi.MenuEntries() is { } entries)
            {
                Choose(talk, from, entries);
            }
            else if (!GameUi.AdvanceDialogue() && GameUi.IsOpen(DeepDungeonWindows.Saves))
            {
                if (DeepDungeonWindows.IsResetting)
                    throw new RoutineException("The game showed the saves to reset them, so nothing was clicked.");
                if (++clicks > MostClicks)
                    throw new RoutineException($"The game doesn't take save {save + 1}. One that is finished or failed has to be reset first. {ResetHint}");
                DeepDungeonWindows.Use(save);
                yield return Step.Wait(ClickPause);
            }

            yield return Step.Wait(TalkPause);
        }
    }

    /// <summary>A new save asks with whom and where to start.</summary>
    private static void Choose(DeepDungeonTalk talk, DeepDungeonSet from, string[] entries)
    {
        var starts = from.Dungeon.Starts;
        var index = Array.FindIndex(entries, talk.IsFixedParty);
        if (index < 0)
        {
            if (!entries.Any(x => talk.IsFloor(x, 0)))
                throw new RoutineException($"There is a choice that Tireless Duty doesn't know: {string.Join(", ", entries)}");
            if (!starts.Contains(from.First))
                throw new RoutineException(StartProblem(from));
            var place = starts.TakeWhile(x => x != from.First).Count();
            index = Array.FindIndex(entries, x => talk.IsFloor(x, place));
            if (index < 0)
                throw new RoutineException($"The game doesn't let you start on floor {from.First} yet.");
        }

        GameUi.Pick(index);
    }

    private static void RefuseQuestion(string? question)
    {
        if (question is null)
            return;
        GameUi.Answer(false);
        throw new RoutineException($"The game asked something that is up to you: \"{question}\"");
    }
}
