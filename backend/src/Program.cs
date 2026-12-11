using DotnetSvelte;
using DotnetSvelte.Core.Config;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddDotEnv();
builder.WebHost.UseUrls(
    $"http://{builder.Configuration["APP_HOST"] ?? "0.0.0.0"}:{builder.Configuration["APP_PORT"] ?? "8000"}");
builder.Services.AddFoxg();

// `--openapi <path>` writes the specification and exits: that is how the generated TypeScript and
// docs/frontend/api-endpoints.md are made (`__ctrl__\dotnet-svelte-ctrl.bat api types`). It needs no database or Redis.
var dumpOpenApi = DotnetSvelte.Core.OpenApi.OpenApiDumpCommand.IsRequested(args, out var openApiPath);
if (dumpOpenApi) DotnetSvelte.Core.OpenApi.OpenApiDumpCommand.Prepare(builder);

var app = builder.Build();
app.UseFoxg();
if (dumpOpenApi) return await DotnetSvelte.Core.OpenApi.OpenApiDumpCommand.RunAsync(app, openApiPath);

app.Run();
return 0;

public partial class Program;
