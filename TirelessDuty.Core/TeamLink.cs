using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace TirelessDuty.Core;

public enum TeamTopic
{
    Hello,

    /// <summary>How someone is doing. Sent again and again, which also shows that the connection is alive.</summary>
    State,

    /// <summary>The leader queues for a duty.</summary>
    Enter,

    /// <summary>The leader is in the duty, and says which path it walks there. Without one the others just follow.</summary>
    Course,

    /// <summary>The leader begins a step.</summary>
    Step,
    Leave,
    Stop,
}

public sealed record TeamMessage(TeamTopic Topic)
{
    public string? Nonce { get; init; }

    public string? Proof { get; init; }

    public TeamIdentity? From { get; init; }

    public PlanEntry? Entry { get; init; }

    public string? Path { get; init; }

    public uint Territory { get; init; }

    /// <summary>Tells one course from another, since it may be sent again.</summary>
    public string? Course { get; init; }

    public int Sequence { get; init; }

    public int Step { get; init; }

    public bool IsPlaying { get; init; }

    public bool IsDead { get; init; }

    /// <summary>Ready for the next duty.</summary>
    public bool IsFree { get; init; }
}

public sealed record TeamIdentity(string Name, ushort World, ulong ContentId);

/// <summary>
/// A connection between two of the player's own characters. Both sides have to prove that they know the password, which isn't sent.
/// What follows isn't encrypted, so this is for the own computer or network. Messages are read on the thread of whoever asks.
/// </summary>
public sealed class TeamLink : IDisposable
{
    /// <summary>A path is the longest message by far.</summary>
    private const int LongestMessage = 1 << 20;
    private const int LongestGreeting = 2000;

    private static readonly TimeSpan GreetingLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions Format = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    private readonly TcpClient client;
    private readonly Stream stream;
    private readonly CancellationTokenSource closing = new();
    private readonly ConcurrentQueue<TeamMessage> received = [];
    private readonly Channel<TeamMessage> outgoing = Channel.CreateUnbounded<TeamMessage>();
    private readonly byte[] buffer = new byte[8192];
    private int filled;
    private int used;
    private long heard = Environment.TickCount64;
    private volatile bool isClosed;

    private TeamLink(TcpClient client)
    {
        this.client = client;
        client.NoDelay = true;
        this.stream = client.GetStream();
    }

    public TeamIdentity Other { get; private set; } = new("", 0, 0);

    public bool IsOpen => !this.isClosed && Environment.TickCount64 - Interlocked.Read(ref this.heard) < Silence.TotalMilliseconds;

    /// <summary>Greets the other side. Closes the connection and throws when that isn't one of the team.</summary>
    /// <exception cref="IOException">The other side is gone, or doesn't know the password.</exception>
    public static async Task<TeamLink> Open(TcpClient client, bool isLeader, TeamIdentity own, string password, CancellationToken cancel)
    {
        TeamLink? link = null;
        try
        {
            link = new TeamLink(client);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(GreetingLimit);
            await link.Greet(isLeader, own, password, limit.Token).ConfigureAwait(false);
            _ = link.Read();
            _ = link.Write();
            return link;
        }
        catch (Exception e)
        {
            link?.Dispose();
            client.Dispose();
            if (e is IOException or OperationCanceledException && cancel.IsCancellationRequested)
                throw;
            throw new IOException("The other side doesn't answer as expected.", e);
        }
    }

    public void Send(TeamMessage message) => this.outgoing.Writer.TryWrite(message);

    public bool TryReceive(out TeamMessage message) => this.received.TryDequeue(out message!);

    public void Dispose()
    {
        if (this.isClosed)
            return;
        this.isClosed = true;
        this.closing.Cancel();
        this.client.Dispose();
    }

    private static string Prove(string password, bool asLeader, string leaderNonce, string memberNonce) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes($"{(asLeader ? "leader" : "member")}:{leaderNonce}:{memberNonce}")));

    private async Task Greet(bool isLeader, TeamIdentity own, string password, CancellationToken cancel)
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        TeamMessage answer;
        if (isLeader)
        {
            // Whoever comes in has to prove it first, and learns nothing before that.
            await this.WriteOne(new TeamMessage(TeamTopic.Hello) { Nonce = nonce }, cancel).ConfigureAwait(false);
            answer = await this.ReadOne(LongestGreeting, cancel).ConfigureAwait(false);
            Check(answer, Prove(password, false, nonce, answer.Nonce ?? ""));
            await this.WriteOne(new TeamMessage(TeamTopic.Hello) { From = own, Proof = Prove(password, true, nonce, answer.Nonce ?? "") }, cancel).ConfigureAwait(false);
        }
        else
        {
            var hello = await this.ReadOne(LongestGreeting, cancel).ConfigureAwait(false);
            await this.WriteOne(new TeamMessage(TeamTopic.Hello) { Nonce = nonce, From = own, Proof = Prove(password, false, hello.Nonce ?? "", nonce) }, cancel).ConfigureAwait(false);
            answer = await this.ReadOne(LongestGreeting, cancel).ConfigureAwait(false);
            Check(answer, Prove(password, true, hello.Nonce ?? "", nonce));
        }

        this.Other = answer.From ?? throw new IOException("The other side didn't say who it is.");

        static void Check(TeamMessage answer, string proof)
        {
            if (answer.Proof is not { } given || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(proof)))
                throw new IOException("The passwords aren't the same.");
        }
    }

    private async Task Read()
    {
        try
        {
            while (true)
            {
                this.received.Enqueue(await this.ReadOne(LongestMessage, this.closing.Token).ConfigureAwait(false));
                Interlocked.Exchange(ref this.heard, Environment.TickCount64);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            this.Dispose();
        }
    }

    private async Task Write()
    {
        try
        {
            await foreach (var message in this.outgoing.Reader.ReadAllAsync(this.closing.Token).ConfigureAwait(false))
                await this.WriteOne(message, this.closing.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            this.Dispose();
        }
    }

    private async Task WriteOne(TeamMessage message, CancellationToken cancel) =>
        await this.stream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, Format) + "\n"), cancel).ConfigureAwait(false);

    /// <summary>A line is a message.</summary>
    private async Task<TeamMessage> ReadOne(int longest, CancellationToken cancel)
    {
        using var line = new MemoryStream();
        while (true)
        {
            if (this.used == this.filled)
            {
                this.used = 0;
                this.filled = await this.stream.ReadAsync(this.buffer, cancel).ConfigureAwait(false);
                if (this.filled == 0)
                    throw new IOException("The other side closed the connection.");
            }

            var rest = this.buffer.AsMemory(this.used, this.filled - this.used);
            var end = rest.Span.IndexOf((byte)'\n');
            var part = end < 0 ? rest : rest[..end];
            if (line.Length + part.Length > longest)
                throw new IOException("The message is too long.");
            line.Write(part.Span);
            this.used += part.Length + (end < 0 ? 0 : 1);
            if (end < 0)
                continue;

            try
            {
                return JsonSerializer.Deserialize<TeamMessage>(line.ToArray(), Format) ?? throw new IOException("The message is empty.");
            }
            catch (JsonException e)
            {
                throw new IOException("The message can't be read.", e);
            }
        }
    }
}

/// <summary>Lets the others of the team in.</summary>
public sealed class TeamServer : IDisposable
{
    /// <summary>A full party without the leader.</summary>
    public const int Most = 7;

    private readonly TcpListener listener;
    private readonly TeamIdentity own;
    private readonly string password;
    private readonly CancellationTokenSource closing = new();
    private readonly List<TeamLink> links = [];

    /// <param name="fromOutside">Whether other computers may connect.</param>
    /// <exception cref="SocketException">The port is taken, for example.</exception>
    public TeamServer(TeamIdentity own, int port, bool fromOutside, string password)
    {
        this.own = own;
        this.password = password;
        this.listener = new TcpListener(fromOutside ? IPAddress.Any : IPAddress.Loopback, port);
        this.listener.Start();
        _ = this.Accept();
    }

    public int Port => ((IPEndPoint)this.listener.LocalEndpoint).Port;

    /// <summary>Everyone who is connected now.</summary>
    public IReadOnlyList<TeamLink> Links
    {
        get
        {
            lock (this.links)
            {
                foreach (var closed in this.links.Where(x => !x.IsOpen).ToList())
                {
                    closed.Dispose();
                    this.links.Remove(closed);
                }

                return [.. this.links];
            }
        }
    }

    public void Send(TeamMessage message)
    {
        foreach (var link in this.Links)
            link.Send(message);
    }

    public void Dispose()
    {
        this.closing.Cancel();
        this.listener.Dispose();
        lock (this.links)
        {
            foreach (var link in this.links)
                link.Dispose();
            this.links.Clear();
        }
    }

    private async Task Accept()
    {
        while (!this.closing.IsCancellationRequested)
        {
            try
            {
                var client = await this.listener.AcceptTcpClientAsync(this.closing.Token).ConfigureAwait(false);
                _ = this.LetIn(client);
            }
            catch (SocketException)
            {
                // Someone was gone before it was accepted. The next one may still come in.
                await Task.Delay(100).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task LetIn(TcpClient client)
    {
        try
        {
            var link = await TeamLink.Open(client, true, this.own, this.password, this.closing.Token).ConfigureAwait(false);
            lock (this.links)
            {
                // Someone who comes back takes the old place.
                foreach (var old in this.links.Where(x => !x.IsOpen || x.Other.ContentId == link.Other.ContentId).ToList())
                {
                    old.Dispose();
                    this.links.Remove(old);
                }

                if (this.links.Count >= Most || this.closing.IsCancellationRequested)
                    link.Dispose();
                else
                    this.links.Add(link);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Not one of the team.
        }
    }
}

/// <summary>Stays connected to the leader, and tries again when that breaks.</summary>
public sealed class TeamClient : IDisposable
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    private readonly CancellationTokenSource closing = new();
    private volatile TeamLink? link;

    public TeamClient(TeamIdentity own, string address, int port, string password) => _ = this.Connect(own, address, port, password);

    /// <summary>Null while there is no connection.</summary>
    public TeamLink? Link => this.link is { IsOpen: true } open ? open : null;

    public string? Problem { get; private set; }

    public void Dispose()
    {
        this.closing.Cancel();
        this.link?.Dispose();
    }

    private async Task Connect(TeamIdentity own, string address, int port, string password)
    {
        try
        {
            while (true)
            {
                if (this.Link is null)
                {
                    this.link?.Dispose();
                    try
                    {
                        var client = new TcpClient();
                        try
                        {
                            await client.ConnectAsync(address, port, this.closing.Token).ConfigureAwait(false);
                        }
                        catch
                        {
                            client.Dispose();
                            throw;
                        }

                        this.link = await TeamLink.Open(client, false, own, password, this.closing.Token).ConfigureAwait(false);
                        this.Problem = null;
                        if (this.closing.IsCancellationRequested)
                            this.link.Dispose();
                    }
                    catch (Exception e) when (e is SocketException or IOException)
                    {
                        this.Problem = e is SocketException ? "Nobody leads a team there." : "The leader didn't accept the connection. Is the password the same?";
                    }
                }

                await Task.Delay(Pause, this.closing.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // It was closed.
        }
    }
}
