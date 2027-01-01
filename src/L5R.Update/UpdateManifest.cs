using System.Security.Cryptography;
using System.Text;

namespace L5R.Update;

/// <summary>One piece of the new version. <see cref="Offset"/> is where it lies in the release's pieces file; it is packed there when <see cref="Stored"/> is less than <see cref="Length"/>.</summary>
public sealed record UpdateChunk(string Hash, int Length, int Stored, long Offset);

/// <summary>One file of the new version. A link has a <see cref="Link"/> and no pieces.</summary>
public sealed record UpdateFile(string Path, bool Executable, string? Link, string Hash, long Length, int[] Chunks);

/// <summary>Issue #1858: what one signed update holds: every file of a version, as pieces. The signature covers these bytes, and every piece and file is checked against the hashes in them, so nothing
/// that is downloaded is trusted for where it came from.</summary>
public sealed record UpdateManifest(string Platform, string Commit, long CommitTime, UpdateChunk[] Chunks, UpdateFile[] Files)
{
    private const int MaxFiles = 20_000, MaxChunks = 400_000, MaxBytes = 32 * 1024 * 1024;
    private const long MaxTotal = 8L * 1024 * 1024 * 1024;
    private static ReadOnlySpan<byte> Magic => "L5RUPD01"u8;

    /// <summary>The size of the pieces file.</summary>
    public long StoredTotal => Chunks.Length == 0 ? 0 : Chunks[^1].Offset + Chunks[^1].Stored;

    public byte[] Write()
    {
        using var memory = new MemoryStream(); using var w = new BinaryWriter(memory, Encoding.UTF8);
        w.Write(Magic); w.Write(Platform); w.Write(Convert.FromHexString(Commit)); w.Write(CommitTime);
        w.Write7BitEncodedInt(Chunks.Length);
        foreach (var c in Chunks) { w.Write(Convert.FromHexString(c.Hash)); w.Write7BitEncodedInt(c.Length); w.Write7BitEncodedInt(c.Stored); }
        w.Write7BitEncodedInt(Files.Length);
        foreach (var f in Files)
        {
            w.Write(f.Path); w.Write((byte)((f.Executable ? 1 : 0) | (f.Link is null ? 0 : 2)));
            if (f.Link is not null) { w.Write(f.Link); continue; }
            w.Write(Convert.FromHexString(f.Hash)); w.Write7BitEncodedInt64(f.Length); w.Write7BitEncodedInt(f.Chunks.Length);
            foreach (var c in f.Chunks) w.Write7BitEncodedInt(c);
        }
        w.Flush(); return memory.ToArray();
    }

    /// <summary>Reads a manifest whose signature holds. It is still held to sane sizes and to paths inside the game's folder.</summary>
    public static UpdateManifest Read(byte[] bytes)
    {
        try
        {
            if (bytes.Length > MaxBytes) throw new InvalidDataException("The update's list is too large.");
            using var r = new BinaryReader(new MemoryStream(bytes, writable: false), Encoding.UTF8);
            if (!r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("This is not an update this game understands.");
            var platform = r.ReadString(); var commit = Hex(r, 20); var time = r.ReadInt64();
            var chunks = new UpdateChunk[Count(r, MaxChunks)]; long offset = 0;
            for (var i = 0; i < chunks.Length; i++)
            {
                var hash = Hex(r, 32); var length = r.Read7BitEncodedInt(); var stored = r.Read7BitEncodedInt();
                if (length is < 1 or > Chunker.Largest || stored < 1 || stored > length) throw new InvalidDataException("A piece of the update has an impossible size.");
                chunks[i] = new(hash, length, stored, offset); offset += stored;
            }
            var files = new UpdateFile[Count(r, MaxFiles)]; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
            for (var i = 0; i < files.Length; i++)
            {
                var path = r.ReadString(); var flags = r.ReadByte();
                if (!SafePath(path) || !seen.Add(path)) throw new InvalidDataException("The update names a file it may not write: " + path);
                if ((flags & 2) != 0)
                {
                    var link = r.ReadString();
                    if (!SafeLink(path, link)) throw new InvalidDataException("The update holds a link that leaves the game's folder: " + path);
                    files[i] = new(path, false, link, "", 0, []); continue;
                }
                var hash = Hex(r, 32); var size = r.Read7BitEncodedInt64(); var parts = new int[Count(r, MaxChunks)]; long sum = 0;
                for (var p = 0; p < parts.Length; p++) { parts[p] = r.Read7BitEncodedInt(); if (parts[p] < 0 || parts[p] >= chunks.Length) throw new InvalidDataException("The update names a piece it does not have."); sum += chunks[parts[p]].Length; }
                if (sum != size || (total += size) > MaxTotal) throw new InvalidDataException("A file of the update has an impossible size: " + path);
                files[i] = new(path, (flags & 1) != 0, null, hash, size, parts);
            }
            // A file under a link would be written wherever the link points.
            var links = files.Where(f => f.Link is not null).Select(f => f.Path + "/").ToArray();
            if (files.Any(f => links.Any(l => f.Path.StartsWith(l, StringComparison.OrdinalIgnoreCase)))) throw new InvalidDataException("The update writes through a link.");
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("The update's list does not end where it should.");
            return new(platform, commit, time, chunks, files);
        }
        catch (Exception e) when (e is EndOfStreamException or FormatException or DecoderFallbackException) { throw new InvalidDataException("The update's list is damaged.", e); }
    }

    private static string Hex(BinaryReader r, int length) { var b = r.ReadBytes(length); return b.Length == length ? Convert.ToHexStringLower(b) : throw new EndOfStreamException(); }
    private static int Count(BinaryReader r, int most) { var n = r.Read7BitEncodedInt(); return n >= 0 && n <= most ? n : throw new InvalidDataException("The update's list is too long."); }

    /// <summary>A path with forward slashes, below the game's folder on every system: no drive, no "..", nothing Windows reads as a device or a stream.</summary>
    public static bool SafePath(string path) => path.Length is > 0 and < 400 && path.Split('/').All(part =>
        part.Length > 0 && part.Trim() == part && !part.EndsWith('.') && part.IndexOfAny(['\\', ':', '*', '?', '"', '<', '>', '|']) < 0 && !part.Any(char.IsControl) && !Device(part));
    private static bool Device(string part)
    {
        var name = part.Split('.')[0].ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" || name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(name[3]);
    }

    private static bool SafeLink(string path, string link)
    {
        if (link.Length == 0 || link[0] == '/' || link.Contains('\\') || link.Contains(':')) return false;
        var depth = path.Count(c => c == '/');
        foreach (var part in link.Split('/')) { if (part == "..") { if (--depth < 0) return false; } else if (part is not ("." or "")) depth++; }
        return true;
    }

    public static string HashOf(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
