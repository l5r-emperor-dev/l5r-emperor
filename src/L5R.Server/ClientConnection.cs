using System.Net.WebSockets;
using L5R.Core;

namespace L5R.Server;

public sealed class ClientConnection(WebSocket socket, int playerId, ServerLimits? limits = null) : IDisposable
{
    private readonly SemaphoreSlim sendGate = new(1, 1);
    private readonly OnlineDecoder decoder = new(Protocol.MaximumMessageSize);
    // Until the hello says more, only what every game that speaks the compact form knows.
    private OnlineEncoder encoder = new(OnlineWords.CountFor(OnlineVersion.FirstCompact));
    public int PlayerId { get; } = playerId;
    public WebSocket Socket { get; } = socket;
    /// <summary>Issue #1394 (E1): this client asked for event deltas in its hello.</summary>
    public bool EventDeltas { get; set; }
    /// <summary>What this player calls themselves, already cleaned.</summary>
    public string? PlayerName { get; set; }
    /// <summary>How many events of the log this connection has been sent; changed only under its room's gate.</summary>
    public int EventsSent { get; set; }

    /// <summary>Issue #1717: how many deck seals, and the proofs of which cards, this connection has been sent; changed only under its room's gate.</summary>
    public int SealsSent { get; set; }
    public HashSet<string> CardsProved { get; } = new(StringComparer.Ordinal);

    /// <summary>A new game in the room: nothing of it has been sent yet.</summary>
    public void StartGame() { EventsSent = SealsSent = 0; CardsProved.Clear(); }

    /// <summary>What this game knows, from its hello. Called before anything is sent.</summary>
    public void Speaks(int protocol, string? catalogue) => encoder = new(OnlineWords.CountFor(protocol)) { SameCatalogue = catalogue == OnlineWords.CatalogueId };

    /// <summary>Issue #1718: every message goes out through here, in the compact form. A message is written only when it is its turn to be sent, because each may point at the ones before it.</summary>
    public async Task SendAsync<T>(T message)
    {
        var written = OnlineMapper.Write(message);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await sendGate.WaitAsync(timeout.Token);
            try
            {
                if (Socket.State != WebSocketState.Open) return;
                var bytes = encoder.Encode(written);
                await Socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Binary, true, timeout.Token);
                limits?.CountSent(bytes.Length);
            }
            finally { sendGate.Release(); }
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            Socket.Abort();
        }
    }

    public void Abort() => Socket.Abort();
    public void Dispose() => Socket.Dispose();

    /// <summary>The next message; null when the player has gone. After one that cannot be read the connection must end: the two ends no longer remember the same.</summary>
    public async Task<WireNode?> ReceiveAsync(CancellationToken cancellationToken) => await ReceiveAsync(Socket, cancellationToken) is { } bytes ? decoder.Decode(bytes) : null;

    private static async Task<byte[]?> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        var buffer = new byte[4096];
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            if (result.MessageType != WebSocketMessageType.Binary)
                throw new RoomException("invalid_message", "Only binary messages are supported.");
            if (stream.Length + result.Count > Protocol.MaximumMessageBytes)
                throw new RoomException("message_too_large", "The maximum message size is 32 KiB.");
            stream.Write(buffer, 0, result.Count);
            if (result.EndOfMessage) return stream.ToArray();
        }
    }
}
