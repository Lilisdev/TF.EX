using TF.Net.Api;
using TF.Net.State;

namespace TF.Net.Agreement;

/// <summary>A loaded mod as the peer implementation sees it (FortRise metadata).</summary>
public sealed record LoadedMod(string Id, string Version, bool HasDll);

/// <summary>
/// Which mods enter <c>SessionAgreement.mods</c> (docs/proposals.md §10.3): Gameplay declarations, and DLL mods
/// that did not declare themselves (state/logic-unknown, the safe default). Cosmetic and LocalOnly mods and mods
/// without a DLL are never listed.
/// </summary>
public static class AgreementMods
{
    public static List<StateMod> Select(IEnumerable<LoadedMod> loaded, IReadOnlyList<NetModDeclaration> declared)
    {
        var mods = new List<StateMod>();
        foreach (var mod in loaded)
        {
            var declaration = declared.FirstOrDefault(d => d.Id == mod.Id);
            if (declaration == null)
            {
                if (mod.HasDll) mods.Add(new StateMod { Id = mod.Id, Version = mod.Version, SchemaExt = null, Settings = AgreementHash.Settings(null) });
            }
            else if (declaration.Kind == NetModKind.Gameplay)
            {
                mods.Add(Entry(declaration));
            }
        }

        mods.Sort((a, b) => Json.CanonicalJson.CompareCodePoints(a.Id, b.Id));
        return mods;
    }

    public static StateMod Entry(NetModDeclaration declaration) => new()
    {
        Id = declaration.Id,
        Version = declaration.Version,
        SchemaExt = StateSchemaHash.ModExtensions(declaration.StateExtensions.Select(e => StateSchemaHash.Extension(declaration.Id, e)).ToList()),
        Settings = AgreementHash.Settings(declaration.MatchSettings?.Invoke()),
    };
}
