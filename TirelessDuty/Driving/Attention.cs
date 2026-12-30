using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using TirelessDuty.Game;

namespace TirelessDuty.Driving;

/// <summary>Calls the player when somebody writes to them while something is running.</summary>
internal sealed class Attention : IDisposable
{
    private const int Sound = 6;

    /// <summary>A talk isn't announced line by line.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(45);

    private readonly Configuration config;
    private readonly Session session;
    private readonly Messenger messenger;
    private DateTime quietUntil;

    public Attention(Configuration config, Session session, Messenger messenger)
    {
        (this.config, this.session, this.messenger) = (config, session, messenger);
        Svc.Chat.ChatMessageUnhandled += this.OnMessage;
    }

    public void Dispose() => Svc.Chat.ChatMessageUnhandled -= this.OnMessage;

    private void OnMessage(IChatMessage message)
    {
        if (this.config.WhenSpokenTo == WhenSpokenTo.Nothing || !this.session.IsRunning)
            return;
        var isTell = message.LogKind is XivChatType.TellIncoming or XivChatType.GmTell;
        var isParty = message.LogKind is XivChatType.Party or XivChatType.CrossParty or XivChatType.Alliance && this.session.IsInDuty;
        // The own character is in the party, too.
        if (!isTell && !isParty || message.Sender.TextValue.Contains(Svc.PlayerState.CharacterName, StringComparison.Ordinal))
            return;

        // Even in the middle of a talk the character stands still once it is told to.
        var pauses = this.config.WhenSpokenTo == WhenSpokenTo.Pause && !this.session.IsPaused;
        if (pauses)
            this.session.Pause(true);
        // Nobody should stand still without knowing it.
        if (!pauses && DateTime.UtcNow < this.quietUntil)
            return;
        this.quietUntil = DateTime.UtcNow + Pause;
        var text = isTell ? "Somebody sent you a message." : "Somebody in your party is writing.";
        if (this.session.IsPaused)
            text += " Tireless Duty is paused.";
        Messenger.Show(text);
        GameChat.Play(Sound);
        // Neither who it is nor what they write is anybody else's business.
        this.messenger.Send(text);
    }
}
