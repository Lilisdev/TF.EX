namespace TF.Net.Api;

/// <summary>
/// The declarations made by loaded mods. Mods call <see cref="NetMods.Declare"/> from their <c>Load()</c>;
/// the peer implementation reads <see cref="NetMods.Declared"/> when it builds a session agreement.
/// </summary>
public sealed class NetModRegistry
{
    private readonly object gate = new();
    private readonly List<NetModDeclaration> declarations = [];

    public IReadOnlyList<NetModDeclaration> Declared
    {
        get
        {
            lock (gate)
            {
                return declarations.ToArray();
            }
        }
    }

    /// <exception cref="ArgumentException">Empty id or version, a duplicate extension key, or an extension on a non-Gameplay mod.</exception>
    /// <exception cref="InvalidOperationException">The mod id was already declared.</exception>
    public void Declare(NetModDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        if (string.IsNullOrWhiteSpace(declaration.Id)) throw new ArgumentException("Id is empty", nameof(declaration));
        if (string.IsNullOrWhiteSpace(declaration.Version)) throw new ArgumentException($"{declaration.Id}: Version is empty", nameof(declaration));
        if (declaration.Kind != NetModKind.Gameplay && declaration.StateExtensions.Count > 0)
        {
            throw new ArgumentException($"{declaration.Id}: only Gameplay mods can extend the state", nameof(declaration));
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var extension in declaration.StateExtensions)
        {
            if (string.IsNullOrEmpty(extension.Key) || extension.Key.Contains('/'))
                throw new ArgumentException($"{declaration.Id}: invalid state extension key '{extension.Key}'", nameof(declaration));
            if (!keys.Add(extension.Key))
                throw new ArgumentException($"{declaration.Id}: state extension '{extension.Key}' declared twice", nameof(declaration));
        }

        lock (gate)
        {
            if (declarations.Any(d => d.Id == declaration.Id))
                throw new InvalidOperationException($"{declaration.Id} is already declared");
            declarations.Add(declaration);
        }
    }

    public NetModDeclaration? Find(string id)
    {
        lock (gate)
        {
            return declarations.FirstOrDefault(d => d.Id == id);
        }
    }
}

/// <summary>The process-wide <see cref="NetModRegistry"/> shared by every mod (one TF.Net.Api.dll under FortRise).</summary>
public static class NetMods
{
    public static NetModRegistry Registry { get; } = new();

    public static void Declare(NetModDeclaration declaration) => Registry.Declare(declaration);

    public static IReadOnlyList<NetModDeclaration> Declared => Registry.Declared;
}
