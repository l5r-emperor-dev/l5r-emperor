namespace L5R.Core;

/// <summary>Issue #1394 (D6): writes a whole file so that a crash, a full disk or a power cut leaves either the old file or the new one, never a truncated one: the content goes to a temporary
/// file beside the target, is flushed to disk, and replaces the target by a rename. Every store the player cares about writes through this.</summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string text, bool overwrite = true) => WriteAllBytes(path, new System.Text.UTF8Encoding(false).GetBytes(text), overwrite);

    public static void WriteAllBytes(string path, byte[] bytes, bool overwrite = true)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temporary = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, full, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>The temporary files this helper (and the stores written the same way) leave behind when the process is killed mid-write: <c>name.ext.&lt;32 hex&gt;.tmp</c>, at least an hour old.</summary>
    public static IEnumerable<string> StaleTemporaries(string directory) =>
        Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.tmp").Where(f => Path.GetFileNameWithoutExtension(f) is var n && n.Length > 33 && n[^33] == '.' && n[^32..].All(Uri.IsHexDigit)
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(1))
            : [];
}
