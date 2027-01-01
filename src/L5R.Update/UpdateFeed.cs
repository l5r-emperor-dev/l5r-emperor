using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace L5R.Update;

/// <summary>An update whose signature holds, and where its pieces are.</summary>
public sealed record UpdateOffer(UpdateManifest Manifest, byte[] Signed, byte[] Signature, Uri Pieces);

/// <summary>Issue #1858: asks GitHub which friends packs exist. The addresses are fixed here and no server of ours takes part. The requests say nothing about the player, the computer or the version
/// that is installed.</summary>
public sealed partial class UpdateFeed(HttpClient http, string api = UpdateFeed.Api, string downloads = UpdateFeed.Downloads)
{
    public const string Api = "https://api.github.com/repos/l5r-emperor-dev/l5r-emperor/releases?per_page=30";
    public const string Downloads = "https://github.com/l5r-emperor-dev/l5r-emperor/releases/download/";
    private const int MaxList = 8 * 1024 * 1024, MaxManifest = 32 * 1024 * 1024, MaxGap = 64 * 1024, MaxRange = 8 * 1024 * 1024;

    public static HttpClient Client()
    {
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(20) }) { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("L5R-Emperor", null)); // GitHub refuses a request without one
        return client;
    }

    /// <summary>The names of an update's three files in a release.</summary>
    public static string AssetName(string platform, string commit) => $"L5R-Emperor-{(platform == "windows" ? "Windows" : "macOS")}-{commit[..8]}.update";

    /// <summary>The newest update for this system that is newer than the installed version, or null. An update that is not signed, or not by a trusted key, does not exist.</summary>
    public async Task<UpdateOffer?> Newest(string platform, string commit, long commitTime, IReadOnlyCollection<string> trusted, CancellationToken stop)
    {
        using var list = JsonDocument.Parse(await Get(api, MaxList, stop).ConfigureAwait(false));
        var found = new List<(string Published, string Tag, string Name)>();
        foreach (var release in list.RootElement.EnumerateArray())
        {
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            if (release.GetProperty("draft").GetBoolean() || !PackTag().IsMatch(tag)) continue;
            var names = release.GetProperty("assets").EnumerateArray().Select(a => a.GetProperty("name").GetString() ?? "").ToHashSet(StringComparer.Ordinal);
            var name = AssetName(platform, tag.Split('-')[3]);
            if (names.Contains(name) && names.Contains(name + ".sig") && names.Contains(name + ".pieces")) found.Add((release.GetProperty("published_at").GetString() ?? "", tag, name));
        }
        foreach (var (_, tag, name) in found.OrderByDescending(f => f.Published, StringComparer.Ordinal).Take(3))
        {
            var address = downloads + tag + "/" + name;
            var signed = await Get(address, MaxManifest, stop).ConfigureAwait(false); var signature = await Get(address + ".sig", 1024, stop).ConfigureAwait(false);
            if (Accept(signed, signature, platform, commit, commitTime, trusted) is { } manifest) return new(manifest, signed, signature, new Uri(address + ".pieces"));
        }
        return null;
    }

    /// <summary>The manifest, if it is signed, for this system, and newer than the installed version. An old signed update offered again is refused, so nobody can take a player back to a version with
    /// a known fault.</summary>
    public static UpdateManifest? Accept(byte[] signed, byte[] signature, string platform, string commit, long commitTime, IReadOnlyCollection<string> trusted)
    {
        if (!UpdateSigning.Holds(signed, signature, trusted)) return null;
        var manifest = UpdateManifest.Read(signed);
        return manifest.Platform == platform && manifest.Commit != commit && manifest.CommitTime > commitTime ? manifest : null;
    }

    /// <summary>Downloads the missing pieces, neighbours together.</summary>
    public async Task Fetch(Uri pieces, UpdateChunk[] missing, UpdateAssembly into, Action<long>? progress, CancellationToken stop)
    {
        var ordered = missing.OrderBy(c => c.Offset).ToArray(); long done = 0;
        for (var first = 0; first < ordered.Length;)
        {
            var last = first;
            while (last + 1 < ordered.Length && ordered[last + 1].Offset - End(ordered[last]) <= MaxGap && End(ordered[last + 1]) - ordered[first].Offset <= MaxRange) last++;
            var from = ordered[first].Offset; var length = (int)(End(ordered[last]) - from);
            var bytes = await Range(pieces, from, length, stop).ConfigureAwait(false);
            for (var i = first; i <= last; i++) into.Keep(ordered[i], bytes.AsMemory((int)(ordered[i].Offset - from), ordered[i].Stored));
            done += length; progress?.Invoke(done); first = last + 1;
        }
    }

    private static long End(UpdateChunk c) => c.Offset + c.Stored;

    private async Task<byte[]> Range(Uri address, long from, int length, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, address); request.Headers.Range = new RangeHeaderValue(from, from + length - 1);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
                // Anything but 206 would be the whole file, a gigabyte of it.
                if (response.StatusCode != HttpStatusCode.PartialContent) throw new HttpRequestException($"Expected part of the file, got {(int)response.StatusCode}.", null, response.StatusCode);
                var bytes = new byte[length]; using var stream = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
                await stream.ReadExactlyAsync(bytes, stop).ConfigureAwait(false); return bytes;
            }
            catch (Exception e) when (attempt < 4 && !stop.IsCancellationRequested && e is (HttpRequestException or IOException or TaskCanceledException)) { await Task.Delay(TimeSpan.FromSeconds(2 * attempt * attempt), stop).ConfigureAwait(false); }
        }
    }

    private async Task<byte[]> Get(string address, int most, CancellationToken stop)
    {
        using var response = await http.GetAsync(new Uri(address), HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false); response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false); using var memory = new MemoryStream(); var buffer = new byte[81920];
        for (int read; (read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0;) { memory.Write(buffer, 0, read); if (memory.Length > most) throw new InvalidDataException("The answer is larger than it can be."); }
        return memory.ToArray();
    }

    [GeneratedRegex(@"^friends-main-\d{8}-[0-9a-f]{8}-r\d{1,3}$")] private static partial Regex PackTag();
}
