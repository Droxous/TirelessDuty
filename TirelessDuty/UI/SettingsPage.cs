using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using TirelessDuty.Core;
using TirelessDuty.Crucible;
using TirelessDuty.DeepDungeons;
using TirelessDuty.Driving;
using TirelessDuty.Plugins;
using TirelessDuty.Game;

namespace TirelessDuty.UI;

internal sealed class SettingsPage(App app, Widgets ui)
{
    private const float ComboWidth = 260;

    private static readonly (string Name, string What)[] Partners =
    [
        ("TirelessNavigation", "Walks. Nothing works without it."),
        ("BossMod", "Dodges in fights. Tireless Boss, BossMod or BossModReborn."),
        ("TirelessCombat", "Fights. Tireless Combat, Wrath Combo or Rotation Solver."),
        ("WrathCombo", "Fights. Tireless Combat, Wrath Combo or Rotation Solver."),
        ("RotationSolver", "Fights. Tireless Combat, Wrath Combo or Rotation Solver."),
        (AutoRetainer.Name, "Sends out retainers and submersibles, also of other characters."),
        (Lifestream.Name, "Changes the character."),
        ("Tireless", "Does the quests that open a duty."),
        ("Avarice", "Knows where the next attack wants you to stand."),
        (LazyLoot.Name, "Rolls on the loot of a party."),
        (Gearsetter.Name, "Knows better gear."),
        (Stylist.Name, "Knows better gear, for all gearsets."),
        (GlamourLog.Name, "Stores glamour, and knows what is missing."),
        (TirelessShopper.Name, "Buys what is on your lists."),
        (Knightshopper.Name, "Buys what is on your lists."),
        (Artisan.Name, "Crafts while you wait in the queue."),
        (JunkAway.Name, "Tidies up the bags."),
    ];

    private readonly CruciblePanel crucible = new(app, ui);
    private readonly DeepDungeonPanel deepDungeons = new(app, ui);
    private string profileName = "";
    private string? profileProblem;
    private string? teamProblem;
    private string? deleting;
    private string? messageResult;

    private Configuration Config => app.Config;

    public void Draw()
    {
        using var tabs = ImRaii.TabBar("settings");
        if (!tabs)
            return;
        this.DrawTab("Queue", this.DrawQueue);
        this.DrawTab("In a duty", this.DrawDuty);
        this.DrawTab("Fighting", this.DrawFighting);
        this.DrawTab("Companions", this.DrawCompanions);
        this.DrawTab("Crucible", this.crucible.Draw);
        this.DrawTab("Deep dungeons", this.deepDungeons.Draw);
        this.DrawTab("Team", this.DrawTeam);
        this.DrawTab("Profiles", this.DrawProfiles);
        this.DrawTab("Messages", this.DrawMessages);
        this.DrawTab("Display", this.DrawDisplay);
        this.DrawTab("Other plugins", this.DrawPlugins);
    }

    private void DrawTab(string name, Action draw)
    {
        using var tab = ImRaii.TabItem(name);
        if (!tab)
            return;
        using var content = ImRaii.Child(name, Vector2.Zero);
        if (content)
            draw();
    }

    private void Toggle(string label, bool value, Action<bool> set, string? help = null) => ui.Toggle(label, value, x =>
    {
        set(x);
        app.ConfigChanged();
    }, help);

    private void Number(string label, int value, int min, int max, Action<int> set, string? help = null) => ui.Number(label, value, min, max, x =>
    {
        set(x);
        app.ConfigChanged();
    }, value == 0 && min == 0 ? "off" : "", help);

    private void Choose<T>(string id, T value, Func<T, string> name, Action<T> set)
        where T : struct, Enum => ui.EnumCombo(id, value, name, x =>
    {
        set(x);
        app.ConfigChanged();
    }, ComboWidth * app.Scale);

    private void Range(string label, float value, Action<float> set)
    {
        ImGui.SetNextItemWidth(130 * app.Scale);
        if (!ImGui.InputFloat(label, ref value, 0.1f, 1, "%.1f"))
            return;
        set(Math.Clamp(value, 1, 25));
        app.ConfigChanged();
    }

    private void DrawJobs()
    {
        var chosen = this.Config.WallToWallJobs;
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using var combo = ImRaii.Combo("##jobs", Language.Of(chosen.Count == 0 ? "With any job" : string.Join(", ", chosen.Select(HistoryPage.JobName))), ImGuiComboFlags.HeightLarge);
        if (!combo)
            return;
        if (ImGui.Selectable(Language.Of("With any job"), chosen.Count == 0, ImGuiSelectableFlags.DontClosePopups))
        {
            chosen.Clear();
            app.ConfigChanged();
        }

        foreach (var job in JobGroups.Jobs)
        {
            var on = chosen.Contains(job);
            if (!ImGui.Checkbox(Language.Of(HistoryPage.JobName(job)), ref on))
                continue;
            if (on)
                chosen.Add(job);
            else
                chosen.Remove(job);
            app.ConfigChanged();
        }
    }

    private static string NameOf(Targeting targeting) => targeting switch
    {
        Targeting.HighestMax => "The most health when full",
        Targeting.LowestMax => "The least health when full",
        Targeting.HighestCurrent => "The most health now",
        Targeting.LowestCurrent => "The least health now",
        Targeting.Nearest => "The nearest",
        Targeting.Furthest => "The farthest",
        _ => "Whom I target",
    };

    private void DrawQueue()
    {
        ui.SectionTitle("With real players");
        this.Toggle("Accept the duty when it is ready", this.Config.AutoAccept, x => this.Config.AutoAccept = x,
            "What came up is checked first: a duty or party setting that you didn't ask for is never accepted.");
        this.Number("seconds before accepting", this.Config.AcceptDelay, 0, 30, x => this.Config.AcceptDelay = x);
        this.Toggle("Queue for several duties at once", this.Config.QueueTogether, x => this.Config.QueueTogether = x,
            "Up to five duties with real players that are on the list, and whichever is ready first is played. Not for roulettes, high-end duties and those with another gearset.");
        this.Number("minutes in the queue at most", this.Config.LongestWait, 0, 240, x => this.Config.LongestWait = x);
        this.Toggle("Lead as the tank when there is a path", this.Config.LeadAsTank, x => this.Config.LeadAsTank = x,
            "Off: you walk yourself as the tank, and Tireless Duty fights. With any other role it follows the tank.");
        if (this.Config.LeadAsTank)
        {
            this.Toggle("Pull more while the healer copes", this.Config.PullByHealer, x => this.Config.PullByHealer = x,
                "Starts with one group of enemies at a time. When your health and the healer's mana stay high it takes the next one along, and after a close call or a defeat it pulls less again.");
        }

        this.Number("seconds before a tank pulls in a trial", this.Config.PullDelay, 5, 120, x => this.Config.PullDelay = x);
        this.Number("seconds before leaving a finished duty", this.Config.LeaveDelay, 5, 300, x => this.Config.LeaveDelay = x,
            "Leaves time to roll on the loot.");

        ui.SectionTitle("When somebody writes to you", "A message to you, or in your party while you are in a duty.");
        this.Choose("##spoken", this.Config.WhenSpokenTo, x => x switch
        {
            WhenSpokenTo.TellMe => "Tell me, with a sound",
            WhenSpokenTo.Pause => "Tell me and pause",
            _ => "Do nothing",
        }, x => this.Config.WhenSpokenTo = x);
        ui.Tooltip("While it is paused your character stands still, also in a fight.");
    }

    private void DrawDuty()
    {
        ui.SectionTitle("In a duty");
        this.Toggle("Open coffers", this.Config.Loot, x => this.Config.Loot = x);
        if (this.Config.Loot)
        {
            this.Toggle("Only those of bosses", this.Config.OnlyBossLoot, x => this.Config.OnlyBossLoot = x);
            if (!this.Config.OnlyBossLoot)
                this.Number("yalms to go for a coffer beside the path", this.Config.LootWithin, 0, 60, x => this.Config.LootWithin = x);
        }

        this.Choose("Roll on the loot of a party", this.Config.Roll, x => x switch
        {
            LootRoll.Need => "Need, if you can",
            LootRoll.Greed => "Greed",
            LootRoll.Pass => "Pass",
            _ => "I do that myself",
        }, x => this.Config.Roll = x);
        ui.Tooltip("LazyLoot does that, and its own rules for single items and duties come first.");
        if (this.Config.Roll != LootRoll.Nothing && !Ipc.IsLoaded(LazyLoot.Name))
            Widgets.Text("LazyLoot isn't installed.", Theme.Warning);
        this.Toggle("Leave when it is done", this.Config.Leave, x => this.Config.Leave = x, "Off: Tireless Duty stops after the first duty and leaves you inside.");
        this.Number("seconds before leaving without real players", this.Config.OwnLeaveDelay, 0, 300, x => this.Config.OwnLeaveDelay = x);
        this.Toggle("Pull wall to wall with NPCs", this.Config.WallToWall, x => this.Config.WallToWall = x, "Uses the steps of a path that are made for it. Never with real players.");
        if (this.Config.WallToWall)
            this.DrawJobs();
        this.Toggle("Pull wall to wall in an unrestricted party", this.Config.UnrestrictedWallToWall, x => this.Config.UnrestrictedWallToWall = x);
        this.Number("defeats before giving up without real players", this.Config.MostDeaths, 0, 50, x => this.Config.MostDeaths = x);

        this.Toggle("Learn from defeats", this.Config.LearnFromDefeats, x => this.Config.LearnFromDefeats = x,
            "After a defeat it waits until your strong actions are ready. After two by the same enemy it also eats what you picked under Chores, wears better gear before the next run and pulls less, until the duty is won.");

        ui.SectionTitle("Leveling");
        this.Toggle("Play what gives the most experience", this.Config.LevelFastest, x => this.Config.LevelFastest = x,
            "The dungeon for your level is played twice first. After that it is whatever gave you the most experience per hour at about this level.");
        this.Toggle("Get gear for the next dungeon", this.Config.GearForLevel, x => this.Config.GearForLevel = x, "When your item level is too low for it, better gear that you have is put on first.");
        if (this.Config.GearForLevel)
        {
            this.Toggle("Buy what is missing", this.Config.BuyGear, x => this.Config.BuyGear = x,
                "From NPCs, for gil, and only when it is enough for the dungeon afterwards. Only from shops in places whose aetheryte you know.");
            if (this.Config.BuyGear)
                this.Number("gil at most for one dungeon", this.Config.MostGilForGear, 1000, 9999999, x => this.Config.MostGilForGear = x);
        }

        ui.SectionTitle("Paths");
        this.Toggle("Repair paths", this.Config.RepairPaths, x => this.Config.RepairPaths = x,
            "Where there is no way on it tries to get past, and remembers what worked. It rests before places where you died, and takes another path when one didn't work twice in a row.");
        this.Toggle("Learn paths", this.Config.LearnPaths, x => this.Config.LearnPaths = x, "Writes down the way through a dungeon without a path. It is only used once you switch it on.");
        this.Toggle("Use the paths of an installed AutoDuty", this.Config.UseAutoDutyPaths, x =>
        {
            this.Config.UseAutoDutyPaths = x;
            app.Paths.Reload();
        }, "They are only read, never changed.");

        ui.SectionTitle("When there is no way on");
        this.Number("seconds without getting anywhere", this.Config.StuckAfter, 0, 120, x => this.Config.StuckAfter = x, "Then another way is looked for.");
        this.Number("steps to go back", this.Config.StuckReturn, 0, 20, x => this.Config.StuckReturn = x,
            "If that doesn't help either, Tireless Navigation makes a new map of the place. After that Tireless Duty gives up.");
    }

    private void DrawFighting()
    {
        ui.SectionTitle("Who fights");
        this.Choose("##rotation", this.Config.Rotation, x => x switch
        {
            RotationChoice.Automatic => "What is installed",
            RotationChoice.TirelessCombat => "Tireless Combat",
            RotationChoice.WrathCombo => "Wrath Combo",
            RotationChoice.RotationSolver => "Rotation Solver",
            _ => "I fight myself",
        }, x => this.Config.Rotation = x);

        ui.SectionTitle("Whom to attack first");
        this.Choose("As a tank", this.Config.TankTargets, NameOf, x => this.Config.TankTargets = x);
        this.Choose("As anyone else", this.Config.OtherTargets, NameOf, x => this.Config.OtherTargets = x);

        ui.SectionTitle("Where to stand", "Tireless Boss, BossMod or BossModReborn dodges, when it is installed.");
        this.Range("yalms from the target in melee", this.Config.MeleeRange, x => this.Config.MeleeRange = x);
        this.Range("yalms from the target from afar", this.Config.FarRange, x => this.Config.FarRange = x);
        this.Toggle("Stay behind the target with melee jobs", this.Config.KeepBehind, x => this.Config.KeepBehind = x);
        this.Toggle("Stand where Avarice wants it with melee jobs", this.Config.UseAvarice, x => this.Config.UseAvarice = x,
            "Goes behind the target or to its side, as the next attack needs it. Comes before the setting above, when Avarice is installed.");
    }

    private void DrawCompanions()
    {
        ui.SectionTitle("Trust");
        this.Choose("##trust", this.Config.Trust, x => x switch
        {
            TrustChoice.Own => "My own party",
            TrustChoice.LevelThem => "Level the Scions, the lowest first",
            TrustChoice.LevelMe => "The highest, so that the best duty is open",
            _ => "The party the game proposes",
        }, x => this.Config.Trust = x);
        if (this.Config.Trust == TrustChoice.Own)
        {
            Widgets.Wrapped("Pick three or more. When someone doesn't fit into a party, the next one is taken, and then whoever is left.", Theme.Muted);
            foreach (var name in this.Config.KnownScions)
            {
                var on = this.Config.TrustMembers.Contains(name);
                if (!ImGui.Checkbox(Language.Of(name), ref on))
                    continue;
                if (on)
                    this.Config.TrustMembers.Add(name);
                else
                    this.Config.TrustMembers.Remove(name);
                app.ConfigChanged();
            }

            if (ui.Button("scions", FontAwesomeIcon.Sync, this.Config.KnownScions.Count == 0 ? "Read who there is" : "Read again", enabled: !app.Session.IsRunning) &&
                app.Session.ReadScions() is { } problem)
                Chat.Complain(problem);
            ui.Tooltip("Opens the game's Trust window for a moment.");
        }

        ui.SectionTitle("Squadron");
        this.Toggle("Take the lowest members along", this.Config.LevelSquadron, x => this.Config.LevelSquadron = x, "Off: whoever is picked in the squadron's window.");
    }

    private void DrawTeam()
    {
        var team = app.Session.Team;
        ui.SectionTitle("Several of your own characters", "Each one runs in its own game with Tireless Duty. One of them leads, and the others come along: into the party, into the queue and step by step along the path.");
        foreach (var role in Enum.GetValues<TeamRole>())
        {
            if (role != TeamRole.Alone)
                ImGui.SameLine();
            if (ImGui.RadioButton(Language.Of(role switch
                {
                    TeamRole.Leader => "Lead",
                    TeamRole.Member => "Come along",
                    _ => "Alone",
                }), team.Role == role) && team.Role != role)
                this.teamProblem = team.Start(role);
        }

        if (this.teamProblem is not null)
            Widgets.Wrapped(this.teamProblem, Theme.Warning);

        switch (team.Role)
        {
            case TeamRole.Leader:
                var members = team.Members.ToList();
                if (members.Count == 0)
                    Widgets.Text("Nobody is connected yet.", Theme.Muted);
                foreach (var (who, isInParty, state) in members)
                {
                    Widgets.Text(who.Name, Theme.Text);
                    ImGui.SameLine();
                    Widgets.Text(!isInParty ? "not in the party yet" : state is { IsPlaying: true } ? "on the way" : state is { IsFree: true } ? "ready" : "busy", Theme.Muted);
                }

                break;
            case TeamRole.Member:
                Widgets.Text(team.LeaderName is { } leader ? $"Following {leader}" : team.Problem ?? "Looking for the leader", team.LeaderName is null ? Theme.Warning : Theme.Good);
                break;
        }

        ui.SectionTitle("Connection", "Leave the team to change this.");
        using var disabled = ImRaii.Disabled(team.Role != TeamRole.Alone);
        this.Input("Password", this.Config.TeamPassword, x => this.Config.TeamPassword = x);
        ui.Tooltip("Has to be the same for the whole team. It isn't sent, but only use this in a network that you trust.");
        this.Input("Address of the leader", this.Config.TeamAddress, x => this.Config.TeamAddress = x);
        ui.Tooltip("127.0.0.1 is this computer.");
        this.Number("is the port", this.Config.TeamPort, 1024, 65535, x => this.Config.TeamPort = x);
        this.Toggle("When leading, let other computers in", this.Config.TeamFromOutside, x => this.Config.TeamFromOutside = x);
    }

    private void Input(string label, string value, Action<string> set)
    {
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        if (ImGui.InputText(Language.Of(label), ref value, 100))
            set(value.Trim());
        if (ImGui.IsItemDeactivatedAfterEdit())
            app.ConfigChanged();
    }

    private void DrawProfiles()
    {
        ui.SectionTitle("Profiles", "A profile has the list, the chores and all settings, apart from those under Display. What you change belongs to the profile in use.");
        foreach (var name in app.Profiles.Names)
        {
            using var id = ImRaii.PushId(name);
            var isUsed = name == this.Config.Profile;
            if (ImGui.RadioButton(name, isUsed) && !isUsed)
                this.profileProblem = app.UseProfile(name);
            if (name == Profiles.Default || isUsed)
                continue;
            ImGui.SameLine();
            var sure = this.deleting == name;
            if (!ui.IconButton("delete", sure ? FontAwesomeIcon.Check : FontAwesomeIcon.Trash, sure ? "Click again to delete it" : "Delete", sure ? Theme.Danger : null))
                continue;
            if (sure)
                app.Profiles.Delete(name);
            this.deleting = sure ? null : name;
            break;
        }

        if (Svc.PlayerState.ContentId is > 0 and var character)
        {
            var isOwn = this.Config.ProfileOf.GetValueOrDefault(character) == this.Config.Profile;
            this.Toggle($"Always use {this.Config.Profile} for {Svc.PlayerState.CharacterName}", isOwn, x =>
            {
                if (x)
                    this.Config.ProfileOf[character] = this.Config.Profile;
                else
                    this.Config.ProfileOf.Remove(character);
            });
        }

        ImGui.Dummy(ui.S(0, 4));
        ImGui.SetNextItemWidth(200 * app.Scale);
        ImGui.InputTextWithHint("##name", Language.Of("Name of a new profile"), ref this.profileName, 40);
        var hasName = this.profileName.Trim().Length > 0 && !app.Session.IsRunning;
        ImGui.SameLine();
        if (ui.Button("copy", FontAwesomeIcon.Copy, "Copy the one in use", enabled: hasName))
            this.Created(app.Profiles.Create(this.profileName));
        ImGui.SameLine();
        if (ui.Button("import", FontAwesomeIcon.FileImport, "From the clipboard", enabled: hasName))
            this.Created(app.Profiles.Import(this.profileName, ImGui.GetClipboardText()));
        ui.Tooltip("Commands of other plugins and what happens at the end aren't taken over.");
        if (this.profileProblem is not null)
            Widgets.Wrapped(this.profileProblem, Theme.Warning);
        if (ui.Button("export", FontAwesomeIcon.FileExport, "Copy this profile to the clipboard"))
            ImGui.SetClipboardText(app.Profiles.Export());
    }

    private void Created(string? problem)
    {
        this.profileProblem = problem;
        if (problem is null)
            this.profileName = "";
    }

    private void DrawMessages()
    {
        ui.SectionTitle("Messages to your phone", "Through a channel of your own Discord server: when the list is done or stops, when you have to walk yourself, and when somebody writes to you.");
        Widgets.Wrapped("In Discord, open the settings of the channel, then Integrations, Webhooks, New Webhook, Copy Webhook URL. Whoever has this link can write in the channel, so keep it to yourself.", Theme.Muted);
        var address = this.Config.Webhook;
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        if (ImGui.InputTextWithHint("##webhook", Language.Of("Link of the webhook"), ref address, 300, ImGuiInputTextFlags.Password))
        {
            this.Config.Webhook = address.Trim();
            this.messageResult = null;
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            app.ConfigChanged();
        if (this.Config.Webhook.Length == 0)
            return;
        ImGui.SameLine();
        if (ui.Button("try", FontAwesomeIcon.PaperPlane, "Send a test"))
        {
            this.messageResult = "Sending";
            _ = this.TryMessage();
        }

        if (Webhook.FindProblem(this.Config.Webhook) is { } problem)
            Widgets.Wrapped(problem, Theme.Warning);
        else if (this.messageResult is not null)
            Widgets.Text(this.messageResult, Theme.Muted);
        Widgets.Wrapped("Neither names nor what somebody wrote is sent.", Theme.Muted);
    }

    private async Task TryMessage() => this.messageResult = await app.Messenger.SendAsync(this.Config.Webhook, "This is a test. Messages from Tireless Duty arrive here.") ?? "Sent. Have a look at the channel.";

    private void DrawLanguage()
    {
        ImGui.SetNextItemWidth(ComboWidth * app.Scale);
        using var combo = ImRaii.Combo(Language.Of("Language"), Language.Of(Language.All.FirstOrDefault(x => x.Code == this.Config.Language).Name ?? this.Config.Language));
        foreach (var (code, name) in combo ? Language.All : [])
        {
            if (!ImGui.Selectable(Language.Of(name), code == this.Config.Language))
                continue;
            this.Config.Language = code;
            app.ConfigChanged();
            app.UseLanguage();
        }
    }

    private void DrawDisplay()
    {
        this.Toggle("Open Tireless Duty when you log in", this.Config.OpenAtLogin, x => this.Config.OpenAtLogin = x);
        this.DrawLanguage();
        ui.SectionTitle("Small window");
        this.Toggle("Show it", this.Config.ShowOverlay, x => this.Config.ShowOverlay = x);
        this.Toggle("Only while something is running", this.Config.OverlayOnlyWhenRunning, x => this.Config.OverlayOnlyWhenRunning = x);
        this.Toggle("With buttons for the chores", this.Config.OverlayChores, x => this.Config.OverlayChores = x);
        this.Toggle("Lock its place", this.Config.OverlayLocked, x => this.Config.OverlayLocked = x);
        this.Toggle("Without a background", this.Config.OverlayPlain, x => this.Config.OverlayPlain = x);
        this.Toggle("Grow upwards", this.Config.OverlayGrowsUp, x => this.Config.OverlayGrowsUp = x, "For a place at the bottom of the screen.");

        ui.SectionTitle("World");
        this.Toggle("Turn the camera the way you walk", this.Config.TurnCamera, x => this.Config.TurnCamera = x,
            "Switches that on in Tireless Navigation while something is running, and off again at the end.");
        this.Number("steps of the path are drawn", this.Config.DrawSteps, 0, 50, x => this.Config.DrawSteps = x);
        this.Toggle("Don't draw the world while something is running", this.Config.HideWorld, x => this.Config.HideWorld = x,
            "Saves power. The windows stay, and the world is back as soon as you stop or pause.");
    }

    private void DrawPlugins()
    {
        ui.SectionTitle("Tireless");
        this.Toggle("Run duties for Tireless", this.Config.AnswerForAutoDuty, x => this.Config.AnswerForAutoDuty = x,
            "Tireless asks AutoDuty to run its dungeons. Tireless Duty answers in its place, as long as AutoDuty isn't switched on.");
        Widgets.Wrapped(app.AnswersForAutoDuty ? "Tireless Duty answers for AutoDuty now." : this.Config.AnswerForAutoDuty ? "AutoDuty is switched on, so it answers itself." : "Off.",
            app.AnswersForAutoDuty ? Theme.Good : Theme.Muted);

        ui.SectionTitle("Real players");
        this.Toggle("Other plugins may queue with real players", this.Config.OthersMayMatch, x => this.Config.OthersMayMatch = x,
            "Off: only you can start a duty with other players.");

        ui.SectionTitle("What works together", "Tireless Navigation is needed. The others are only for what they are good at.");
        foreach (var (name, what) in Partners)
        {
            var isThere = Ipc.IsLoaded(name) || name switch
            {
                "TirelessNavigation" => app.Navigation.FindProblem() is null,
                "BossMod" => app.BossMod.IsAvailable,
                _ => false,
            };
            Widgets.Text(isThere ? "installed" : "missing", isThere ? Theme.Good : Theme.Faint);
            ImGui.SameLine(90 * app.Scale);
            Widgets.Text(name, Theme.Text);
            ImGui.SameLine(240 * app.Scale);
            Widgets.Wrapped(what, Theme.Muted);
        }
    }
}
