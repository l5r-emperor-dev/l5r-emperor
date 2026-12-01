using Godot;
namespace L5R.Client;

/// <summary>Presentation-only preferences. No match state or player credentials.</summary>
public sealed class MenuPreferences
{
    public bool Fullscreen, ReducedMotion;
    /// <summary>Issue #660: hold a card an opponent plays on screen until the player presses Proceed. Off by default; saved between launches.</summary>
    public bool PausedAnimation;
    /// <summary>Show each Dynasty card turned face-up, one at a time, as the Events Phase reveals it. Off by default; saved between launches.</summary>
    public bool FlipDynastyCards;
    public bool VSync = true;
    public bool DuelGuidance = true;
    public float Atmosphere = .65f;
    // Separate from the historical moonlit-menu preference, which remains
    // preserved when existing profiles save their presentation settings.
    public float LanternStrength = .85f;
    public string DisplayName = "";
    public static string CleanName(string value)
    {
        var clean = string.Concat(value.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)).Trim();
        var elements = System.Globalization.StringInfo.ParseCombiningCharacters(clean);
        return elements.Length > 24 ? clean[..elements[24]] : clean;
    }
    public string Path { get; }
    public MenuPreferences(string profile) => Path = $"user://presentation-{profile}.cfg";
    public void Load()
    {
        var config = new ConfigFile();
        if (config.Load(Path) != Error.Ok) return;
        DuelGuidance = config.GetValue("duel", "guidance", true).AsBool();
        DisplayName = CleanName(config.GetValue("local", "display_name", "").AsString());
        Fullscreen = config.GetValue("display", "fullscreen", false).AsBool();
        ReducedMotion = config.GetValue("display", "reduced_motion", false).AsBool();
        PausedAnimation = config.GetValue("display", "paused_animation", false).AsBool();
        FlipDynastyCards = config.GetValue("display", "flip_dynasty_cards", false).AsBool();
        VSync = config.GetValue("display", "vsync", true).AsBool();
        Atmosphere = Mathf.Clamp((float)config.GetValue("display", "atmosphere", .65f).AsDouble(), 0, 1);
        if (!float.IsFinite(Atmosphere)) Atmosphere = .65f;
        LanternStrength = Mathf.Clamp((float)config.GetValue("menu", "lantern_strength", .85f).AsDouble(), 0, 1);
        if (!float.IsFinite(LanternStrength)) LanternStrength = .85f;
    }
    public Error Save()
    {
        // Issue #1394 (D7): start from the file as it is, so a setting this build does not know (an older one, or one a newer build wrote) is kept rather than dropped.
        var config = new ConfigFile();
        config.Load(Path);
        config.SetValue("duel", "guidance", DuelGuidance);
        config.SetValue("local", "display_name", CleanName(DisplayName));
        config.SetValue("display", "fullscreen", Fullscreen);
        config.SetValue("display", "reduced_motion", ReducedMotion);
        config.SetValue("display", "paused_animation", PausedAnimation);
        config.SetValue("display", "flip_dynasty_cards", FlipDynastyCards);
        config.SetValue("display", "vsync", VSync);
        config.SetValue("display", "atmosphere", Atmosphere);
        config.SetValue("menu", "lantern_strength", LanternStrength);
        return SaveAtomically(config, Path);
    }

    /// <summary>Issue #1394 (D6): ConfigFile.Save rewrites the file in place (tested: the file keeps its inode), so a crash mid-save can leave it truncated and every setting reset. This writes
    /// the same text through a temporary file and a rename instead.</summary>
    public static Error SaveAtomically(ConfigFile config, string path)
    {
        try { L5R.Core.AtomicFile.WriteAllText(ProjectSettings.GlobalizePath(path), config.EncodeToText()); return Error.Ok; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PushWarning($"Could not save {path}: {e.Message}"); return Error.FileCantWrite; }
    }
}
