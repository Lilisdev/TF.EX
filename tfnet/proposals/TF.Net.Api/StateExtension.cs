namespace TF.Net.Api;

/// <summary>
/// Role of a state field (docs/proposals.md §11.1): only <see cref="Gameplay"/> fields enter the light digest.
/// </summary>
public enum StateRole
{
    /// <summary>Changes what happens next.</summary>
    Gameplay,

    /// <summary>Rendering only: sprite timers, sine counters, flashes, screen shake, background layers.</summary>
    Cosmetic,

    /// <summary>Statistics, event logs.</summary>
    Bookkeeping,
}

/// <summary>Value types of the state schema and their light digest encoding (docs/proposals.md §11.2).</summary>
public enum StateFieldType
{
    Bool,
    Int32,
    UInt32,
    Int64,
    UInt64,
    Float,
    Double,
    String,
    Bytes,
    Vector2,

    /// <summary>A list of <see cref="StateField.Of"/> (a primitive type name or a struct name).</summary>
    List,

    /// <summary>A nullable nested struct named <see cref="StateField.Of"/>.</summary>
    Struct,
}

/// <param name="Of">Element type of a List, or struct name of a Struct; null otherwise.</param>
public sealed record StateField(string Name, StateFieldType Type, StateRole Role, string? Of = null);

/// <summary>
/// State a mod adds, stored today through TF.State's <c>RegisterStateEvents(mod, key, save, load)</c>.
/// Its schema id is <c>"{mod id}/{Key}"</c>. Without <paramref name="Fields"/> the bytes are opaque and hashed whole.
/// Extensions only add: they never change a base field.
/// </summary>
public sealed record StateExtension(string Key, int Version, IReadOnlyList<StateField>? Fields = null);
