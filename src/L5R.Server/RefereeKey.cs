using System.Security.Cryptography.X509Certificates;
using L5R.Core;

namespace L5R.Server;

/// <summary>Issue #1729: the key by which players recognise this referee. A hosted server is given one (<c>L5R:RefereeKey</c>, a secret setting); a local one makes its own and keeps it
/// beside the rooms.</summary>
public sealed class RefereeKey : IDisposable
{
    public string Id { get; }
    public X509Certificate2 Identity { get; }
    /// <summary>The key was given in the settings: this is a hosted server, and it never plays over an unsealed connection.</summary>
    public bool Configured { get; }

    public RefereeKey(string? configured, string storagePath)
    {
        Configured = !string.IsNullOrWhiteSpace(configured);
        var key = Configured ? configured!.Trim() : Local(Path.Combine(Path.GetFullPath(storagePath), "referee.key"));
        Id = SealedConnection.KeyId(key);
        Identity = SealedConnection.Identity(key);
    }

    public void Dispose() => Identity.Dispose();

    private static string Local(string path)
    {
        if (File.Exists(path)) return File.ReadAllText(path).Trim();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var key = SealedConnection.NewKey();
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var writer = new StreamWriter(new FileStream(path, options));
        writer.Write(key);
        return key;
    }
}
