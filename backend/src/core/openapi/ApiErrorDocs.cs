using DotnetSvelte.Core.Errors;

namespace DotnetSvelte.Core.OpenApi;

/// <summary>
/// One error an endpoint can answer with, declared on the endpoint so it reaches the specification — and from there
/// the generated TypeScript and <c>docs/frontend/api-endpoints.md</c>.
/// </summary>
/// <param name="Code">The code from the module's <c>XResponseCodes</c> class.</param>
/// <param name="Status">The HTTP status it comes with.</param>
/// <param name="When">
/// One line on what makes it happen, written for whoever is calling the endpoint — "the note belongs to someone else",
/// not "RequireRoundsAsync threw".
/// </param>
public sealed record ApiErrorDoc(string Code, int Status, string When);

/// <summary>Collected from an endpoint's <see cref="ApiErrorDoc"/> metadata by the OpenAPI operation transformer.</summary>
public static class ApiErrorDocsExtensions
{
    /// <summary>
    /// Declares the business errors of an endpoint.
    ///
    /// <para>
    /// This is documentation, not behaviour: it changes nothing at runtime and nothing enforces that the list is
    /// complete. Declare the codes a client has to branch on; the status-derived ones
    /// (<see cref="ResponseCodes.FromStatus"/>) are documented once, for every endpoint, and need no entry.
    /// </para>
    ///
    /// <code>
    /// group.MapPatch("/{id}/admin", …)
    ///     .WithErrors(
    ///         new ApiErrorDoc(UserResponseCodes.EmailTaken, 409, "Another user already has this email"))
    /// </code>
    /// </summary>
    public static TBuilder WithErrors<TBuilder>(this TBuilder builder, params ApiErrorDoc[] errors)
        where TBuilder : IEndpointConventionBuilder
    {
        foreach (var error in errors) builder.WithMetadata(error);
        return builder;
    }
}
