using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace L5R.Core;

/// <summary>Issue #1729: a TLS session carried inside a WebSocket, so encryption ends in the referee's own process and not at the hosting front end that ends the outer <c>wss://</c>.
/// Each end proves its key in the handshake and accepts only the key it expects, named by <see cref="KeyId"/>; no certificate authority takes part. What comes back is an ordinary
/// <see cref="WebSocket"/>, so callers send and receive messages as before.</summary>
public static class SealedConnection
{
    /// <summary>The request header in which a player names their device key (its <see cref="KeyId"/>) when reserving a seat.</summary>
    public const string DeviceHeader = "X-L5R-Device";
    private static readonly TimeSpan HandshakeLimit = TimeSpan.FromSeconds(10);

    /// <summary>A new P-256 private key (PKCS #8, base64). Secret: never log it or send it.</summary>
    public static string NewKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    }

    /// <summary>The public name of a key: the SHA-256 of its public half, in lower-case hex.</summary>
    public static string KeyId(string privateKey)
    {
        using var key = Open(privateKey);
        return Name(key.ExportSubjectPublicKeyInfo());
    }

    public static bool IsKeyId(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    /// <summary>The certificate that carries a key through the handshake. Only the key matters: names and dates in it are never read.</summary>
    public static X509Certificate2 Identity(string privateKey)
    {
        using var key = Open(privateKey);
        var request = new CertificateRequest("CN=l5r", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null); // through PKCS #12: Windows cannot use a key that exists only in memory for TLS
    }

    /// <summary>The player's end. Throws <see cref="AuthenticationException"/> when the other end does not hold one of <paramref name="refereeIds"/>. Takes ownership of <paramref name="outer"/>.</summary>
    public static async Task<WebSocket> ConnectAsync(WebSocket outer, string deviceKey, IReadOnlyCollection<string> refereeIds, CancellationToken cancellationToken)
    {
        using var identity = Identity(deviceKey);
        var tls = new SslStream(new MessageStream(outer), leaveInnerStreamOpen: false, (_, certificate, _, _) => Holds(certificate, refereeIds));
        return await HandshakeAsync(tls, isServer: false, token => tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = "l5r-referee",
            ClientCertificates = [identity],
            LocalCertificateSelectionCallback = (_, _, _, _, _) => identity,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13, // 1.2 for a Mac, whose system TLS stops there; with these keys both give forward secrecy
            AllowTlsResume = false, // a resumed session would skip the key check
            AllowRenegotiation = false
        }, token), cancellationToken);
    }

    /// <summary>The referee's end. Throws <see cref="AuthenticationException"/> when the player does not hold the key <paramref name="deviceId"/>. Takes ownership of <paramref name="outer"/>.</summary>
    public static Task<WebSocket> AcceptAsync(WebSocket outer, X509Certificate2 referee, string deviceId, CancellationToken cancellationToken)
    {
        var tls = new SslStream(new MessageStream(outer), leaveInnerStreamOpen: false, (_, certificate, _, _) => Holds(certificate, [deviceId]));
        return HandshakeAsync(tls, isServer: true, token => tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = referee,
            ClientCertificateRequired = true,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            AllowTlsResume = false,
            AllowRenegotiation = false
        }, token), cancellationToken);
    }

    private static async Task<WebSocket> HandshakeAsync(SslStream tls, bool isServer, Func<CancellationToken, Task> authenticate, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(HandshakeLimit);
        try
        {
            await authenticate(limit.Token);
            if (!tls.IsMutuallyAuthenticated) throw new AuthenticationException("Both ends must prove their key.");
            return WebSocket.CreateFromStream(tls, new WebSocketCreationOptions { IsServer = isServer, KeepAliveInterval = TimeSpan.FromSeconds(20), KeepAliveTimeout = TimeSpan.FromSeconds(30) });
        }
        catch { await tls.DisposeAsync(); throw; }
    }

    private static bool Holds(X509Certificate? certificate, IReadOnlyCollection<string> expected)
    {
        if (certificate is null) return false;
        using var copy = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        return expected.Contains(Name(copy.PublicKey.ExportSubjectPublicKeyInfo()), StringComparer.Ordinal);
    }

    private static string Name(byte[] publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey));

    private static ECDsa Open(string privateKey)
    {
        var key = ECDsa.Create();
        try { key.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _); return key; }
        catch (Exception e) when (e is CryptographicException or FormatException) { key.Dispose(); throw new ArgumentException("This is not a private key in base64 PKCS #8 form.", nameof(privateKey), e); }
    }

    /// <summary>A WebSocket's binary messages as one stream of bytes. Disposing it drops the connection at once.</summary>
    private sealed class MessageStream(WebSocket socket) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.IsEmpty) return 0;
            while (true)
            {
                var part = await socket.ReceiveAsync(buffer, cancellationToken);
                if (part.MessageType == WebSocketMessageType.Close) return 0;
                if (part.MessageType != WebSocketMessageType.Binary) throw new IOException("A sealed connection carries only binary messages.");
                if (part.Count > 0) return part.Count;
            }
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => socket.SendAsync(buffer, WebSocketMessageType.Binary, endOfMessage: true, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        // TLS says goodbye with a synchronous write while it is being disposed; the connection is going away, so that write is dropped rather than waited for.
        public override void Write(byte[] buffer, int offset, int count) { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) socket.Dispose(); base.Dispose(disposing); }
    }
}
