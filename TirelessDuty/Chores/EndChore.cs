using System.ComponentModel;
using System.Diagnostics;
using TirelessDuty.Core;
using TirelessDuty.Game;
using TirelessDuty.Plugins;

namespace TirelessDuty.Chores;

public enum EndAction
{
    Nothing,
    LogOut,
    CloseGame,
    ShutDown,

    /// <summary>AutoRetainer goes on with all characters.</summary>
    MultiMode,
    NightMode,
}

/// <summary>What happens when everything is done. The player has a moment to stop it.</summary>
internal sealed class EndChore(Configuration config) : Chore
{
    private const int Warning = 20;

    public override string Title => NameOf(config.AtTheEnd);

    public override string Description => "";

    public override bool ChangesCharacter => true;

    public static string NameOf(EndAction action) => action switch
    {
        EndAction.LogOut => "Log out",
        EndAction.CloseGame => "Close the game",
        EndAction.ShutDown => "Shut the computer down",
        EndAction.MultiMode => "Start AutoRetainer's multi mode",
        EndAction.NightMode => "Start AutoRetainer's night mode",
        _ => "Do nothing",
    };

    public override string? FindProblem() =>
        config.AtTheEnd is EndAction.MultiMode or EndAction.NightMode && !AutoRetainer.IsAvailable ? "AutoRetainer isn't installed." : null;

    public override bool IsNeeded() => config.AtTheEnd != EndAction.Nothing || config.EndSound > 0 || config.EndSoundFile.Length > 0;

    public override IEnumerable<Step> Run()
    {
        if (config.EndSoundFile.Length == 0)
            GameChat.Play(config.EndSound);
        else if (SoundFile.Play(config.EndSoundFile, config.EndSoundVolume) is { } silent)
            Svc.Log.Warning($"{config.EndSoundFile}: {silent}");
        var action = config.AtTheEnd;
        if (action == EndAction.Nothing)
            yield break;

        for (var left = action is EndAction.MultiMode or EndAction.NightMode ? 3 : Warning; left > 0; left--)
        {
            this.Status = $"{NameOf(action)} in {left} s. Stop to stay here";
            yield return Step.Wait(1);
        }

        if (!config.KeepEndAction)
        {
            config.AtTheEnd = EndAction.Nothing;
            config.Save();
        }

        switch (action)
        {
            case EndAction.LogOut:
                GameChat.Send("/logout");
                yield return Step.Until(() => GameUi.Answer(true), 10, "The game didn't let you log out.");
                yield return Step.Until(() => !Svc.ClientState.IsLoggedIn, 40);
                break;
            case EndAction.CloseGame:
                Svc.Commands.ProcessCommand("/xlkill");
                break;
            case EndAction.ShutDown:
                ShutDown();
                Svc.Commands.ProcessCommand("/xlkill");
                break;
            case EndAction.MultiMode:
                Svc.Commands.ProcessCommand("/ays multi e");
                break;
            case EndAction.NightMode:
                Svc.Commands.ProcessCommand("/ays night e");
                break;
        }
    }

    /// <summary>Windows warns for a minute, so that other work can be saved.</summary>
    private static void ShutDown()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("shutdown", "/s /t 60") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Win32Exception e)
        {
            Svc.Log.Error(e, "The computer can't be shut down");
            throw new RoutineException("The computer can't be shut down from here.");
        }
    }
}
