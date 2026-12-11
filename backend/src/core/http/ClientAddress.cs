using DotnetSvelte.Core.Config;
using Microsoft.AspNetCore.HttpOverrides;

namespace DotnetSvelte.Core.Http;

/// <summary>
/// Where the caller is, for the per-IP rate limits and the logs.
///
/// <para>
/// <c>X-Forwarded-For</c> is a list each hop appends to, and the left-hand entries come from the client, so reading the
/// first one lets anyone choose their own address: a new value per request resets a per-IP counter. The header is
/// therefore not parsed here at all. <see cref="Forwarding.UseTrustedForwarding"/> installs the framework's
/// forwarded-headers middleware with <c>ForwardLimit = TRUSTED_PROXY_HOPS</c>, which walks the list from the right and
/// so only ever reads the entries the proxies themselves wrote; everything after that reads the resulting connection
/// address through <see cref="ClientIp(HttpContext?)"/>.
/// </para>
/// </summary>
public static class ClientAddress
{
    /// <summary>The caller's address, or null when there is no request or the server could not determine one.</summary>
    public static string? ClientIp(this HttpContext? context) => context?.Connection.RemoteIpAddress?.ToString();
}

public static class Forwarding
{
    /// <summary>
    /// Rewrites the connection address from the trusted tail of <c>X-Forwarded-For</c>. With
    /// <c>TRUSTED_PROXY_HOPS=0</c> the header is ignored entirely and the socket address stands.
    /// </summary>
    public static IApplicationBuilder UseTrustedForwarding(this WebApplication app, Settings settings)
    {
        if (settings.TrustedProxyHops <= 0) return app;

        var options = new ForwardedHeadersOptions
        {
            // Only the address. Proto and Host would let a proxy (or anyone it trusts) change how links are built.
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = settings.TrustedProxyHops,
        };
        // The defaults trust loopback only, which no containerised proxy is. Trust is expressed by the hop count
        // instead: the entries read are the ones the proxies appended, whoever the immediate peer turns out to be.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        return app.UseForwardedHeaders(options);
    }
}
