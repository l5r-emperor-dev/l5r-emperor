namespace L5R.Client;

/// <summary>Issue #1394: the deck folder's rules that need no Godot, so they can be tested: moving decks from the old hidden folder, and which remembered deck file a practice may use.</summary>
public static class DeckFolders
{
    /// <summary>The old hidden folder is renamed to this once its decks have been copied, so it is never read again; nothing in it is deleted.</summary>
    public const string MigratedSuffix = ".migrated";

    /// <summary>Copies decks from the old hidden folder into the deck folder (never overwriting), once: afterwards the old folder is renamed so a deck the player deletes later is not copied
    /// back (D1). A deck that cannot be copied does not stop the others (D3); it stays in the renamed folder. <paramref name="copy"/> false only renames: builds before issue #1394 copied every
    /// missing deck at every launch, so when the deck folder already existed, a deck missing from it was deleted by the player and must not come back. Returns the decks that could not be copied.</summary>
    public static string[] MigrateLegacy(string legacy, string target, bool copy = true)
    {
        if (!Directory.Exists(legacy) || SameFolder(legacy, target)) return [];
        var problems = new List<string>();
        if (copy) foreach (var old in Directory.GetFiles(legacy, "*.txt"))
        {
            try { var destination = Path.Combine(target, Path.GetFileName(old)); if (!File.Exists(destination)) File.Copy(old, destination); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add($"{Path.GetFileName(old)}: {e.Message}"); }
        }
        try
        {
            var aside = Path.TrimEndingDirectorySeparator(legacy) + MigratedSuffix;
            for (var n = 2; Directory.Exists(aside) || File.Exists(aside); n++) aside = Path.TrimEndingDirectorySeparator(legacy) + MigratedSuffix + "-" + n;
            Directory.Move(legacy, aside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add("the old deck folder could not be renamed: " + e.Message); }
        return problems.ToArray();
    }

    /// <summary>The deck file a remembered practice selection may use, or null. Only a file in the deck folder is used; a file remembered from anywhere else (the old hidden folder, a moved
    /// folder) is looked up by its name in the deck folder, so practice always plays the copy the deck builder edits (D2).</summary>
    public static string? ResolveRemembered(string remembered, string storeDirectory)
    {
        string file;
        try { file = Path.Combine(storeDirectory, Path.GetFileName(remembered)); }
        catch (ArgumentException) { return null; }
        return Path.GetFileName(remembered).Length > 0 && File.Exists(file) ? Path.GetFullPath(file) : null;
    }

    /// <summary>Whether two paths name the same folder: ignoring a trailing separator, and case on Windows and macOS (D10).</summary>
    public static bool SameFolder(string? a, string? b)
    {
        if (a is null || b is null) return false;
        try { return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
    }
}
