using System.Text.Json.Serialization;
using TF.Net.Api;

namespace TF.Net.State;

/// <summary>
/// A state schema description (docs/proposals.md §11.1): named structs whose fields carry a type and a role.
/// Schema v0 (base "TF.State/0") describes TF.State's GameState as it is; the peer implementation encodes the
/// live values with <see cref="DigestWriter"/> in this field order. TF.Net computes no digest of a game state.
/// </summary>
public sealed record StateSchema
{
    [JsonPropertyName("base")] public string Base { get; init; } = "";

    /// <summary>Name of the root struct.</summary>
    [JsonPropertyName("root")] public string Root { get; init; } = "";

    [JsonPropertyName("structs")] public List<StateStruct> Structs { get; init; } = [];

    public StateStruct Struct(string name) =>
        Structs.FirstOrDefault(s => s.Name == name) ?? throw new KeyNotFoundException($"no struct {name} in {Base}");
}

public sealed record StateStruct
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("fields")] public List<StateFieldJson> Fields { get; init; } = [];
}

/// <summary>JSON form of <see cref="StateField"/>: type and role in snake_case/lowercase (see <see cref="StateNames"/>).</summary>
public sealed record StateFieldJson
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("type")] public string Type { get; init; } = "";
    [JsonPropertyName("role")] public string Role { get; init; } = "";

    [JsonPropertyName("of")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Of { get; init; }

    public static StateFieldJson From(StateField field) => new()
    {
        Name = field.Name,
        Type = StateNames.Of(field.Type),
        Role = StateNames.Of(field.Role),
        Of = field.Of,
    };

    public StateField ToField() => new(Name, StateNames.Type(Type), StateNames.Role(Role), Of);
}

/// <summary>Wire names of <see cref="StateFieldType"/> and <see cref="StateRole"/>.</summary>
public static class StateNames
{
    private static readonly (StateFieldType Type, string Name)[] Types =
    [
        (StateFieldType.Bool, "bool"), (StateFieldType.Int32, "int32"), (StateFieldType.UInt32, "uint32"),
        (StateFieldType.Int64, "int64"), (StateFieldType.UInt64, "uint64"), (StateFieldType.Float, "float"),
        (StateFieldType.Double, "double"), (StateFieldType.String, "string"), (StateFieldType.Bytes, "bytes"),
        (StateFieldType.Vector2, "vector2"), (StateFieldType.List, "list"), (StateFieldType.Struct, "struct"),
    ];

    public static string Of(StateFieldType type) => Types.First(t => t.Type == type).Name;

    public static StateFieldType Type(string name) =>
        Types.FirstOrDefault(t => t.Name == name) is { Name: not null } found ? found.Type : throw new FormatException($"unknown state field type {name}");

    public static bool IsPrimitive(string name) => name is not ("list" or "struct") && Types.Any(t => t.Name == name);

    public static string Of(StateRole role) => role switch
    {
        StateRole.Gameplay => "gameplay",
        StateRole.Cosmetic => "cosmetic",
        StateRole.Bookkeeping => "bookkeeping",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    public static StateRole Role(string name) => name switch
    {
        "gameplay" => StateRole.Gameplay,
        "cosmetic" => StateRole.Cosmetic,
        "bookkeeping" => StateRole.Bookkeeping,
        _ => throw new FormatException($"unknown state role {name}"),
    };
}
