using System.IO.Compression;
using System.Security.Cryptography;

namespace L5R.Update;

/// <summary>Turns a finished pack into an update: the manifest to sign, and a file with all its pieces. It reads the same ZIP that players download, so both hold the same version.</summary>
public static class UpdateMaker
{
    /// <summary>The folder inside each pack that the update replaces: the game, without the launchers and the READ ME beside it.</summary>
    private static string Root(ZipArchive pack, string platform)
    {
        if (platform == "windows") return "L5R Emperor/game/";
        if (platform != "macos") throw new ArgumentException("Unknown platform: " + platform, nameof(platform));
        var apps = pack.Entries.Select(e => e.FullName.Split('/')).Where(p => p.Length > 2 && p[0] == "L5R Emperor" && p[1].EndsWith(".app", StringComparison.Ordinal)).Select(p => p[1]).Distinct(StringComparer.Ordinal).ToArray();
        return apps.Length == 1 ? $"L5R Emperor/{apps[0]}/" : throw new InvalidDataException($"The pack holds {apps.Length} Mac apps.");
    }

    public static UpdateManifest Make(ZipArchive pack, string platform, string commit, long commitTime, Stream pieces)
    {
        var root = Root(pack, platform); var chunks = new List<UpdateChunk>(); var known = new Dictionary<string, int>(StringComparer.Ordinal); var files = new List<UpdateFile>(); long offset = 0;
        foreach (var entry in pack.Entries.Where(e => e.FullName.StartsWith(root, StringComparison.Ordinal) && !e.FullName.EndsWith('/')).OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            var path = entry.FullName[root.Length..]; var mode = entry.ExternalAttributes >>> 16; // the Unix mode; zero in a pack made on Windows
            if ((mode & 0xF000) == 0xA000) { using var reader = new StreamReader(entry.Open()); files.Add(new(path, false, reader.ReadToEnd(), "", 0, [])); continue; }
            var parts = new List<int>(); using var whole = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long length = 0;
            using (var stream = entry.Open()) Chunker.Cut(stream, (_, piece) =>
            {
                whole.AppendData(piece.Span); length += piece.Length; var hash = UpdateManifest.HashOf(piece.Span);
                if (!known.TryGetValue(hash, out var at))
                {
                    var packed = Pack(piece.Span); var stored = packed.Length < piece.Length ? packed : piece.Span;
                    pieces.Write(stored); known[hash] = at = chunks.Count; chunks.Add(new(hash, piece.Length, stored.Length, offset)); offset += stored.Length;
                }
                parts.Add(at);
            });
            files.Add(new(path, (mode & 0x40) != 0, null, Convert.ToHexStringLower(whole.GetHashAndReset()), length, [.. parts]));
        }
        if (files.Count == 0) throw new InvalidDataException($"The pack has nothing in {root}.");
        // Reading it back holds it to the rules the game will hold it to.
        return UpdateManifest.Read(new UpdateManifest(platform, commit, commitTime, [.. chunks], [.. files]).Write());
    }

    private static byte[] Pack(ReadOnlySpan<byte> data)
    {
        using var memory = new MemoryStream(); using (var brotli = new BrotliStream(memory, CompressionLevel.Optimal, leaveOpen: true)) brotli.Write(data);
        return memory.ToArray();
    }

    public static byte[] Unpack(UpdateChunk chunk, ReadOnlyMemory<byte> stored)
    {
        var data = new byte[chunk.Length];
        if (chunk.Stored == chunk.Length) stored.CopyTo(data);
        else
        {
            if (!BrotliDecoder.TryDecompress(stored.Span, data, out var written) || written != chunk.Length) throw new InvalidDataException("A piece of the update cannot be unpacked.");
        }
        return UpdateManifest.HashOf(data) == chunk.Hash ? data : throw new InvalidDataException("A piece of the update is not what was signed.");
    }
}
