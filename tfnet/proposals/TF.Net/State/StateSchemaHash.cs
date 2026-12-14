using System.Text.Json;
using System.Text.Json.Nodes;
using TF.Net.Agreement;
using TF.Net.Api;
using TF.Net.Json;

namespace TF.Net.State;

/// <summary>
/// Hashes of the state schema (docs/proposals.md §11.1, §10.5):
/// <list type="bullet">
/// <item>an extension's declaration is <c>{"id": "{mod}/{key}", "version": n, "fields": [ {name, type, role[, of]} ] | null}</c>,
///   its hash the canonical JSON SHA-256 of that object;</item>
/// <item><c>state_schema.hash</c> = hash of <c>{"base": base, "extensions": [refs sorted by id]}</c>;</item>
/// <item>a mod's <c>schema_ext</c> = hash of its refs sorted by id, null without extensions.</item>
/// </list>
/// </summary>
public static class StateSchemaHash
{
    public const string BaseV0 = "TF.State/0";

    public static JsonObject Declaration(string modId, StateExtension extension)
    {
        JsonNode? fields = null;
        if (extension.Fields != null)
        {
            var list = new JsonArray();
            foreach (var field in extension.Fields)
            {
                list.Add(JsonSerializer.SerializeToNode(StateFieldJson.From(field), TfNetJsonContext.Default.StateFieldJson));
            }

            fields = list;
        }

        return new JsonObject { ["id"] = $"{modId}/{extension.Key}", ["version"] = extension.Version, ["fields"] = fields };
    }

    public static StateExtensionRef Extension(string modId, StateExtension extension)
    {
        var declaration = Declaration(modId, extension);
        return new StateExtensionRef
        {
            Id = declaration["id"]!.GetValue<string>(),
            Version = extension.Version,
            Hash = CanonicalJson.Hash(JsonSerializer.SerializeToElement(declaration, TfNetJsonContext.Default.JsonObject)),
        };
    }

    public static string Compute(string schemaBase, IEnumerable<StateExtensionRef> extensions) =>
        CanonicalJson.Hash(JsonSerializer.SerializeToElement(new SchemaHashInput(schemaBase, Sorted(extensions)), TfNetJsonContext.Default.SchemaHashInput));

    public static string? ModExtensions(IReadOnlyCollection<StateExtensionRef> extensions) =>
        extensions.Count == 0 ? null : CanonicalJson.Hash(TfNetJson.ToElement(Sorted(extensions)));

    public static StateSchemaRef Reference(string schemaBase, IEnumerable<StateExtensionRef> extensions)
    {
        var sorted = Sorted(extensions);
        return new StateSchemaRef { Base = schemaBase, Hash = Compute(schemaBase, sorted), Extensions = sorted };
    }

    /// <summary>The extensions of every Gameplay declaration.</summary>
    public static List<StateExtensionRef> Extensions(IEnumerable<NetModDeclaration> declared) =>
        Sorted(declared.Where(d => d.Kind == NetModKind.Gameplay)
            .SelectMany(d => d.StateExtensions.Select(e => Extension(d.Id, e))));

    private static List<StateExtensionRef> Sorted(IEnumerable<StateExtensionRef> extensions)
    {
        var list = extensions.ToList();
        list.Sort((a, b) => CanonicalJson.CompareCodePoints(a.Id, b.Id));
        return list;
    }
}

public sealed record SchemaHashInput(
    [property: System.Text.Json.Serialization.JsonPropertyName("base")] string Base,
    [property: System.Text.Json.Serialization.JsonPropertyName("extensions")] List<StateExtensionRef> Extensions);
