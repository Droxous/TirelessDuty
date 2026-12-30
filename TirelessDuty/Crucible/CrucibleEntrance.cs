using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;

namespace TirelessDuty.Crucible;

/// <summary>Goes to the Crucible of the Unbroken, puts a team together and challenges a board.</summary>
internal sealed class CrucibleEntrance(Configuration config, Errands errands)
{
    private const uint Beastmaster = 43;

    private const uint Town = 148;

    /// <summary>With this quest a board can be played on a higher degree.</summary>
    private const uint DegreeQuest = 71045;

    /// <summary>Which one is there depends on the quests of the character.</summary>
    private static readonly uint[] Lauda = [1059316, 1059339, 1059759];

    private static readonly Vector3 LaudaAt = new(25.5f, -6, 67.52f);

    private static readonly string[] Windows =
        [CrucibleWindows.Menu, CrucibleWindows.BestiaryFilter, CrucibleWindows.Bestiary, CrucibleWindows.Team, CrucibleWindows.Board, CrucibleWindows.Boards];

    private CrucibleSettings Settings => config.Crucible;

    private CrucibleCollection Collection => this.Settings.CollectionOf(Svc.PlayerState.ContentId);

    /// <summary>Ends once the game asks whether to enter.</summary>
    public IEnumerable<Step> Enter(DutyInfo duty)
    {
        if (Player.JobId != Beastmaster)
            throw new RoutineException("The Crucible is only for beastmasters. Change your job first.");
        if (CrucibleSheets.Info(duty) is not { } board)
            throw new RoutineException($"The game doesn't know the board of {duty.Name}.");

        yield return errands.Travel(Town);
        var present = Svc.Objects.FirstOrDefault(x => x.IsTargetable && Lauda.Contains(x.BaseId))?.BaseId ?? Lauda[0];
        yield return errands.Travel(Town, (present, LaudaAt));
        try
        {
            yield return Step.Do(this.ReadBestiary());
            yield return Step.Do(OpenBoard(board, this.Talk));
            yield return Step.Do(this.BuildTeam(board));
            yield return Step.Do(this.Challenge());
        }
        finally
        {
            if (!GameUi.IsOpen(GameUi.DutyReady))
                CloseAll();
        }
    }

    private static void CloseAll()
    {
        Errands.CloseNow();
        foreach (var window in Windows)
            GameUi.Close(window);
    }

    private Step Talk(string option, string window, string problem) => errands.Use(Lauda, () => GameUi.IsOpen(window), problem, () => Pick(option));

    private static bool Pick(string option)
    {
        if (GameUi.MenuEntries() is not { } entries)
            return false;
        // The first menu may offer quests too, and only then leads to the second one.
        foreach (var wanted in new[] { option, CrucibleSheets.EntranceOption })
        {
            var index = wanted.Length == 0 ? -1 : Array.FindIndex(entries, x => x.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
                return GameUi.Pick(index);
        }

        return false;
    }

    /// <summary>Only the bestiary tells the ranks. What was read once is kept, except for those who were on a board since then.</summary>
    private IEnumerable<Step> ReadBestiary()
    {
        var needsRanks = this.Settings.Team != CrucibleTeamChoice.Own;
        if (CrucibleSheets.Owned() is not null && (!needsRanks || this.Unread().Count == 0))
            yield break;

        yield return this.Talk(CrucibleSheets.BestiaryOption, CrucibleWindows.Bestiary, "The bestiary didn't open. Is the Crucible of the Unbroken unlocked?");
        yield return Step.Until(() => CrucibleSheets.Owned() is not null, 15, "The game doesn't say which familiars you have.");
        yield return Step.Wait(0.5);

        var wanted = this.Unread();
        if (needsRanks && wanted.Count > 0)
        {
            yield return Step.Do(EachFamiliar(wanted, (_, place) => this.ReadRank(wanted, place)));
            config.Save();
        }

        GameUi.Send(CrucibleWindows.Bestiary, 0);
        yield return Step.Until(() => !GameUi.IsOpen(CrucibleWindows.Bestiary), 5, "The bestiary didn't close.");
        yield return Step.Wait(0.5);
    }

    private HashSet<uint> Unread()
    {
        var collection = this.Collection;
        var known = collection.Familiars.Where(x => !collection.Outdated.Contains(x.Number)).Select(x => x.Number);
        return [.. (CrucibleSheets.Owned() ?? []).Except(known)];
    }

    private IEnumerable<Step> ReadRank(HashSet<uint> wanted, int place)
    {
        var number = CrucibleWindows.ReadPage()[place];
        Familiar? found = null;
        for (var tries = 0; tries < 3 && found is null; tries++)
        {
            CrucibleWindows.ClickFamiliar(place);
            yield return Step.Until(() => (found = CrucibleWindows.ReadSelected() is { } shown && shown.Number == number ? shown : null) is not null, 1);
        }

        // Without a rank it counts as the lowest.
        wanted.Remove(number);
        if (found is null)
            yield break;
        var collection = this.Collection;
        collection.Familiars.RemoveAll(x => x.Number == number);
        collection.Familiars.Add(found);
        collection.Outdated.Remove(number);
    }

    /// <summary>Goes through the pages of the bestiary until everyone was found.</summary>
    /// <param name="wanted">Whoever is done has to be taken out of it.</param>
    private static IEnumerable<Step> EachFamiliar(HashSet<uint> wanted, Func<uint, int, IEnumerable<Step>> visit)
    {
        yield return Step.Do(ShowEveryone());
        var pages = CrucibleWindows.Pages;
        for (var i = 0; i < pages && wanted.Count > 0; i++)
        {
            // Starts with the page that is open.
            var page = i == 0 ? CrucibleWindows.Page : (CrucibleWindows.Page + 1) % pages;
            if (page != CrucibleWindows.Page)
            {
                GameUi.Send(CrucibleWindows.Bestiary, 3, (uint)page);
                yield return Step.Until(() => CrucibleWindows.Page == page, 4, "The bestiary doesn't turn its pages.");
                yield return Step.Wait(0.3);
            }

            var shown = CrucibleWindows.ReadPage();
            for (var place = 0; place < shown.Count; place++)
            {
                if (shown[place] > 0 && wanted.Contains(shown[place]))
                    yield return Step.Do(visit(shown[place], place));
            }
        }
    }

    private static IEnumerable<Step> ShowEveryone()
    {
        if (!CrucibleWindows.IsFiltered)
            yield break;
        GameUi.Send(CrucibleWindows.Bestiary, 2);
        yield return Step.Until(() => GameUi.IsOpen(CrucibleWindows.BestiaryFilter), 5, "The filter of the bestiary didn't open.");
        CrucibleWindows.ResetFilter();
        yield return Step.Until(() => !CrucibleWindows.IsFiltered, 5, "The bestiary doesn't show every familiar. Take its filter out.");
        yield return Step.Wait(0.3);
    }

    private static IEnumerable<Step> OpenBoard(CrucibleBoardInfo board, Func<string, string, string, Step> talk)
    {
        yield return talk(CrucibleSheets.ChallengeOption, CrucibleWindows.Boards, "The list of the boards didn't open. Is the Crucible of the Unbroken unlocked?");
        yield return Step.Wait(0.5);
        GameUi.Send(CrucibleWindows.Boards, 2, (int)board.Number);
        yield return Step.Wait(0.5);
        GameUi.Send(CrucibleWindows.Boards, 1, (int)board.Number);
        yield return Step.Until(() => CrucibleWindows.IsTeamReady, 10, "The board didn't open. Is it unlocked?");
        yield return Step.Wait(0.5);
    }

    private IEnumerable<Step> BuildTeam(CrucibleBoardInfo board)
    {
        var goal = CrucibleTeams.Choose(this.KnownFamiliars(), this.Settings.GetTeamOptions(), board.Places);
        if (goal.Count == 0)
            throw new RoutineException(this.Settings.Team == CrucibleTeamChoice.Own ? "Pick a team for the Crucible first." : "No familiar fits your settings for the Crucible.");

        for (var tries = 0; CrucibleWindows.ReadTeam().FirstOrDefault(x => !goal.Contains(x.Number)) is { } extra; tries++)
        {
            var count = CrucibleWindows.ReadTeam().Count;
            if (tries > CrucibleTeams.Largest)
                throw new RoutineException("The team doesn't get smaller.");
            GameUi.Send(CrucibleWindows.Team, 2, extra.Row);
            yield return Step.Until(() => GameUi.IsOpen(CrucibleWindows.Menu), 4, "The menu of a familiar didn't open.");
            yield return Step.Wait(0.2);
            // Its first entry takes the familiar out.
            GameUi.Send(CrucibleWindows.Menu, 0, 0, 0);
            yield return Step.Until(() => CrucibleWindows.ReadTeam().Count < count, 4, $"{CrucibleSheets.NameOf(extra.Number)} didn't leave the team.");
            yield return Step.Wait(0.2);
        }

        var missing = goal.Where(x => !IsInTeam(x)).ToHashSet();
        if (missing.Count > 0)
        {
            GameUi.Send(CrucibleWindows.Team, 5);
            yield return Step.Until(() => GameUi.IsOpen(CrucibleWindows.Bestiary), 8, "The bestiary didn't open.");
            yield return Step.Wait(0.5);
            yield return Step.Do(EachFamiliar(missing, (number, place) => Add(missing, number, place)));
            if (missing.Count > 0)
                throw new RoutineException($"{CrucibleSheets.NameOf(missing.First())} isn't in the bestiary.");
            GameUi.Send(CrucibleWindows.Bestiary, 0);
            yield return Step.Until(() => !GameUi.IsOpen(CrucibleWindows.Bestiary), 3);
        }

        // They grow on the board, so their ranks have to be read again.
        this.Collection.Outdated.UnionWith(goal);
        config.Save();
    }

    private IEnumerable<Familiar> KnownFamiliars()
    {
        var known = this.Collection.Familiars.ToDictionary(x => x.Number);
        return (CrucibleSheets.Owned() ?? []).Select(x => known.GetValueOrDefault(x) ?? new Familiar(x, CrucibleSheets.Familiars[x].Family, 0, 0));
    }

    private static bool IsInTeam(uint number) => CrucibleWindows.ReadTeam().Any(x => x.Number == number);

    private static IEnumerable<Step> Add(HashSet<uint> missing, uint number, int place)
    {
        for (var tries = 0; tries < 3 && !IsInTeam(number); tries++)
        {
            CrucibleWindows.ClickFamiliar(place);
            yield return Step.Until(() => IsInTeam(number), 2.5);
        }

        if (!IsInTeam(number))
            throw new RoutineException($"The game doesn't take {CrucibleSheets.NameOf(number)} into the team.");
        missing.Remove(number);
        yield return Step.Wait(0.2);
    }

    private IEnumerable<Step> Challenge()
    {
        const int patience = 40;
        yield return Step.Until(() => GameUi.IsOpen(CrucibleWindows.Board), 10, "The window of the board didn't open.");
        if (QuestManager.IsQuestComplete(DegreeQuest))
        {
            GameUi.Send(CrucibleWindows.Board, 2, (int)this.Settings.Degree);
            yield return Step.Wait(0.5);
        }

        yield return Step.Until(() => !GameUi.IsOpen(GameUi.YesNo), 10, "There is a question that Tireless Duty doesn't know. Answer it yourself.");
        GameUi.Send(CrucibleWindows.Board, 8);
        for (var i = 0; i < patience && !GameUi.IsOpen(GameUi.DutyReady); i++)
        {
            // It asks when the team could be bigger.
            GameUi.Answer(true);
            yield return Step.Wait(0.5);
        }

        if (!GameUi.IsOpen(GameUi.DutyReady))
            throw new RoutineException("The game didn't let you in. Its message in the chat says why.");
    }
}
