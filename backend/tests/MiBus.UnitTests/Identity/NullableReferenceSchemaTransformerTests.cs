using MiBus.Api.OpenApi;
using Microsoft.OpenApi;

namespace MiBus.UnitTests.Identity;

public sealed class NullableReferenceSchemaTransformerTests
{
    [Fact]
    public async Task NullableReferences_BecomeAnyOfReferenceOrNull_InPropertiesItemsAndEitherOrder()
    {
        var document = new OpenApiDocument { Components = new OpenApiComponents { Schemas = new Dictionary<string, IOpenApiSchema>() } };
        document.Components.Schemas["Target"] = new OpenApiSchema { Type = JsonSchemaType.Object };
        var target = new OpenApiSchemaReference("Target", document);
        var owner = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["viaOneOf"] = new OpenApiSchema { OneOf = [NullEnum(), target] },
                ["viaAnyOf"] = new OpenApiSchema { AnyOf = [target, new OpenApiSchema { Type = JsonSchemaType.Null }] },
                ["list"] = new OpenApiSchema { Type = JsonSchemaType.Array, Items = new OpenApiSchema { OneOf = [target, NullEnum()] } },
                ["realUnion"] = new OpenApiSchema { OneOf = [target, new OpenApiSchema { Type = JsonSchemaType.String }] },
            },
        };
        document.Components.Schemas["Owner"] = owner;

        await new NullableReferenceSchemaTransformer().TransformAsync(document, null!, TestContext.Current.CancellationToken);

        foreach (var name in new[] { "viaOneOf", "viaAnyOf" })
        {
            AssertNullableReference(owner.Properties![name]);
        }

        AssertNullableReference(owner.Properties!["list"].Items!);
        Assert.Equal(2, owner.Properties!["realUnion"].OneOf!.Count);
    }

    private static void AssertNullableReference(IOpenApiSchema schema)
    {
        var rewritten = Assert.IsType<OpenApiSchema>(schema);
        Assert.Null(rewritten.OneOf);
        Assert.Null(rewritten.AllOf);
        Assert.Null(rewritten.Type);
        Assert.Equal(2, rewritten.AnyOf!.Count);
        Assert.IsType<OpenApiSchemaReference>(rewritten.AnyOf[0]);
        var nullBranch = Assert.IsType<OpenApiSchema>(rewritten.AnyOf[1]);
        Assert.Null(nullBranch.Type);
        Assert.Null(Assert.Single(nullBranch.Enum!));
    }

    private static OpenApiSchema NullEnum() => new() { Enum = [null!] };
}
