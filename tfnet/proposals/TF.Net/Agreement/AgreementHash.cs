using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TF.Net.Json;

namespace TF.Net.Agreement;

/// <summary>
/// Hash rules of the session agreement (docs/proposals.md §10.5). The agreement hash is the canonical JSON
/// SHA-256 of the agreement without its <c>hash</c> member, after sorting its unordered sets by code point:
/// <c>mods</c> by id, <c>state_schema.extensions</c> by id, <c>rng.streams</c> by name, <c>content.dlc</c>.
/// </summary>
public static class AgreementHash
{
    public static string Compute(SessionAgreement agreement) => Compute(TfNetJson.ToElement(agreement));

    public static string Compute(JsonElement agreement) => CanonicalJson.Sha256(Encoding.UTF8.GetBytes(Canonical(agreement)));

    /// <summary>The canonical text that is hashed.</summary>
    public static string Canonical(JsonElement agreement)
    {
        var node = Normalized(agreement);
        node.Remove("hash");
        return CanonicalJson.Write(JsonSerializer.SerializeToElement(node, TfNetJsonContext.Default.JsonObject));
    }

    public static AgreementParts Parts(SessionAgreement agreement) => Parts(TfNetJson.ToElement(agreement));

    public static AgreementParts Parts(JsonElement agreement)
    {
        var node = Normalized(agreement);
        return new AgreementParts
        {
            Net = HashNode(node["net"]),
            StateSchema = node["state_schema"]!["hash"]!.GetValue<string>(),
            Mods = HashNode(node["mods"]),
            Dlls = node["dlls"]!["set"]!.GetValue<string>(),
            Content = HashNode(node["content"]),
            Rng = HashNode(node["rng"]),
            Platform = HashNode(node["platform"]),
        };
    }

    public static string NetConfig(NetConfig net) => CanonicalJson.Hash(TfNetJson.ToElement(net));

    /// <summary>The <c>settings</c> hash of a mod: canonical JSON of its MatchSettings as an object of strings.</summary>
    public static string Settings(IReadOnlyDictionary<string, string>? settings)
    {
        var node = new JsonObject();
        foreach (var (key, value) in settings ?? new Dictionary<string, string>()) node[key] = value;
        return CanonicalJson.Hash(JsonSerializer.SerializeToElement(node, TfNetJsonContext.Default.JsonObject));
    }

    private static JsonObject Normalized(JsonElement agreement)
    {
        var node = JsonNode.Parse(agreement.GetRawText())!.AsObject();
        SortBy(node["mods"] as JsonArray, "id");
        SortBy(node["state_schema"]?["extensions"] as JsonArray, "id");
        SortBy(node["rng"]?["streams"] as JsonArray, "name");
        SortBy(node["content"]?["dlc"] as JsonArray, null);
        return node;
    }

    private static void SortBy(JsonArray? array, string? key)
    {
        if (array == null) return;
        var items = array.ToList();
        array.Clear();
        items.Sort((a, b) => CanonicalJson.CompareCodePoints(
            (key == null ? a : a?[key])?.GetValue<string>(), (key == null ? b : b?[key])?.GetValue<string>()));
        foreach (var item in items) array.Add(item);
    }

    private static string HashNode(JsonNode? node) =>
        CanonicalJson.Hash(JsonSerializer.SerializeToElement(node ?? throw new FormatException("missing agreement part"),
            TfNetJsonContext.Default.JsonNode));
}
