using System.Security.Cryptography;
using System.Text;

namespace DotnetSvelte.Core.Security;

/// <summary>
/// One key per purpose, all derived from <c>SECRET_KEY</c> with HKDF-SHA256, so the raw secret is never handed to a
/// primitive directly and a second use of the secret (a one-time code, a signed link) gets its own key instead of
/// sharing the token one. A purpose label is permanent: changing one invalidates everything keyed by it, so add a new
/// label rather than editing an old one.
/// </summary>
public static class SecretKeys
{
    private static readonly byte[] Salt = Encoding.UTF8.GetBytes("dotnet-svelte/keys/v1");

    /// <summary>Signs the session token (<see cref="JwtTokenService"/>).</summary>
    public const string TokenSigning = "jwt-hs256";

    /// <summary>A 32-byte key for one purpose. The same inputs always give the same key, so nothing has to be stored.</summary>
    public static byte[] For(string secretKey, string purpose) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secretKey), 32, Salt, Encoding.UTF8.GetBytes(purpose));
}
