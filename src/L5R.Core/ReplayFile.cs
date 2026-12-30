namespace L5R.Core;

/// <summary>Issue #1718: a replay as a file: four bytes that say what it is, then the replay in the compact form the online messages use (OnlineCodec). It uses only the words every later
/// build still has, never the list of cards, so a later build reads it whatever cards it has.</summary>
public static class ReplayFile
{
    public const string Extension = ".l5r";
    private const int MaximumSize = 64 << 20;
    private static ReadOnlySpan<byte> Mark => "L5R\u0002"u8;

    public static byte[] Write(ReplayRecord replay) => [.. Mark, .. OnlineCodec.Pack(replay)];

    /// <summary>The replay, or an <see cref="InvalidDataException"/>. A field this build does not know is refused, not dropped: the game would be another one without it.</summary>
    public static ReplayRecord Read(byte[] bytes) => OnlineMapper.Read<ReplayRecord>(Contents(bytes), strict: true);
    public static ReplayRecord Load(string path) => Read(File.ReadAllBytes(path));

    /// <summary>What the file holds, before it is taken for a replay.</summary>
    public static WireNode Contents(byte[] bytes) => bytes.AsSpan().StartsWith(Mark) ? OnlineCodec.Unpack(bytes[Mark.Length..], MaximumSize) : throw new InvalidDataException("This is not a replay file of this game.");
}
