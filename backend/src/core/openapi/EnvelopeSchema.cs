using System.Text.Json.Nodes;
using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DotnetSvelte.Core.OpenApi;

/// <summary>Endpoints return their DTO, so the specification has to be told about the envelope around it.</summary>
internal static class EnvelopeSchema
{
    public static OpenApiOptions AddEnvelope(this OpenApiOptions options)
    {
        options.AddDocumentTransformer(async (document, context, ct) =>
            document.AddComponent(nameof(ResponseMeta),
                await context.GetOrCreateSchemaAsync(typeof(ResponseMeta), cancellationToken: ct)));

        options.AddOperationTransformer((operation, context, _) =>
        {
            if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<BareResponse>().Any())
                WrapSuccess(operation, context.Document);
            return Task.CompletedTask;
        });
        return options;
    }

    private static void WrapSuccess(OpenApiOperation operation, OpenApiDocument? document)
    {
        foreach (var (status, response) in operation.Responses ?? [])
        {
            if (!status.StartsWith('2')) continue;
            if (response.Content?.TryGetValue("application/json", out var body) is not true) continue;
            if (body.Schema is not { } payload) continue;

            body.Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string> { "code", "data", "meta" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["code"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Enum = [JsonValue.Create(ResponseCodes.Success)!],
                    },
                    ["data"] = payload,
                    ["meta"] = new OpenApiSchemaReference(nameof(ResponseMeta), document),
                },
            };
        }
    }
}
