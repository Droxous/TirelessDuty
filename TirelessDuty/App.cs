using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using Dalamud.Plugin;
using TirelessDuty.Core;
using TirelessDuty.Driving;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty;

/// <summary>Everything that lives as long as the plugin.</summary>
internal sealed class App : IDisposable
{
    private readonly Endpoints endpoints;

    public App()
    {
        this.Config = Configuration.Load();
        this.Catalog = new Catalog();
        this.Paths = new PathLibrary(this.Config);
        this.Navigation = new Navigation();
        this.BossMod = new BossMod();
        this.Rotation = new Rotation(this.Config);
        this.Session = new Session(this.Config, this.Catalog, this.Paths, this.Navigation, this.BossMod, this.Rotation);
        this.endpoints = new Endpoints(this);
        Svc.Framework.Update += this.OnUpdate;
        Svc.PluginInterface.ActivePluginsChanged += this.OnPluginsChanged;
    }

    public Configuration Config { get; }

    public Catalog Catalog { get; }

    public PathLibrary Paths { get; }

    public Navigation Navigation { get; }

    public BossMod BossMod { get; }

    public Rotation Rotation { get; }

    public Session Session { get; }

    /// <summary>A path that the player records by hand.</summary>
    public PathRecorder? Recorder { get; private set; }

    public bool AnswersForAutoDuty => this.endpoints.AnswersForAutoDuty;

    public float Scale => ImGuiHelpers.GlobalScale;

    public IDisposable PushIconFont() => Svc.PluginInterface.UiBuilder.IconFontHandle.Push();

    public void ConfigChanged()
    {
        this.Config.Save();
        this.endpoints.Refresh();
    }

    public void StartPlan()
    {
        if (this.Session.Start(this.Config.Plan, this.Config.Rules) is { } problem)
            Svc.Chat.PrintError(problem, "Tireless Duty");
    }

    public void StartHere()
    {
        if (this.Session.StartHere() is { } problem)
            Svc.Chat.PrintError(problem, "Tireless Duty");
    }

    /// <summary>Puts every roulette that still has a bonus and can be queued for on the list. Returns how many.</summary>
    public int AddDailyRoulettes()
    {
        var added = 0;
        foreach (var roulette in this.Catalog.Roulettes)
        {
            var entry = PlanEntry.Roulette(roulette.Id);
            if (this.Config.Plan.Contains(entry) || !Catalog.HasBonus(roulette.Id) || this.Catalog.FindProblem(entry) is not null)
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
                Svc.Chat.PrintError($"The path can't be saved: {e.Message}", "Tireless Duty");
                return;
            }
        }

        this.Recorder = null;
    }

    public void Dispose()
    {
        Svc.PluginInterface.ActivePluginsChanged -= this.OnPluginsChanged;
        Svc.Framework.Update -= this.OnUpdate;
        this.endpoints.Dispose();
        this.Session.Dispose();
        this.Rotation.Dispose();
        this.BossMod.Dispose();
        this.Navigation.Dispose();
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            this.Session.Update();
            if (this.Recorder is { } recorder && Player.InDuty && !Player.IsLoading)
                recorder.Observe(this.Session.Look());
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Tireless Duty stopped because of an error");
            this.Session.Stop("Stopped because of an error. The Dalamud log has the details.");
        }
    }

    private void OnPluginsChanged(IActivePluginsChangedEventArgs args)
    {
        Ipc.PluginsChanged();
        this.endpoints.Refresh();
    }
}
