using System.Buffers.Binary;
using System.Text;

namespace L5R.Core;

/// <summary>What a server says of itself at /health, to anybody who asks. It is a claim and proves nothing: the sealed connection does that.
/// <para>These bytes are read by games and servers of every version, so the layout never changes. Something new may only follow after the end; a reader ignores what it does not know:
/// "L5R" and 1; the online version and the oldest accepted (4 bytes each, big-endian); the referee's id (32 bytes); the commit (20 bytes, zeros when unknown); 1 when the build is known to have
/// had no local changes, 2 when it had, 0 when unknown; the build's day (4 bytes, days since the year 1, 0 when unknown); the length (1 byte) and the ASCII name of the content version.</para></summary>
public sealed record ServerReport(int Protocol, int OldestProtocol, string Content, string RefereeId, string? Commit = null, bool? LocalChanges = null, DateOnly? Date = null)
{
    private const int NameAt = 70;
    private static ReadOnlySpan<byte> Mark => "L5R\u0001"u8;

    public byte[] ToBytes()
    {
        var bytes = new byte[NameAt + Content.Length];
        Mark.CopyTo(bytes);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4), Protocol);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), OldestProtocol);
        Convert.FromHexString(RefereeId).CopyTo(bytes, 12);
        if (Commit is { Length: 40 }) Convert.FromHexString(Commit).CopyTo(bytes, 44);
        bytes[64] = (byte)(LocalChanges switch { false => 1, true => 2, _ => 0 });
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(65), Date?.DayNumber ?? 0);
        bytes[69] = checked((byte)Content.Length);
        Encoding.ASCII.GetBytes(Content, bytes.AsSpan(NameAt));
        return bytes;
    }

    /// <summary>Null when this is not a server's report.</summary>
    public static ServerReport? From(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < NameAt || !bytes.StartsWith(Mark) || bytes.Length < NameAt + bytes[69]) return null;
        var day = BinaryPrimitives.ReadInt32BigEndian(bytes[65..]);
        return new(BinaryPrimitives.ReadInt32BigEndian(bytes[4..]), BinaryPrimitives.ReadInt32BigEndian(bytes[8..]), Encoding.ASCII.GetString(bytes.Slice(NameAt, bytes[69])), Convert.ToHexStringLower(bytes.Slice(12, 32)),
            bytes.Slice(44, 20).IndexOfAnyExcept((byte)0) < 0 ? null : Convert.ToHexStringLower(bytes.Slice(44, 20)), bytes[64] switch { 1 => false, 2 => true, _ => null },
            day > 0 && day <= DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber(day) : null);
    }
}
