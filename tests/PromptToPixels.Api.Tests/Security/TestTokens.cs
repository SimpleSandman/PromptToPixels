using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Stands in for an identity provider: a signing key made in memory, the metadata document with its public half, and the
/// tokens the tests send.
/// </summary>
/// <remarks>
/// <para>
/// The keys are made when this class is first used and are gone with the process, so no key and no token is ever in a
/// file. The API under test sees only <see cref="Document"/>, which holds no private key.
/// </para>
/// <para>
/// Every time in a token is a fixed instant and never the clock. A valid token runs from the start of 2026 to the start of
/// 2037, which holds the real clock and the fake clock of <c>FixedClockAndSeedApiFixture</c>, at 2026-12-01. It ends in
/// 2037 because that is below 2,147,483,647 seconds, and how the token library reads a larger value was not read.
/// </para>
/// <para>
/// No method here decides anything, so this class has no tests of its own. The tests that get an answer other than 401
/// show that its valid tokens are accepted. A test names its token by a case name, so that no token reaches a test name or
/// the output.
/// </para>
/// </remarks>
public static class TestTokens
{
    /// <summary>The authority that the test host sets. No request ever goes there.</summary>
    public const string Authority = "https://issuer.test";

    /// <summary>The issuer name in the metadata document and in a valid token.</summary>
    public const string Issuer = Authority;

    /// <summary>The audience that the test host sets, and that a valid token names.</summary>
    public const string Audience = "p2p-api-tests";

    /// <summary>The subject of every token.</summary>
    public const string Subject = "test-user";

    /// <summary>A text that the wrong audience and the wrong issuer hold, for the check that no body repeats them.</summary>
    public const string Marker = "p2p-marker";

    /// <summary>Both scopes of the API as one claim value, written out and not taken from the API's constants.</summary>
    public const string BothScopes = "jobs.read jobs.write";

    // An audience and an issuer that the API does not accept.
    private const string WrongAudience = Marker + "-audience";
    private const string WrongIssuer = "https://" + Marker + "-issuer.test";

    // The claim name of a payload's scopes.
    private const string ScopeName = "scope";

    // The size of both keys, in bits.
    private const int KeySize = 2048;

    // The three instants of the tokens.
    private static readonly DateTimeOffset NotBefore = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expires = new(2037, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ExpiredAt = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

    // One signature at a time. Test classes run in parallel, and whether one key signs safely from several threads was not
    // read.
    private static readonly Lock MintLock = new();

    // The key the API trusts, through the document, and one it does not know. Static fields are set in the order they are
    // written, so the keys stand before the document and the default token.
    private static readonly RsaSecurityKey TrustedKey = new(RSA.Create(KeySize)) { KeyId = "test-key-1" };
    private static readonly RsaSecurityKey UnknownKey = new(RSA.Create(KeySize)) { KeyId = "test-key-2" };

    /// <summary>The metadata document: the issuer name and the public half of the trusted key.</summary>
    public static OpenIdConnectConfiguration Document { get; } = CreateDocument();

    /// <summary>A valid token with both scopes. The factory puts it on every client.</summary>
    public static string Default { get; } = WithScope(BothScopes);

    /// <summary>A valid token with the given value in its <c>scope</c> claim.</summary>
    /// <param name="scope">The value of the claim, or null for a token with no such claim.</param>
    /// <returns>The token.</returns>
    public static string WithScope(string? scope)
    {
        return Sign(Payload(Issuer, Audience, Expires, ScopeName, scope), TrustedKey);
    }

    /// <summary>
    /// A valid token with one claim of the given name where the scope claim usually stands. With another name than
    /// <c>scope</c> the token has no <c>scope</c> claim.
    /// </summary>
    /// <param name="claimName">The name of the claim.</param>
    /// <param name="value">The value of the claim.</param>
    /// <returns>The token.</returns>
    public static string WithOneClaim(string claimName, string value)
    {
        return Sign(Payload(Issuer, Audience, Expires, claimName, value), TrustedKey);
    }

    /// <summary>A token with both scopes that ended one day after it began, in January 2026.</summary>
    /// <returns>The token.</returns>
    public static string Expired()
    {
        return Sign(Payload(Issuer, Audience, ExpiredAt, ScopeName, BothScopes), TrustedKey);
    }

    /// <summary>A token with both scopes for another audience.</summary>
    /// <returns>The token.</returns>
    public static string ForWrongAudience()
    {
        return Sign(Payload(Issuer, WrongAudience, Expires, ScopeName, BothScopes), TrustedKey);
    }

    /// <summary>A token with both scopes that names another issuer.</summary>
    /// <returns>The token.</returns>
    public static string FromWrongIssuer()
    {
        return Sign(Payload(WrongIssuer, Audience, Expires, ScopeName, BothScopes), TrustedKey);
    }

    /// <summary>A token that is valid except for its signature, made with a key that is not in the document.</summary>
    /// <returns>The token.</returns>
    public static string SignedWithUnknownKey()
    {
        return Sign(Payload(Issuer, Audience, Expires, ScopeName, BothScopes), UnknownKey);
    }

    /// <summary>A token with a valid payload and no signature, built without the token library.</summary>
    /// <returns>The token: the header, a dot, the payload, and a dot with nothing after it.</returns>
    public static string Unsigned()
    {
        string payload = Payload(Issuer, Audience, Expires, ScopeName, BothScopes);
        return Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "." + Encode(payload) + ".";
    }

    // The payload as JSON text. A null value leaves the last claim out.
    private static string Payload(
        string issuer,
        string audience,
        DateTimeOffset expires,
        string claimName,
        string? claimValue)
    {
        JsonObject payload = new()
        {
            ["iss"] = issuer,
            ["aud"] = audience,
            ["sub"] = Subject,
            ["nbf"] = NotBefore.ToUnixTimeSeconds(),
            ["exp"] = expires.ToUnixTimeSeconds(),
        };
        if (claimValue is not null)
        {
            payload[claimName] = claimValue;
        }

        return payload.ToJsonString();
    }

    // Signs a payload with RS256.
    private static string Sign(string payload, RsaSecurityKey key)
    {
        lock (MintLock)
        {
            return new JsonWebTokenHandler().CreateToken(
                payload,
                new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        }
    }

    // The document's key is made from the public parameters alone. So the document holds no private key and shares no RSA
    // object with the key that signs.
    private static OpenIdConnectConfiguration CreateDocument()
    {
        RSAParameters publicHalf = TrustedKey.Rsa.ExportParameters(includePrivateParameters: false);
        OpenIdConnectConfiguration document = new() { Issuer = Issuer };
        document.SigningKeys.Add(new RsaSecurityKey(publicHalf) { KeyId = TrustedKey.KeyId });
        return document;
    }

    // The base64url text of a text's UTF-8 bytes.
    private static string Encode(string text)
    {
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
    }
}
