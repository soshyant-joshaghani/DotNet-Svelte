using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DotnetSvelte.Core.OpenApi;

/// <summary>
/// Writes the OpenAPI document to a file and exits: <c>dotnet DotnetSvelte.Api.dll --openapi path.json</c>.
///
/// <para>
/// This is where the generated TypeScript and <c>docs/frontend/api-endpoints.md</c> come from
/// (<c>__ctrl__\dotnet-svelte-ctrl.bat api types</c> runs it). It asks the same document provider the <c>/openapi.json</c>
/// endpoint uses, so what it writes is what the API serves. The host does start, because routes only reach the API
/// explorer once the request pipeline is built, but <see cref="Prepare"/> drops the migrations and seeders and moves
/// Kestrel to a random loopback port first, so regenerating the contract needs no database, Redis or free port.
/// </para>
/// </summary>
public static class OpenApiDumpCommand
{
    private const string Flag = "--openapi";

    public static bool IsRequested(string[] args, out string path)
    {
        var index = Array.IndexOf(args, Flag);
        if (index < 0)
        {
            path = "";
            return false;
        }

        path = index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal)
            ? args[index + 1]
            : "openapi.json";
        return true;
    }

    /// <summary>
    /// Makes the host startable with nothing behind it: the API's own startup services (migrations, seeders) are removed and Kestrel listens on a
    /// random loopback port. Kestrel's own hosted service stays, since starting it is what builds the pipeline and hands the routes to the API explorer.
    /// </summary>
    public static void Prepare(WebApplicationBuilder builder)
    {
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        // The same document on every machine: whatever ENVIRONMENT the .env or the shell says, the dump behaves as
        // local, so the local-only routes are described and the production secret checks do not stop the dump.
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ENVIRONMENT"] = "local" });

        var ours = builder.Services
            .Where(service => service.ServiceType == typeof(IHostedService)
                              && service.ImplementationType?.Assembly == typeof(OpenApiDumpCommand).Assembly)
            .ToList();
        foreach (var service in ours) builder.Services.Remove(service);
    }

    public static async Task<int> RunAsync(WebApplication app, string path)
    {
        // A WebApplication hands its routes to the endpoint data sources the API explorer reads only while the
        // request pipeline is built, which happens on start. Without this the document comes out with no paths.
        await app.StartAsync();
        var services = app.Services;

        // The provider is registered per document name ("v1" here, from AddOpenApi); the unkeyed lookup is only a
        // fallback in case a future version registers it plainly as well.
        var provider = services.GetKeyedService<IOpenApiDocumentProvider>(OpenApiSetup.DocumentName)
                       ?? services.GetService<IOpenApiDocumentProvider>()
                       ?? throw new InvalidOperationException("No OpenAPI document provider is registered.");
        var document = await provider.GetOpenApiDocumentAsync();

        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        await using var file = new StreamWriter(full, append: false);
        document.SerializeAs(OpenApiSpecVersion.OpenApi3_0, new OpenApiJsonWriter(file));
        await file.FlushAsync();

        await app.StopAsync();
        Console.WriteLine($"OpenAPI document written to {full}");
        return 0;
    }
}
