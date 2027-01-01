using System.Security.Cryptography;

namespace L5R.Update;

/// <summary>Puts the new version together beside the game: pieces the player already has come from the installed files, the rest from the release. Nothing in the installed game is changed.</summary>
public sealed class UpdateAssembly(UpdateManifest manifest, string installed, string work)
{
    private readonly record struct Place(string File, long Position);
    private readonly Dictionary<string, Place> _have = new(StringComparer.Ordinal);

    public string NewFolder => Path.Combine(work, "new");
    private string Pieces => Path.Combine(work, "pieces");

    /// <summary>The pieces that must be downloaded. Everything else was found in the installed game or was fetched before an interruption.</summary>
    public UpdateChunk[] Missing(CancellationToken stop = default)
    {
        var wanted = manifest.Chunks.Select(c => c.Hash).ToHashSet(StringComparer.Ordinal); _have.Clear();
        foreach (var file in Directory.EnumerateFiles(installed, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            using var stream = Open(file);
            Chunker.Cut(stream, (at, piece) => { var hash = UpdateManifest.HashOf(piece.Span); if (wanted.Contains(hash)) _have.TryAdd(hash, new(file, at)); }, stop);
        }
        foreach (var c in manifest.Chunks.Where(c => !_have.ContainsKey(c.Hash)))
            if (File.Exists(Path.Combine(Pieces, c.Hash)) && UpdateManifest.HashOf(File.ReadAllBytes(Path.Combine(Pieces, c.Hash))) == c.Hash) _have[c.Hash] = new(Path.Combine(Pieces, c.Hash), 0);
        return [.. manifest.Chunks.Where(c => !_have.ContainsKey(c.Hash))];
    }

    /// <summary>Keeps a downloaded piece once it proves to be the one that was signed, so an interrupted download goes on where it stopped.</summary>
    public void Keep(UpdateChunk chunk, ReadOnlyMemory<byte> stored)
    {
        var data = UpdateMaker.Unpack(chunk, stored); Directory.CreateDirectory(Pieces);
        var path = Path.Combine(Pieces, chunk.Hash); File.WriteAllBytes(path, data); _have[chunk.Hash] = new(path, 0);
    }

    /// <summary>Writes every file of the new version and checks each against its signed hash.</summary>
    public void Build(CancellationToken stop = default)
    {
        if (Directory.Exists(NewFolder)) Directory.Delete(NewFolder, recursive: true);
        var open = new Dictionary<string, FileStream>(StringComparer.Ordinal);
        try
        {
            foreach (var file in manifest.Files.Where(f => f.Link is null))
            {
                var path = Full(NewFolder, file.Path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var whole = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    foreach (var index in file.Chunks)
                    {
                        stop.ThrowIfCancellationRequested();
                        var chunk = manifest.Chunks[index]; var place = _have.TryGetValue(chunk.Hash, out var p) ? p : throw new InvalidOperationException("A piece was never downloaded.");
                        if (!open.TryGetValue(place.File, out var source)) { if (open.Count > 40) { foreach (var s in open.Values) s.Dispose(); open.Clear(); } open[place.File] = source = Open(place.File); }
                        var data = new byte[chunk.Length]; source.Position = place.Position; source.ReadExactly(data);
                        whole.AppendData(data); target.Write(data);
                    }
                    target.Flush(flushToDisk: true);
                }
                if (Convert.ToHexStringLower(whole.GetHashAndReset()) != file.Hash) throw new InvalidDataException("A file of the update came out wrong: " + file.Path);
                if (file.Executable && !OperatingSystem.IsWindows()) File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            }
        }
        finally { foreach (var s in open.Values) s.Dispose(); }
        foreach (var link in manifest.Files.Where(f => f.Link is not null)) { var path = Full(NewFolder, link.Path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.CreateSymbolicLink(path, link.Link!); }
        if (Directory.Exists(Pieces)) Directory.Delete(Pieces, recursive: true);
    }

    /// <summary>Whether the folder holds exactly the files of this version: checked again just before it replaces the game.</summary>
    public static bool Holds(UpdateManifest manifest, string folder)
    {
        if (!Directory.Exists(folder)) return false;
        var found = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        if (!found.SetEquals(manifest.Files.Where(f => f.Link is null || found.Contains(f.Path)).Select(f => f.Path))) return false;
        return manifest.Files.AsParallel().WithDegreeOfParallelism(4).All(file =>
        {
            var path = Full(folder, file.Path);
            if (file.Link is not null) return new FileInfo(path).LinkTarget == file.Link || new DirectoryInfo(path).LinkTarget == file.Link;
            using var stream = Open(path); return stream.Length == file.Length && Convert.ToHexStringLower(SHA256.HashData(stream)) == file.Hash;
        });
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);

    private static string Full(string folder, string path)
    {
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar; var full = Path.GetFullPath(Path.Combine(root, path));
        return full.StartsWith(root, StringComparison.Ordinal) ? full : throw new InvalidDataException("The update names a file outside the game's folder.");
    }
}
