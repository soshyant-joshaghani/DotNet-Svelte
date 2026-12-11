using System.Reflection;
using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DotnetSvelte.Core.OpenApi;

/// <summary>
/// Makes the specification say what the API actually answers.
///
/// <para>
/// The routes return their DTOs and <see cref="EnvelopeFilter"/> wraps them, so without this the specification would
/// describe the DTO alone and every generated client would be wrong about the shape. These transformers wrap each 2xx
/// schema in the envelope, document the error body once, and publish the response-code catalogue — which is what
/// <c>docs/frontend/api-endpoints.md</c> and the generated TypeScript are built from.
/// </para>
/// </summary>
public static class EnvelopeDocs
{
    public const string MetaSchema = "ResponseMeta";
    public const string ErrorSchema = "ApiErrorEnvelope";

    /// <summary>Document extension listing every response code the backend knows. The generator turns it into a union type.</summary>
    public const string CodesExtension = "x-response-codes";

    /// <summary>
    /// Document extension listing the shared codes: the ones in <see cref="ResponseCodes"/> itself, which any endpoint
    /// can answer with. Everything in <see cref="CodesExtension"/> that is not in here belongs to one module, and the
    /// generated docs group it under that module's name.
    /// </summary>
    public const string SharedCodesExtension = "x-shared-response-codes";

    /// <summary>Operation extension listing the declared business errors of that endpoint.</summary>
    public const string OperationErrorsExtension = "x-error-codes";

    /// <summary>Operation extension marking an endpoint that answers outside the envelope.</summary>
    public const string RawExtension = "x-raw-response";

    /// <summary>Wraps the 2xx schemas of one operation and documents its errors.</summary>
    public static void Envelope(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        var raw = context.Description.ActionDescriptor.EndpointMetadata.OfType<BareResponse>().FirstOrDefault();
        if (raw is not null)
        {
            operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            operation.Extensions[RawExtension] = new JsonNodeExtension(raw.Reason ?? "an outside standard fixes this body");
        }

        if (operation.Responses is null) return;

        foreach (var (status, response) in operation.Responses)
        {
            if (!int.TryParse(status, out var code)) continue;

            if (code is >= 200 and < 300)
            {
                if (raw is not null) continue;
                if (response.Content?.TryGetValue("application/json", out var json) is not true) continue;
                if (json.Schema is null) continue;
                json.Schema = Wrap(json.Schema, context.Document);
                continue;
            }

            // Every failure is the same body, whatever produced it.
            if (response.Content is not null && response.Content.ContainsKey("application/json"))
                response.Content["application/json"].Schema = new OpenApiSchemaReference(ErrorSchema, context.Document);
        }

        var declared = context.Description.ActionDescriptor.EndpointMetadata.OfType<ApiErrorDoc>().ToList();
        if (declared.Count == 0) return;

        foreach (var group in declared.GroupBy(e => e.Status.ToString()))
        {
            operation.Responses.TryGetValue(group.Key, out var existing);
            var lines = string.Join("\n", group.Select(e => $"- `{e.Code}` — {e.When}"));
            operation.Responses[group.Key] = new OpenApiResponse
            {
                Description = string.IsNullOrWhiteSpace(existing?.Description) ? lines : $"{existing.Description}\n{lines}",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/json"] = new() { Schema = new OpenApiSchemaReference(ErrorSchema, context.Document) },
                },
            };
        }

        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions[OperationErrorsExtension] = new JsonNodeExtension(
            new System.Text.Json.Nodes.JsonArray([.. declared.Select(e =>
                (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["code"] = e.Code,
                    ["status"] = e.Status,
                    ["when"] = e.When,
                })]));
    }

    /// <summary>Adds the shared schemas and the code catalogue to the document.</summary>
    public static void Describe(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();

        document.Components.Schemas[MetaSchema] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "Facts about the answer rather than in it. request_id, timestamp and status are always present.",
            Required = new HashSet<string> { "request_id", "timestamp", "status" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["request_id"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String | JsonSchemaType.Null,
                    Description = "The request's id, also in the X-Correlation-Id header and on every log line of the request "
                                  + "(and of a job it queued). Quote it in a bug report.",
                },
                ["timestamp"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date-time" },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                ["message"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Errors only: one English sentence, for a log or an operator. Branch on `code`, not on this.",
                },
                ["field"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Validation errors: the offending input field, in wire spelling.",
                },
                ["details"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Description = "Extra facts for this code, documented with the code.",
                },
            },
        };

        document.Components.Schemas[ErrorSchema] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "A failed answer. `data` is always null; `code` says what happened and `meta.message` says it in words.",
            Required = new HashSet<string> { "code", "data", "meta" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["code"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "The error code: a business code such as USER_EMAIL_TAKEN, or one derived from the status.",
                    // The whole catalogue, so a generated client can narrow the field instead of taking any string.
                    Enum = [.. KnownCodes().Select(c => (System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonValue.Create(c)!)],
                },
                ["data"] = new OpenApiSchema { Type = JsonSchemaType.Null },
                ["meta"] = new OpenApiSchemaReference(MetaSchema, document),
            },
        };

        document.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        document.Extensions[CodesExtension] = new JsonNodeExtension(
            new System.Text.Json.Nodes.JsonArray([.. KnownCodes().Select(c => (System.Text.Json.Nodes.JsonNode)c)]));
        document.Extensions[SharedCodesExtension] = new JsonNodeExtension(
            new System.Text.Json.Nodes.JsonArray([.. SharedCodes().Select(c => (System.Text.Json.Nodes.JsonNode)c)]));
    }

    private static OpenApiSchema Wrap(IOpenApiSchema payload, OpenApiDocument? document) => new()
    {
        Type = JsonSchemaType.Object,
        Description = "The response envelope: the payload is in `data` (docs/frontend/api-contract.md).",
        Required = new HashSet<string> { "code", "data", "meta" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["code"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "Always SUCCESS on a 2xx answer.",
                Enum = [System.Text.Json.Nodes.JsonValue.Create(ResponseCodes.Success)],
            },
            ["data"] = payload,
            ["meta"] = new OpenApiSchemaReference(MetaSchema, document),
        },
    };

    /// <summary>
    /// Every code the backend can answer with: the shared ones, the status-derived ones, and the constants of every
    /// <c>*ResponseCodes</c> class in the assembly. Found by reflection on purpose — a module that adds a catalogue
    /// gets its codes into the specification, the generated union type and the docs without touching this file.
    /// </summary>
    public static IReadOnlyList<string> KnownCodes() =>
        [.. typeof(ResponseCodes).Assembly
            .GetTypes()
            .Where(t => t.IsClass && t.IsAbstract && t.IsSealed && t.Name.EndsWith("ResponseCodes", StringComparison.Ordinal))
            .SelectMany(Constants)
            .Concat(SharedCodes())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>The codes any endpoint can answer with: <see cref="ResponseCodes"/>' own constants and every code a
    /// status maps to. A module catalogue never repeats these.</summary>
    public static IReadOnlyList<string> SharedCodes() =>
        [.. Constants(typeof(ResponseCodes))
            .Concat(Enumerable.Range(400, 132).Concat(Enumerable.Range(500, 12)).Select(ResponseCodes.FromStatus))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);
}
