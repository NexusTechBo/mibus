using System.Text.Json;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MiBus.Api.OpenApi;

internal sealed class NullableReferenceSchemaTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        if (document.Components?.Schemas is { } schemas)
        {
            foreach (var name in schemas.Keys.ToList())
            {
                schemas[name] = Normalize(schemas[name]);
            }
        }

        foreach (var operation in (document.Paths?.Values ?? Enumerable.Empty<IOpenApiPathItem>()).SelectMany(path => path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>()))
        {
            foreach (var content in Contents(operation))
            {
                if (content.Schema is not null)
                {
                    content.Schema = Normalize(content.Schema);
                }
            }
        }

        return Task.CompletedTask;
    }

    private static IEnumerable<OpenApiMediaType> Contents(OpenApiOperation operation) =>
        (operation.RequestBody?.Content?.Values ?? [])
            .Concat((operation.Responses?.Values ?? Enumerable.Empty<IOpenApiResponse>()).SelectMany(response => response.Content?.Values ?? []))
            .OfType<OpenApiMediaType>();

    internal static void Rewrite(OpenApiSchema schema)
    {
        if (schema.Properties is { Count: > 0 } properties)
        {
            foreach (var name in properties.Keys.ToList())
            {
                properties[name] = Normalize(properties[name]);
            }
        }

        if (schema.Items is not null)
        {
            schema.Items = Normalize(schema.Items);
        }

        if (schema.AdditionalProperties is not null)
        {
            schema.AdditionalProperties = Normalize(schema.AdditionalProperties);
        }

        RewriteAll(schema.AllOf);
        RewriteAll(schema.OneOf);
        RewriteAll(schema.AnyOf);
    }

    private static void RewriteAll(IList<IOpenApiSchema>? schemas)
    {
        if (schemas is null)
        {
            return;
        }

        for (var i = 0; i < schemas.Count; i++)
        {
            schemas[i] = Normalize(schemas[i]);
        }
    }

    private static IOpenApiSchema Normalize(IOpenApiSchema candidate)
    {
        if (candidate is not OpenApiSchema schema)
        {
            return candidate;
        }

        if (TryGetNullableReference(schema.OneOf, out var reference) || TryGetNullableReference(schema.AnyOf, out reference))
        {
            return new OpenApiSchema
            {
                AnyOf = [reference, new OpenApiSchema { Enum = [null!] }],
                Description = schema.Description,
            };
        }

        Rewrite(schema);
        return schema;
    }

    private static bool TryGetNullableReference(IList<IOpenApiSchema>? alternatives, out IOpenApiSchema reference)
    {
        reference = null!;
        if (alternatives is not { Count: 2 })
        {
            return false;
        }

        var nullIndex = alternatives[0] is OpenApiSchema first && IsNullOnly(first) ? 0
            : alternatives[1] is OpenApiSchema second && IsNullOnly(second) ? 1
            : -1;
        if (nullIndex < 0 || alternatives[1 - nullIndex] is not OpenApiSchemaReference target)
        {
            return false;
        }

        reference = target;
        return true;
    }

    private static bool IsNullOnly(OpenApiSchema schema) =>
        schema.Type is null or JsonSchemaType.Null
        && schema.Properties is not { Count: > 0 }
        && schema.AllOf is not { Count: > 0 }
        && schema.OneOf is not { Count: > 0 }
        && schema.AnyOf is not { Count: > 0 }
        && (schema.Type == JsonSchemaType.Null
            || (schema.Enum is { Count: 1 } values && IsJsonNull(values[0])));

    private static bool IsJsonNull(System.Text.Json.Nodes.JsonNode? node) =>
        node is null || node.GetValueKind() == JsonValueKind.Null;
}
