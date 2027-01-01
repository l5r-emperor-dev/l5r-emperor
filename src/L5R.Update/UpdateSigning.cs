using System.Security.Cryptography;

namespace L5R.Update;

/// <summary>Only a manifest signed with a key Mendon holds is ever installed. The private keys are never in the repository, on GitHub or on a server.</summary>
public static class UpdateSigning
{
    private static ReadOnlySpan<byte> Purpose => "L5R Emperor update\0"u8; // a signature made for anything else is no signature here

    private static byte[] Message(byte[] manifest) => [.. Purpose, .. manifest];

    public static byte[] Sign(ECDsa key, byte[] manifest) => key.SignData(Message(manifest), HashAlgorithmName.SHA256);

    /// <summary>Whether one of the trusted public keys (base64) signed these bytes.</summary>
    public static bool Holds(byte[] manifest, byte[] signature, IEnumerable<string> trusted)
    {
        foreach (var known in trusted)
        {
            using var key = ECDsa.Create();
            try { key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(known), out _); if (key.VerifyData(Message(manifest), signature, HashAlgorithmName.SHA256)) return true; }
            catch (CryptographicException) { } // not a signature this key can read
        }
        return false;
    }

    public static ECDsa NewKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public static string PublicKey(ECDsa key) => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
}
