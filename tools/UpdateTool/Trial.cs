using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using L5R.Update;

/// <summary>Stands in for GitHub on this computer: a feed of the updates in one folder, signed with a throwaway key. Only a trial build (docs/UPDATES.md) listens to it.</summary>
internal static class Trial
{
    public static string Key(string folder)
    {
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, "trial-only.key"); using var key = UpdateSigning.NewKey();
        if (File.Exists(path)) key.ImportPkcs8PrivateKey(File.ReadAllBytes(path), out _); else File.WriteAllBytes(path, key.ExportPkcs8PrivateKey());
        return UpdateSigning.PublicKey(key);
    }

    public static int Serve(string folder, int port)
    {
        using var key = UpdateSigning.NewKey(); key.ImportPkcs8PrivateKey(File.ReadAllBytes(Path.Combine(folder, "trial-only.key")), out _);
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start(); Console.WriteLine("Serving " + folder);
        while (true)
        {
            var context = listener.GetContext();
            try { Answer(context, folder, key); } catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { Console.WriteLine("  broken off: " + e.Message); }
        }
    }

    private static void Answer(HttpListenerContext context, string folder, ECDsa key)
    {
        var path = context.Request.Url!.AbsolutePath; using var response = context.Response; var range = context.Request.Headers["Range"]; Console.WriteLine($"{path} {range}");
        if (path == "/releases")
        {
            foreach (var update in Directory.GetFiles(folder, "*.update")) File.WriteAllBytes(update + ".sig", UpdateSigning.Sign(key, File.ReadAllBytes(update)));
            var releases = Directory.GetFiles(folder, "*.update").OrderBy(File.GetLastWriteTimeUtc).Select((f, i) =>
                new { tag_name = $"friends-main-20270101-{Path.GetFileNameWithoutExtension(f)[^8..]}-r1", draft = false, published_at = $"2027-01-01T00:00:{i:00}Z", assets = new[] { "", ".sig", ".pieces" }.Select(e => new { name = Path.GetFileName(f) + e }) });
            var json = JsonSerializer.SerializeToUtf8Bytes(releases); response.OutputStream.Write(json); return;
        }
        // Only the updates that are in the folder: what is asked for is compared with their names and never used as one.
        var file = Directory.GetFiles(folder, "*.update*").FirstOrDefault(f => path.StartsWith("/download/", StringComparison.Ordinal) && path.EndsWith("/" + Path.GetFileName(f), StringComparison.Ordinal));
        if (file is null) { response.StatusCode = 404; return; }
        response.ContentType = "application/octet-stream"; response.Headers["X-Content-Type-Options"] = "nosniff";
        using var stream = File.OpenRead(file); long from = 0, length = stream.Length;
        if (range is not null) { var ends = range["bytes=".Length..].Split('-'); from = long.Parse(ends[0]); length = long.Parse(ends[1]) - from + 1; response.StatusCode = 206; response.Headers["Content-Range"] = $"bytes {from}-{from + length - 1}/{stream.Length}"; }
        response.ContentLength64 = length; stream.Position = from; var buffer = new byte[1 << 20];
        while (length > 0) { var read = stream.Read(buffer, 0, (int)Math.Min(length, buffer.Length)); if (read == 0) break; response.OutputStream.Write(buffer, 0, read); length -= read; }
    }
}
