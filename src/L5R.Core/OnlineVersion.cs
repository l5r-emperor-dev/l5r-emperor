namespace L5R.Core;

/// <summary>How a game and a server fit together (issue #1764).</summary>
public enum VersionFit { Same, OlderButAccepted, GameTooOld, ServerTooOld, Different }

/// <summary>Issue #1764: the one rule by which the game and the server decide whether they can play together, with the codes and words for each answer. The numbers:
/// <para><see cref="MatchEngine.ProtocolVersion"/>, the online version, goes up with every change to what crosses the wire, however small. <see cref="OldestAccepted"/> follows it only when an older game
/// can no longer play. <see cref="MatchEngine.ContentVersion"/> names the cards and rules that saved games depend on and must be equal. <see cref="MatchEngine.CurrentRulesRevision"/> is for replays and
/// plays no part here. See docs/decisions/2026-12-30-online-versions.md.</para></summary>
public static class OnlineVersion
{
    /// <summary>The oldest online version this build's server lets play.</summary>
    public const int OldestAccepted = 7;

    /// <summary>The first online version in the compact form (issue #1718). A hello, and any answer before one, uses only the words that version knew.</summary>
    public const int FirstCompact = 7;

    /// <summary>What a game says about itself when it asks for a seat. Headers, because a server refuses a message with a field it does not know.</summary>
    public const string ProtocolHeader = "X-L5R-Protocol", ContentHeader = "X-L5R-Content";

    /// <summary>A server from before issue #1764 names no oldest version: it accepts only its own.</summary>
    public static VersionFit Judge(int game, string? gameContent, int server, string? serverContent, int? oldestAccepted)
    {
        if (game > server) return VersionFit.ServerTooOld;
        if (game < Math.Min(oldestAccepted ?? server, server)) return VersionFit.GameTooOld;
        if (serverContent is not null && gameContent != serverContent) return game < server ? VersionFit.GameTooOld : VersionFit.Different;
        return game == server ? VersionFit.Same : VersionFit.OlderButAccepted;
    }

    public static bool CanPlay(this VersionFit fit) => fit is VersionFit.Same or VersionFit.OlderButAccepted;

    /// <summary>The error code a server answers with. The game goes by this and never by the words.</summary>
    public static string Code(VersionFit fit) => fit switch { VersionFit.GameTooOld => "game_too_old", VersionFit.ServerTooOld => "server_too_old", _ => "version_mismatch" };

    /// <summary>Null for a code that is not about versions.</summary>
    public static VersionFit? FromCode(string? code) => code switch { "game_too_old" => VersionFit.GameTooOld, "server_too_old" => VersionFit.ServerTooOld, "version_mismatch" => VersionFit.Different, _ => null };

    public static string Message(VersionFit fit) => fit switch
    {
        VersionFit.GameTooOld => "Your game is out of date. Download the latest version to play online.",
        VersionFit.ServerTooOld => "This server has not been updated yet, so it cannot play with your newer version of the game. There is nothing to update on your side; try again later.",
        VersionFit.Different => "Your game and this server are different versions, so they cannot play together.",
        VersionFit.OlderButAccepted => "An update is available. You can keep playing with this version.",
        _ => ""
    };
}
