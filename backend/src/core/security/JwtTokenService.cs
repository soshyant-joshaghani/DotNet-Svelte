using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DotnetSvelte.Core.Config;
using Microsoft.AspNetCore.WebUtilities;

namespace DotnetSvelte.Core.Security;

/// <summary>What a valid token says: who, and the security stamp the user had when it was issued.</summary>
public sealed record TokenClaims(Guid UserId, string Stamp);

/// <summary>
/// HS256 JWT with claims sub, aud, stm (the user's security stamp) and exp. Hand-rolled so any SECRET_KEY length works.
/// The key is an HKDF subkey of SECRET_KEY (<see cref="SecretKeys"/>), not the secret itself. Tokens of another FoxG
/// backend are therefore not accepted here, and the other way round: each backend verifies the tokens it issued.
/// </summary>
public sealed class JwtTokenService(Settings settings)
{
    /// <summary>The <c>aud</c> claim: a token minted for another service or purpose is refused.</summary>
    public const string Audience = "dotnet-svelte";

    private static readonly string Header = Base64UrlTextEncoder.Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());

    public string Create(Guid subject, string stamp, TimeSpan lifetime)
    {
        var exp = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { sub = subject.ToString(), aud = Audience, stm = stamp, exp });
        var signingInput = $"{Header}.{Base64UrlTextEncoder.Encode(payload)}";
        return $"{signingInput}.{Base64UrlTextEncoder.Encode(Sign(signingInput))}";
    }

    public TokenClaims? Validate(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return null;

            var header = JsonDocument.Parse(Base64UrlTextEncoder.Decode(parts[0])).RootElement;
            if (header.GetProperty("alg").GetString() != "HS256") return null;

            var expected = Sign($"{parts[0]}.{parts[1]}");
            if (!CryptographicOperations.FixedTimeEquals(expected, Base64UrlTextEncoder.Decode(parts[2]))) return null;

            var payload = JsonDocument.Parse(Base64UrlTextEncoder.Decode(parts[1])).RootElement;
            if (payload.GetProperty("exp").GetInt64() <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;

            if (payload.GetProperty("aud").GetString() != Audience) return null;
            if (!Guid.TryParse(payload.GetProperty("sub").GetString(), out var id)) return null;
            var stamp = payload.GetProperty("stm").GetString();
            return string.IsNullOrEmpty(stamp) ? null : new TokenClaims(id, stamp);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException
                                       or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    // Derived per call: HKDF-SHA256 is cheap next to the request this signs, and caching it would mean holding key
    // material for the process's life for no measurable gain.
    private byte[] Sign(string input) =>
        HMACSHA256.HashData(SecretKeys.For(settings.SecretKey, SecretKeys.TokenSigning), Encoding.ASCII.GetBytes(input));
}
