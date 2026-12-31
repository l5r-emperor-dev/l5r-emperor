using System.Net.Http;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1718: the tests' own end of a connection. Messages cross in the compact form, exactly as between a game and a server; what a test reads is the message that arrived, written out as JSON
/// so that a check can look into it. Nothing outside the tests reads or writes that JSON.</summary>
internal static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true };
    private static readonly ConditionalWeakTable<WebSocket, End> Ends = [];
    private sealed class End { public readonly OnlineEncoder Encoder = new(OnlineWords.CountFor(OnlineVersion.FirstCompact)); public readonly OnlineDecoder Decoder = new(16 << 20); }

    /// <summary>The message after it has crossed, read strictly: a field that did not arrive, or that the record does not have, fails.</summary>
    public static T Cross<T>(T message) => Cross<T, T>(message, strict: true);
    public static TRead Cross<TSent, TRead>(TSent message, bool strict = false) => OnlineMapper.Read<TRead>(new OnlineDecoder(16 << 20).Decode(new OnlineEncoder(OnlineWords.Count) { SameCatalogue = true }.Encode(OnlineMapper.Write(message))), strict);
    /// <summary>What arrived, as text a test can search.</summary>
    public static string Text<T>(T message) => JsonSerializer.Serialize(Cross(message), Json);
    public static WireNode Node<T>(JsonElement element) => OnlineMapper.Write(element.Deserialize<T>(Json)!);

    public static async Task<T> Body<T>(HttpResponseMessage response) => OnlineCodec.Unpack<T>(await response.Content.ReadAsByteArrayAsync());

    public static Task Send(WebSocket socket, object message)
        => socket.SendAsync(Ends.GetOrCreateValue(socket).Encoder.Encode(OnlineMapper.Write(message)).AsMemory(), WebSocketMessageType.Binary, true, CancellationToken.None).AsTask();

    /// <summary>The next message, or null when the server closed.</summary>
    public static async Task<JsonElement?> Next(WebSocket socket)
    {
        if (await NextNode(socket) is not { } node) return null;
        JsonElement Of<T>() => JsonSerializer.SerializeToElement(OnlineMapper.Read<T>(node, strict: true), Json);
        return ((WireText)node["type"]!).Text switch
        {
            "state" => Of<StateMessage>(),
            "deal" => Of<DealMessage>(),
            "room" => Of<RoomMessage>(),
            "commandResult" => Of<CommandReply>(),
            "error" => Of<ErrorMessage>(),
            var other => throw new InvalidDataException("The server sent an unknown message: " + other)
        };
    }

    /// <summary>The next message just as it was decoded, for a check that reads very many of them; null when the server closed.</summary>
    public static async Task<WireNode?> NextNode(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var bytes = new MemoryStream(); var buffer = new byte[16384]; ValueWebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
            if (part.MessageType == WebSocketMessageType.Close) return null;
            bytes.Write(buffer, 0, part.Count);
        } while (!part.EndOfMessage);
        return Ends.GetOrCreateValue(socket).Decoder.Decode(bytes.ToArray());
    }

    public static async Task<JsonElement> Read(WebSocket socket, string type, Func<JsonElement, bool>? wanted = null)
    {
        while (true)
        {
            var message = await Next(socket) ?? throw new InvalidOperationException($"The server closed instead of sending '{type}'.");
            if (message.GetProperty("type").GetString() == type && (wanted is null || wanted(message))) return message;
        }
    }
}
