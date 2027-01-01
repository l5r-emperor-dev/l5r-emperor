using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using L5R.Update;

/// <summary>Issue #1858: what the game accepts as an update, and that it ends up with exactly the signed version or with nothing.</summary>
internal static class UpdateTests
{
    private const string OldCommit = "1111111111111111111111111111111111111111", NewCommit = "2222222222222222222222222222222222222222";
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static async Task<bool> Refused(Func<Task> attempt) { try { await attempt(); return false; } catch (Exception e) when (e is InvalidDataException or HttpRequestException) { return true; } }

    private static byte[] Noise(int seed, int length) { var data = new byte[length]; new Random(seed).NextBytes(data); return data; }

    public static void Pieces()
    {
        var before = Noise(1, 12_000_000); byte[] after = [.. before[..400_000], .. Noise(2, 777), .. before[400_000..]];
        static List<string> Cut(Stream stream) { var list = new List<string>(); long at = 0; Chunker.Cut(stream, (position, piece) => { Check(position == at, "The pieces follow each other."); at += piece.Length; list.Add(UpdateManifest.HashOf(piece.Span)); }); return list; }
        var (one, two) = (Cut(new MemoryStream(before)), Cut(new MemoryStream(after)));
        Check(two.Except(one).Count() <= 3, $"Something inserted near the start changes the pieces around it and no more ({two.Except(one).Count()} of {two.Count} are new).");
        Check(Cut(new Dribble(before)).SequenceEqual(one), "The cuts do not depend on how the file is read."); Check(Cut(new MemoryStream([])).Count == 0, "An empty file has no pieces.");
    }

    private sealed class Dribble(byte[] data) : MemoryStream(data) { public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 7919)); }

    public static async Task Lists()
    {
        static UpdateManifest Of(string path, string? link = null) => new("windows", NewCommit, 2, [], [new(path, false, link, link is null ? UpdateManifest.HashOf([]) : "", 0, [])]);
        var good = UpdateManifest.Read(Of("data/L5R.Core.dll").Write()); Check(good.Files[0].Path == "data/L5R.Core.dll" && good.Commit == NewCommit && good.CommitTime == 2, "A list survives being written and read.");
        foreach (var path in new[] { "../evil.exe", "a/../../evil", "/etc/x", "C:/x", "a\\b", "a//b", "a/", "", "NUL", "a/con.txt", "x:stream", "trailing. ", "dot./x" })
            Check(await Refused(() => { UpdateManifest.Read(Of(path).Write()); return Task.CompletedTask; }), "A path outside the game's folder is refused: " + path);
        foreach (var link in new[] { "/etc/passwd", "../../x", "..\\x" }) Check(await Refused(() => { UpdateManifest.Read(Of("a/link", link).Write()); return Task.CompletedTask; }), "A link that leaves the folder is refused: " + link);
        UpdateManifest.Read(Of("Frameworks/A/Current", "../B").Write());
        var through = new UpdateManifest("macos", NewCommit, 2, [], [new("a/link", false, "b", "", 0, []), new("a/link/file", false, null, UpdateManifest.HashOf([]), 0, [])]);
        Check(await Refused(() => { UpdateManifest.Read(through.Write()); return Task.CompletedTask; }), "Nothing is written through a link.");
        var bytes = Of("x").Write(); for (var cut = 0; cut < bytes.Length; cut++) { var part = bytes[..cut]; Check(await Refused(() => { UpdateManifest.Read(part); return Task.CompletedTask; }), $"A list cut off at {cut} is refused."); }
        Check(await Refused(() => { UpdateManifest.Read([.. bytes, 0]); return Task.CompletedTask; }), "So is one with something after its end.");
    }

    public static void Signatures()
    {
        using var mine = UpdateSigning.NewKey(); using var spare = UpdateSigning.NewKey(); using var other = UpdateSigning.NewKey(); string[] trusted = [UpdateSigning.PublicKey(mine), UpdateSigning.PublicKey(spare)];
        var bytes = new UpdateManifest("windows", NewCommit, 200, [], []).Write(); var signature = UpdateSigning.Sign(mine, bytes);
        UpdateManifest? Accept(byte[] m, byte[] s, string platform = "windows", string commit = OldCommit, long time = 100) => UpdateFeed.Accept(m, s, platform, commit, time, trusted);
        Check(Accept(bytes, signature) is not null && Accept(bytes, UpdateSigning.Sign(spare, bytes)) is not null, "Either of the two keys will do.");
        Check(Accept(bytes, UpdateSigning.Sign(other, bytes)) is null, "Nobody else's will."); Check(Accept(bytes, []) is null && Accept(bytes, new byte[64]) is null, "An update without a signature is none.");
        Check(Accept(bytes, mine.SignData(bytes, HashAlgorithmName.SHA256)) is null, "A signature this key gave something else is none either.");
        for (var i = 0; i < bytes.Length; i++) { var changed = (byte[])bytes.Clone(); changed[i] ^= 1; Check(Accept(changed, signature) is null, $"One changed bit is enough (byte {i})."); }
        Check(Accept(bytes, signature, platform: "macos") is null, "An update for the other system is not taken."); Check(Accept(bytes, signature, commit: NewCommit) is null && Accept(bytes, signature, time: 200) is null && Accept(bytes, signature, time: 300) is null, "The same version, and an older one, are not taken.");
        Check(UpdateFeed.Accept(bytes, signature, "windows", OldCommit, 100, []) is null, "A game without a key takes nothing.");
    }

    /// <summary>GitHub, as far as an update goes.</summary>
    private sealed class Shelf : HttpMessageHandler
    {
        public readonly Dictionary<string, byte[]> Files = new(StringComparer.Ordinal); public readonly List<string> Asked = []; public long Sent; public bool IgnoresRanges; public int FailAfter = int.MaxValue;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            var address = request.RequestUri!.AbsoluteUri; Asked.Add(address); Check(request.Headers.ToString().Replace("Range", "").Split('\n', StringSplitOptions.RemoveEmptyEntries).All(l => l.Contains("bytes=") || l.Trim() == "User-Agent: L5R-Emperor"), "The request says nothing about the player: " + request.Headers);
            if (!Files.TryGetValue(address, out var data)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (request.Headers.Range is not { } range || IgnoresRanges) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
            if (--FailAfter < 0) throw new OperationCanceledException("The game was closed.", stop);
            var (from, to) = ((int)range.Ranges.Single().From!, (int)range.Ranges.Single().To!); Sent += to - from + 1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(data, from, to - from + 1) });
        }
    }

    public static async Task WholeWay()
    {
        var root = Path.Combine(Path.GetTempPath(), "l5r-update-" + Guid.NewGuid().ToString("N")); var parent = Path.Combine(root, "L5R Emperor 100% & co!"); var game = Path.Combine(parent, "game");
        try
        {
            Directory.CreateDirectory(Path.Combine(game, "data")); File.WriteAllText(Path.Combine(parent, "Play L5R Emperor.cmd"), "");
            var art = Noise(5, 9_000_000); byte[] newArt = [.. art[..3_000_000], .. Noise(6, 200_000), .. art[3_000_000..]]; var code = Noise(7, 300_000);
            File.WriteAllBytes(Path.Combine(game, "L5R-Emperor.exe"), code); File.WriteAllBytes(Path.Combine(game, "L5R-Emperor.pck"), art); File.WriteAllText(Path.Combine(game, "data", "gone.dll"), "removed in the new version");
            var fresh = new Dictionary<string, byte[]> { ["L5R-Emperor.exe"] = code, ["L5R-Emperor.pck"] = newArt, ["data/new.dll"] = new byte[600_000], ["data/empty"] = [] };
            using var packed = new MemoryStream();
            using (var zip = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
            {
                zip.CreateEntry("L5R Emperor/READ ME.txt");
                foreach (var (name, data) in fresh) { using var s = zip.CreateEntry("L5R Emperor/game/" + name).Open(); s.Write(data); }
            }
            using var pack = new ZipArchive(packed); using var pieces = new MemoryStream(); var manifest = UpdateMaker.Make(pack, "windows", NewCommit, 200, pieces); var signed = manifest.Write();
            using var key = UpdateSigning.NewKey(); string[] trusted = [UpdateSigning.PublicKey(key)]; using var shelf = new Shelf(); using var http = new HttpClient(shelf, disposeHandler: false); http.DefaultRequestHeaders.UserAgent.ParseAdd("L5R-Emperor");
            const string tag = "friends-main-20270105-22222222-r1"; var at = UpdateFeed.Downloads + tag + "/L5R-Emperor-Windows-22222222.update";
            void Publish(string name, bool draft = false, string asset = "L5R-Emperor-Windows-22222222.update") => shelf.Files[UpdateFeed.Api] = JsonSerializer.SerializeToUtf8Bytes(new[] { new { tag_name = "catalogue-art-1", draft = false, published_at = "2027-02-01T00:00:00Z", assets = new[] { new { name = asset } } }, new { tag_name = name, draft, published_at = "2027-01-05T00:00:00Z", assets = new[] { new { name = asset }, new { name = asset + ".sig" }, new { name = asset + ".pieces" } } } });
            shelf.Files[at] = signed; shelf.Files[at + ".pieces"] = pieces.ToArray(); var feed = new UpdateFeed(http); var none = CancellationToken.None;
            Task<UpdateOffer?> Look() => feed.Newest("windows", OldCommit, 100, trusted, none);

            Publish(tag); shelf.Files[at + ".sig"] = new byte[70]; Check(await Look() is null, "An update with a false signature is passed over.");
            shelf.Files[at + ".sig"] = UpdateSigning.Sign(key, signed); Publish(tag, draft: true); Check(await Look() is null, "So is a draft."); Publish("friends-main-../x"); Check(await Look() is null, "And a name that is no friends pack's.");
            Publish(tag); var offer = await Look() ?? throw new InvalidOperationException("The signed update is found."); Check(shelf.Asked.All(a => a.StartsWith("https://api.github.com/repos/l5r-emperor-dev/") || a.StartsWith("https://github.com/l5r-emperor-dev/")), "Only our releases page is asked.");

            using var install = UpdateInstall.Of(Path.Combine(game, "L5R-Emperor.exe")) ?? throw new InvalidOperationException("The installed game is recognised.");
            Check(UpdateInstall.Of(Path.Combine(game, "data", "L5R-Emperor.exe")) is null, "A copy somewhere else does not update itself.");
            Check(UpdateInstall.Of(Path.Combine(game, "L5R-Emperor.exe")) is null, "A second copy of the game leaves the update to the first.");
            shelf.IgnoresRanges = true; Check(await Refused(() => new UpdateFeed(http).Fetch(offer.Pieces, offer.Manifest.Chunks[..1], new(offer.Manifest, game, install.Work), null, none)), "An answer with the whole file is not taken for a part."); shelf.IgnoresRanges = false;
            var before = shelf.Sent; await install.Prepare(feed, offer, null, none); var sent = shelf.Sent - before;
            Check(sent < 1_200_000, $"Only what changed is downloaded ({sent:N0} bytes)."); Check(File.ReadAllBytes(Path.Combine(game, "L5R-Emperor.pck")).AsSpan().SequenceEqual(art) && File.Exists(Path.Combine(game, "data", "gone.dll")), "The installed game is untouched until the next start.");
            var made = Path.Combine(install.Work, "new"); Check(fresh.All(f => File.ReadAllBytes(Path.Combine(made, f.Key)).AsSpan().SequenceEqual(f.Value)) && Directory.GetFiles(made, "*", SearchOption.AllDirectories).Length == fresh.Count, "The new version is exactly the published one.");

            Check(install.Waiting(OldCommit, 100, trusted) is not null, "It waits for the next start."); File.AppendAllText(Path.Combine(made, "data", "new.dll"), "x"); Check(install.Waiting(OldCommit, 100, trusted) is null && !install.HasReady, "If a file changes meanwhile, it is not installed.");
            await install.Prepare(feed, offer, null, none); File.WriteAllText(Path.Combine(made, "extra.dll"), "x"); Check(install.Waiting(OldCommit, 100, trusted) is null, "Nor with a file too many.");
            await install.Prepare(feed, offer, null, none); Check(install.Waiting(OldCommit, 100, []) is null, "Nor when the key is not trusted.");

            // The game is closed during the download; the next start goes on from there.
            Directory.Delete(Path.Combine(game), recursive: true); Directory.CreateDirectory(game); shelf.FailAfter = 1; before = shelf.Sent;
            try { await install.Prepare(feed, offer, null, none); Check(false, "The download was cut off."); } catch (OperationCanceledException) { }
            Check(!install.HasReady, "Half an update is not installed."); shelf.FailAfter = int.MaxValue; await install.Prepare(feed, offer, null, none);
            Check(install.Waiting(OldCommit, 100, trusted) is not null && shelf.Sent - before <= offer.Manifest.StoredTotal, "What was fetched is not fetched again.");

            shelf.Files[at + ".pieces"][pieces.Length / 2] ^= 1; Check(await Refused(() => install.Prepare(feed, offer, null, none)) && !install.HasReady, "A changed piece is refused.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>The script itself, on Windows, with a program that closes at once in place of a new version that does not work.</summary>
    public static async Task PutsBack()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), "l5r-update-" + Guid.NewGuid().ToString("N")); var parent = Path.Combine(root, "L5R's 100% & co!"); var game = Path.Combine(parent, "game");
        try
        {
            Directory.CreateDirectory(game); File.WriteAllText(Path.Combine(parent, "Play L5R Emperor.cmd"), ""); var program = Path.Combine(game, "L5R-Emperor.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), program); File.WriteAllText(Path.Combine(game, "version"), "old");
            using (var install = UpdateInstall.Of(program)!)
            {
                var made = Path.Combine(install.Work, "new"); Directory.CreateDirectory(made); File.Copy(program, Path.Combine(made, "L5R-Emperor.exe")); File.WriteAllText(Path.Combine(made, "version"), "new");
                install.HandOver(new("windows", NewCommit, 2, [], []));
            }
            var bad = Path.Combine(parent, ".l5r-update", "bad", "version");
            for (var i = 0; i < 300 && !(File.Exists(bad) && File.Exists(Path.Combine(game, "version"))); i++) await Task.Delay(100);
            Check(File.Exists(bad) && File.ReadAllText(bad) == "new" && File.ReadAllText(Path.Combine(game, "version")) == "old", "A new version that closes before its menu is taken away and the old one comes back.");
            await Task.Delay(1000); using var again = UpdateInstall.Of(program)!; again.WasPutBack(); Check(again.FailedCommit == NewCommit, "It is remembered as the one that failed.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
