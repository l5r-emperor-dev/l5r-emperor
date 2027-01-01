namespace L5R.Update;

/// <summary>Cuts a file into pieces where its content says so (a gear hash), not at fixed places: something inserted near the start of the 900 MB resource file moves the rest along, and the pieces
/// after it are still the same pieces. Both sides must cut alike, so nothing here may change without a new <see cref="UpdateManifest"/> version.</summary>
public static class Chunker
{
    public const int Smallest = 32 * 1024, Largest = 512 * 1024;
    private const ulong Mask = (1UL << 17) - 1; // a cut every 128 KB on average, after the smallest size
    private static readonly ulong[] Gear = MakeGear();

    private static ulong[] MakeGear()
    {
        var gear = new ulong[256]; var state = 0x4C35522055706474UL;
        for (var i = 0; i < gear.Length; i++)
        {
            state += 0x9E3779B97F4A7C15UL; var z = state; // SplitMix64
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; gear[i] = z ^ (z >> 31);
        }
        return gear;
    }

    /// <summary>The length of the next piece of <paramref name="data"/>, which holds at least <see cref="Largest"/> bytes unless the file ends in it.</summary>
    public static int Next(ReadOnlySpan<byte> data)
    {
        if (data.Length <= Smallest) return data.Length;
        var end = Math.Min(data.Length, Largest); ulong hash = 0;
        // The hash holds the last 64 bytes only, so starting this close to the smallest size gives the same cuts as starting at the beginning.
        for (var i = Smallest - 64; i < end; i++)
        {
            hash = (hash << 1) + Gear[data[i]];
            if (i >= Smallest && (hash >> 47 & Mask) == 0) return i + 1;
        }
        return end;
    }

    /// <summary>Calls <paramref name="piece"/> with each piece of the stream and its position.</summary>
    public static void Cut(Stream stream, Action<long, ReadOnlyMemory<byte>> piece, CancellationToken stop = default)
    {
        var buffer = new byte[4 * 1024 * 1024]; int start = 0, filled = 0; long position = 0; var ended = false;
        while (true)
        {
            if (!ended && filled - start < Largest)
            {
                stop.ThrowIfCancellationRequested();
                buffer.AsSpan(start, filled - start).CopyTo(buffer); filled -= start; start = 0;
                while (filled < buffer.Length) { var read = stream.Read(buffer, filled, buffer.Length - filled); if (read == 0) { ended = true; break; } filled += read; }
            }
            if (start == filled) return;
            var length = Next(buffer.AsSpan(start, filled - start));
            piece(position, buffer.AsMemory(start, length)); start += length; position += length;
        }
    }
}
