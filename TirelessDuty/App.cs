using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using Dalamud.Plugin;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;
using TirelessDuty.UI;

namespace TirelessDuty;

/// <summary>Everything that lives as long as the plugin.</summary>
internal sealed class App : IDisposable
{
    private readonly Endpoints endpoints;
    private readonly Attention attention;

    public App()
    {
        this.Config = Configuration.Load();
        this.Catalog = new Catalog();
        this.Paths = new PathLibrary(this.Config, this.Learned);
        this.Navigation = new Navigation();
        this.BossMod = new BossMod();
        this.Rotation = new Rotation(this.Config);
        this.Profiles = new Profiles(this.Config);
        this.UseLanguage();
        Svc.PluginInterface.LanguageChanged += this.OnLanguageChanged;
        this.History = new RunHistory(Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "runs.jsonl"));
        this.Messenger = new Messenger(this.Config);
        this.Session = new Session(this.Config, this.Catalog, this.Paths, this.Navigation, this.BossMod, this.Rotation, this.History, this.Messenger, this.Learned);
        this.attention = new Attention(this.Config, this.Session, this.Messenger);
        this.TimedStart = new TimedStart(this);
        this.CheckUp = new CheckUp(this);
        this.Parties = new PartyWatch(this);
        this.endpoints = new Endpoints(this);
        Svc.Framework.Update += this.OnUpdate;
        Svc.ClientState.Login += this.OnLogin;
        if (Svc.ClientState.IsLoggedIn)
            this.OnLogin();
        Svc.PluginInterface.ActivePluginsChanged += this.OnPluginsChanged;
    }

    public event Action? OpenRequested;

    public Configuration Config { get; }

    public Profiles Profiles { get; }

    public RunHistory History { get; }

    public Catalog Catalog { get; }

    public PathLibrary Paths { get; }

    public Navigation Navigation { get; }

    public BossMod BossMod { get; }

    public Rotation Rotation { get; }

    public Session Session { get; }

    public Messenger Messenger { get; }

    public Quests Quests { get; } = new();

    public Learned Learned { get; } = new();

    public CheckUp CheckUp { get; }

    public TimedStart TimedStart { get; }

    public PartyWatch Parties { get; }

    /// <summary>A path that the player records by hand.</summary>
    public PathRecorder? Recorder { get; private set; }

    /// <summary>The path that is being changed, and its file.</summary>
    public (StoredPath Stored, PathEdit Edit)? Editing { get; set; }

    public bool AnswersForAutoDuty => this.endpoints.AnswersForAutoDuty;

    public float Scale => ImGuiHelpers.GlobalScale;

    public IDisposable PushIconFont() => Svc.PluginInterface.UiBuilder.IconFontHandle.Push();

    public void ConfigChanged()
    {
        this.Profiles.Save();
        this.endpoints.Refresh();
    }

    public void UseLanguage() => Language.Use(this.Config.Language);

    private void OnLanguageChanged(string code) => this.UseLanguage();

    /// <summary>Switches to another profile. Returns why it can't, or null.</summary>
    public string? UseProfile(string name)
    {
        if (this.Session.IsRunning)
            return "Stop what is running first.";
        this.TimedStart.Cancel();
        var problem = this.Profiles.Use(name);
        if (problem is null)
        {
            this.Paths.Reload();
            this.endpoints.Refresh();
        }

        return problem;
    }

    public void StartPlan()
    {
        if (this.Session.Start(this.Config.Plan, this.Config.Rules) is { } problem)
            Chat.Complain(problem);
    }

    public void StartHere(int? step = null, DutyPath? path = null)
    {
        if (this.Session.StartHere(step, path) is { } problem)
            Chat.Complain(problem);
    }

    /// <summary>Puts every roulette that still has a bonus and can be queued for on the list. Returns how many.</summary>
    public int AddDailyRoulettes()
    {
        var added = 0;
        foreach (var roulette in this.Catalog.Roulettes)
        {
            var entry = PlanEntry.Roulette(roulette.Id);
            if (this.Config.Plan.Any(x => x.IsRoulette && x.Id == roulette.Id) || !Catalog.HasBonus(roulette.Id) || this.Catalog.FindProblem(entry) is not null)
                continue;
            this.Config.Plan.Add(entry);
            added++;
        }

        this.ConfigChanged();
        return added;
    }

    public void StartRecording()
    {
        if (this.Catalog.Duty(Player.CurrentDuty) is { } duty)
            this.Recorder = new PathRecorder(duty.TerritoryId, duty.Name);
    }

    public void FinishRecording(bool save)
    {
        if (save && this.Recorder is { Count: > 0 } recorder)
        {
            try
            {
                this.Paths.Save(recorder.Finish());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Svc.Log.Error(e, "The path can't be saved");
                Chat.Complain($"The path can't be saved: {e.Message}");
                return;
            }
        }

        this.Recorder = null;
    }

    public void Dispose()
    {
        Svc.PluginInterface.ActivePluginsChanged -= this.OnPluginsChanged;
        Svc.PluginInterface.LanguageChanged -= this.OnLanguageChanged;
        Svc.ClientState.Login -= this.OnLogin;
        Svc.Framework.Update -= this.OnUpdate;
        Rendering.Hide(false);
        this.endpoints.Dispose();
        this.attention.Dispose();
        this.Parties.Dispose();
        this.Session.Dispose();
        this.Messenger.Dispose();
        this.Rotation.Dispose();
        this.BossMod.Dispose();
        this.Navigation.Dispose();
    }

    private readonly ErrorWatch errors = new();
    private DateTime lastError;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);
    private DateTime nextLook;

    private void OnUpdate(IFramework framework)
    {
        if (!this.errors.IsWaiting(DateTime.UtcNow))
        {
            try
            {
                this.Session.Update();
            }
            catch (Exception e)
            {
                Svc.Log.Error(e, "An error in the session");
                if (this.errors.Add(DateTime.UtcNow))
                    this.Session.GiveUpAfterErrors();
            }
        }

        // What goes wrong here is no reason to stop a run.
        this.Try(this.TimedStart.Update);
        this.Try(this.CheckUp.Update);
        this.Try(this.Parties.Update);
        if (DateTime.UtcNow >= this.nextLook)
        {
            this.nextLook = DateTime.UtcNow + LookEvery;
            this.Try(this.endpoints.Refresh);
            this.Try(this.Paths.LookForNew);
        }

        this.Try(() =>
        {
            Rendering.Hide(this.Config.HideWorld && this.Session is { IsRunning: true, IsPaused: false });
            if (this.Recorder is { } recorder && Player.InDuty && !Player.IsLoading)
                recorder.Observe(this.Session.Look());
        });
    }

    private void Try(Action update)
    {
        try
        {
            update();
        }
        catch (Exception e)
        {
            // Not on every frame.
            if (DateTime.UtcNow - this.lastError < TimeSpan.FromSeconds(10))
                return;
            this.lastError = DateTime.UtcNow;
            Svc.Log.Error(e, "An error next to the session");
        }
    }

    private void OnLogin()
    {
        if (this.Config.OpenAtLogin)
            this.OpenRequested?.Invoke();
        // A list that visits several characters goes on with what it started with.
        if (this.Session.IsRunning || !this.Config.ProfileOf.TryGetValue(Svc.PlayerState.ContentId, out var name) || name == this.Config.Profile)
            return;
        if (this.UseProfile(name) is { } problem)
            Chat.Complain(problem);
        else
            Chat.Say($"Using the profile {name}.");
    }

    private void OnPluginsChanged(IActivePluginsChangedEventArgs args)
    {
        Ipc.PluginsChanged();
        this.endpoints.Refresh();
    }
}
