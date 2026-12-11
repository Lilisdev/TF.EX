namespace TF.Net.Api;

/// <summary>What a mod changes, for netplay (docs/tfnet-module.md §5).</summary>
public enum NetModKind
{
    /// <summary>Drawing only (skins, effects, HUD). Never listed, never compared.</summary>
    Cosmetic,

    /// <summary>UI, pages, input remap, menus, tools: changes nothing simulated. Never listed.</summary>
    LocalOnly,

    /// <summary>Changes state or logic: listed in the session agreement and must match on every peer.</summary>
    Gameplay,
}

/// <summary>
/// A mod's netplay declaration. Gameplay declarations enter <c>SessionAgreement.mods</c> as
/// <c>{id, version, schema_ext, settings}</c>; Cosmetic and LocalOnly ones remove the mod and its DLLs from
/// the agreement. A DLL mod that does not declare itself is treated as Gameplay (listed and compared).
/// </summary>
public sealed record NetModDeclaration
{
    /// <summary>FortRise mod name, e.g. "Lili.ExampleBot".</summary>
    public required string Id { get; init; }

    /// <summary>Exact version, compared for Gameplay mods.</summary>
    public required string Version { get; init; }

    public required NetModKind Kind { get; init; }

    /// <summary>DLL file names this declaration covers (e.g. "Hyperfold.Inner.dll"); empty = the mod's own DLLs.</summary>
    public IReadOnlyList<string> Assemblies { get; init; } = [];

    /// <summary>State the mod adds to the game state (stored by the peer implementation, described here).</summary>
    public IReadOnlyList<StateExtension> StateExtensions { get; init; } = [];

    /// <summary>Named RNG streams the mod draws from, e.g. "gameplay".</summary>
    public IReadOnlyList<string> RngStreams { get; init; } = [];

    /// <summary>Values that must match on every peer; hashed into the agreement's <c>settings</c>.</summary>
    public Func<IReadOnlyDictionary<string, string>>? MatchSettings { get; init; }

    /// <summary>False for optional content (e.g. a variant pack only needed when used).</summary>
    public bool RequiresOnEveryPeer { get; init; } = true;
}

/// <summary>
/// For mods that cannot run code early or should not reference TF.Net at run time:
/// <c>[assembly: TF.Net.Api.NetplayMod(TF.Net.Api.NetModKind.Cosmetic)]</c>. Read from assembly metadata
/// by the peer implementation; Gameplay mods with state extensions use <see cref="NetMods.Declare"/> instead.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class NetplayModAttribute(NetModKind kind) : Attribute
{
    public NetModKind Kind { get; } = kind;

    /// <summary>Mod id when it differs from the assembly name.</summary>
    public string? Id { get; init; }
}
