using System.IO.Compression;
using System.Security.Cryptography;
using L5R.Update;

// Issue #1858. docs/UPDATES.md says when each is used.
//   make  <pack.zip> <windows|macos> <commit> <commit time> <folder>   the update's list and its pieces, from a finished pack
//   need  <update> <installed game folder>                             how much a player with that version would download
//   keys  <folder>                                                     a signing key and a spare, each behind a password that is typed here and never shown
//   sign  <key file> <update> [<update> ...]                           signs, after showing what is signed
//   trial-key <folder> | trial-serve <folder> <port>                   a throwaway key and a feed on this computer, for a trial build
try { return Run(args); }
catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or CryptographicException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); return 1; }

static int Run(string[] args)
{
    switch (args)
    {
        case ["make", var pack, var platform, var commit, var time, var folder]:
            {
                if (commit.Length != 40) throw new ArgumentException("Give the full commit.");
                Directory.CreateDirectory(folder); var path = Path.Combine(folder, UpdateFeed.AssetName(platform, commit)); UpdateManifest manifest;
                using (var zip = ZipFile.OpenRead(pack)) using (var pieces = new FileStream(path + ".pieces", FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20)) manifest = UpdateMaker.Make(zip, platform, commit, long.Parse(time), pieces);
                File.WriteAllBytes(path, manifest.Write());
                Console.WriteLine($"{path}: {manifest.Files.Length} files, {manifest.Chunks.Length} pieces, list {new FileInfo(path).Length:N0} bytes, pieces {manifest.StoredTotal:N0} bytes. Not signed."); return 0;
            }
        case ["need", var update, var installed]:
            {
                var manifest = UpdateManifest.Read(File.ReadAllBytes(update)); var clock = System.Diagnostics.Stopwatch.StartNew();
                var missing = new UpdateAssembly(manifest, installed, Path.Combine(installed, "no-work-folder")).Missing();
                Console.WriteLine($"{missing.Length} of {manifest.Chunks.Length} pieces, {missing.Sum(c => (long)c.Stored):N0} bytes to download; looked through the installed game in {clock.Elapsed.TotalSeconds:0.0} s"); return 0;
            }
        case ["keys", var folder]:
            {
                if (InRepository(folder)) throw new ArgumentException("Choose a folder outside the repository: these keys must never reach GitHub.");
                Directory.CreateDirectory(folder);
                foreach (var name in new[] { "update-key", "update-key-spare" })
                {
                    var path = Path.Combine(folder, name + ".pem"); if (File.Exists(path)) throw new IOException($"{path} is already there. It was not changed.");
                    Console.WriteLine(name == "update-key" ? "The signing key." : "The spare key, for when the first is lost. Keep it on another device, for example a USB stick.");
                    var password = Password("  Choose a password (12 characters or more): "); if (password.Length < 12) throw new ArgumentException("That is too short. No key was made.");
                    if (password != Password("  The same password again: ")) throw new ArgumentException("The two were not the same. No key was made.");
                    using var key = UpdateSigning.NewKey();
                    File.WriteAllText(path, key.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000)));
                    File.WriteAllText(Path.Combine(folder, name + ".public.txt"), UpdateSigning.PublicKey(key) + "\n");
                    Console.WriteLine("  Saved " + path);
                }
                Console.WriteLine("The two .public.txt files go into the game. The .pem files and the passwords are yours alone."); return 0;
            }
        case ["sign", var keyFile, .. var updates] when updates.Length > 0:
            {
                foreach (var update in updates) { var m = UpdateManifest.Read(File.ReadAllBytes(update)); Console.WriteLine($"{Path.GetFileName(update)}: {m.Platform}, commit {m.Commit}, of {DateTimeOffset.FromUnixTimeSeconds(m.CommitTime):d MMMM yyyy HH:mm} UTC, {m.Files.Length} files"); }
                using var key = ECDsa.Create(); key.ImportFromEncryptedPem(File.ReadAllText(keyFile), Password("Password of the key, to sign " + (updates.Length == 1 ? "it: " : "them: ")));
                foreach (var update in updates) { File.WriteAllBytes(update + ".sig", UpdateSigning.Sign(key, File.ReadAllBytes(update))); Console.WriteLine("Signed " + Path.GetFileName(update)); }
                return 0;
            }
        case ["trial-key", var folder]: Console.WriteLine(Trial.Key(folder)); return 0;
        case ["trial-serve", var folder, var port]: return Trial.Serve(folder, int.Parse(port));
        default: Console.Error.WriteLine("Usage: make <pack.zip> <windows|macos> <commit> <commit time> <folder> | need <update> <game folder> | keys <folder> | sign <key file> <update> [...] | trial-key <folder> | trial-serve <folder> <port>"); return 2;
    }
}

static bool InRepository(string folder) { for (var d = new DirectoryInfo(Path.GetFullPath(folder)); d is not null; d = d.Parent) if (Path.Exists(Path.Combine(d.FullName, ".git"))) return true; return false; }

static string Password(string ask)
{
    if (Console.IsInputRedirected) throw new ArgumentException("A password is typed in a window of your own, never passed in.");
    Console.Write(ask); var typed = new System.Text.StringBuilder();
    while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter) { if (key.Key == ConsoleKey.Backspace) { if (typed.Length > 0) typed.Length--; } else if (!char.IsControl(key.KeyChar)) typed.Append(key.KeyChar); }
    Console.WriteLine(); return typed.ToString();
}
