using System.Security.Cryptography;
using System.Text;

namespace L5R.Core;

/// <summary>Issue #1717: how an online match's key is made, so that nobody chooses or predicts the deal. The referee and both players each commit to a secret 256-bit value by its hash.
/// A player reveals theirs only after seeing all three commitments, so no value can be picked to suit another. The referee's stays secret until the match is over: with all three, anyone
/// can work out every card.</summary>
public static class FairDeal
{
    public const int ValueBytes = 32, Referee = -1;

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(ValueBytes);

    /// <summary>Issue #1759: what a game is called in everything hashed for it. A room's first game has the room's own code; a rematch has a number too, so nothing from one game fits another.</summary>
    public static string MatchName(string room, int game) => game == 1 ? room : FormattableString.Invariant($"{room}#{game}");

    /// <summary>The salt of a player's deck commitment. Only the referee can make it, and it tells only that player.</summary>
    public static byte[] DeckSalt(byte[] secret, string room, int player) => HMACSHA256.HashData(secret, Label("deck salt", room, player));

    /// <summary>What the opponent is told about a deck before the match: enough to hold everyone to it, and nothing about what is in it.</summary>
    public static string DeckCommitment(string room, int player, Deck deck, byte[] salt)
        => Convert.ToHexStringLower(SHA256.HashData([.. Label("deck", room, player), .. salt, .. Encoding.UTF8.GetBytes(DeckFormat.Write(deck).ReplaceLineEndings("\n"))]));

    /// <summary>A player's value: made from the private key of this one seat, so it survives a lost connection or a restarted game without being saved anywhere else.</summary>
    public static byte[] PlayerValue(string deviceKey, string room, int player) => HMACSHA256.HashData(Convert.FromBase64String(deviceKey), Label("value", room, player));

    /// <summary>The commitment to a value, bound to its match and to whose it is: nobody can pass off another's commitment as their own.</summary>
    public static string Commitment(string room, int party, byte[] value) => Convert.ToHexStringLower(SHA256.HashData([.. Label("commitment", room, party), .. value]));

    public static bool Opens(string? commitment, string room, int party, byte[]? value) => commitment is not null && value is { Length: ValueBytes } && commitment == Commitment(room, party, value);

    public static bool IsCommitment(string? value) => SealedConnection.IsKeyId(value); // both are a SHA-256 in lower-case hex

    /// <summary>The key of <see cref="MatchEngine.CreateKeyedMatch"/>. Every party's value and commitment changes it.</summary>
    /// <param name="decks">The two deck commitments, in a match between the players' own decks.</param>
    public static byte[] MatchKey(string room, string scenario, byte[] secret, byte[][] values, string[]? decks = null)
    {
        if (secret.Length != ValueBytes || values.Length != 2 || values.Any(v => v.Length != ValueBytes)) throw new ArgumentException("A deal needs the referee's value and two players' values.", nameof(values));
        var transcript = string.Join('|', scenario, Commitment(room, Referee, secret), Commitment(room, 0, values[0]), Commitment(room, 1, values[1]));
        if (decks is not null) transcript = string.Join('|', [transcript, .. decks]);
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, [.. secret, .. values[0], .. values[1]], MatchEngine.MatchKeyBytes, Label("salt", room, Referee), Encoding.UTF8.GetBytes(transcript));
    }

    // Fixed separators and a room code that never contains one: two different inputs never give the same bytes.
    private static byte[] Label(string purpose, string room, int party) => Encoding.UTF8.GetBytes(FormattableString.Invariant($"l5r deal v1|{purpose}|{room}|{party}|"));
}
