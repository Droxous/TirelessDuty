using System.Net.Http;
using System.Text;
using TirelessDuty.Core;
using TirelessDuty.UI;

namespace TirelessDuty.Game;

/// <summary>Tells the player something, on the screen and, when they want that, in their own Discord server.</summary>
internal sealed class Messenger(Configuration config) : IDisposable
{
    private readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static void Show(string text) =>
        Svc.Notifications.AddNotification(new Dalamud.Interface.ImGuiNotification.Notification
        {
            Title = "Tireless Duty",
            Content = Language.Of(text),
            InitialDuration = TimeSpan.FromSeconds(12),
        });

    /// <summary>Only to Discord, for someone who isn't at the screen.</summary>
    public void Send(string text)
    {
        if (config.Webhook.Length > 0 && Webhook.FindProblem(config.Webhook) is null)
            _ = this.SendAsync(config.Webhook, Language.Of(text));
    }

    /// <summary>Returns why it didn't arrive, or null.</summary>
    public async Task<string?> SendAsync(string address, string text)
    {
        if (Webhook.FindProblem(address) is { } problem)
            return problem;
        try
        {
            using var content = new StringContent(Webhook.Write(text), Encoding.UTF8, "application/json");
            using var response = await this.client.PostAsync(new Uri(address), content);
            if (response.IsSuccessStatusCode)
                return null;
            // Without the address, since that is a secret.
            Svc.Log.Warning($"Discord didn't take the message: {(int)response.StatusCode}");
            return $"Discord didn't take the message ({(int)response.StatusCode}).";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ObjectDisposedException)
        {
            Svc.Log.Warning($"The message couldn't be sent: {e.GetType().Name}");
            return "The message couldn't be sent.";
        }
    }

    public void Dispose() => this.client.Dispose();
}
