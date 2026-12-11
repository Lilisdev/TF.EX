using TF.Net.Agreement;
using TF.Net.Api;

namespace TF.Net.Tests;

/// <summary>docs/proposals.md §10.3: only state/logic mods are listed; Cosmetic/LocalOnly and DLL-less mods never are.</summary>
public static class AgreementModsTests
{
    public static void Run(Check check)
    {
        var registry = new NetModRegistry();
        registry.Declare(new NetModDeclaration { Id = "Hyperfold.Inner", Version = "0.2.0", Kind = NetModKind.Gameplay });
        registry.Declare(new NetModDeclaration { Id = "Some.Skins", Version = "1.0.0", Kind = NetModKind.Cosmetic });
        registry.Declare(new NetModDeclaration { Id = "Some.Menu", Version = "1.0.0", Kind = NetModKind.LocalOnly });
        registry.Declare(new NetModDeclaration
        {
            Id = "Example.Netcode", Version = "0.31.0", Kind = NetModKind.Gameplay,
            MatchSettings = () => new Dictionary<string, string> { ["Ticks"] = "1", ["Forecast"] = "0", ["Delay"] = "3" },
        });

        LoadedMod[] loaded =
        [
            new("Some.Skins", "1.0.0", true), new("Some.Menu", "1.0.0", true), new("Hyperfold.Inner", "0.2.0", true),
            new("Undeclared.Dll", "3.1.0", true), new("Levels.Only", "1.0.0", false), new("Example.Netcode", "0.31.0", true),
        ];
        var mods = AgreementMods.Select(loaded, registry.Declared);
        check.That(mods.Select(m => m.Id).SequenceEqual(["Example.Netcode", "Hyperfold.Inner", "Undeclared.Dll"]),
            $"agreement mods: {string.Join(", ", mods.Select(m => m.Id))}");
        check.Equal("sha256:44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a", mods[1].Settings, "empty settings hash = sha256(\"{}\")");
        check.Equal(AgreementHash.Settings(new Dictionary<string, string> { ["Delay"] = "3", ["Forecast"] = "0", ["Ticks"] = "1" }), mods[0].Settings, "settings hash ignores order");

        Throws<InvalidOperationException>(check, "duplicate id", () => registry.Declare(new NetModDeclaration { Id = "Some.Skins", Version = "1", Kind = NetModKind.Cosmetic }));
        Throws<ArgumentException>(check, "cosmetic with state", () => registry.Declare(new NetModDeclaration
            { Id = "X", Version = "1", Kind = NetModKind.Cosmetic, StateExtensions = [new("k", 1)] }));
        Throws<ArgumentException>(check, "duplicate extension key", () => registry.Declare(new NetModDeclaration
            { Id = "Y", Version = "1", Kind = NetModKind.Gameplay, StateExtensions = [new("k", 1), new("k", 2)] }));
        Throws<ArgumentException>(check, "slash in key", () => registry.Declare(new NetModDeclaration
            { Id = "Z", Version = "1", Kind = NetModKind.Gameplay, StateExtensions = [new("a/b", 1)] }));
    }

    private static void Throws<T>(Check check, string what, Action action) where T : Exception
    {
        try
        {
            action();
            check.That(false, $"{what}: no {typeof(T).Name}");
        }
        catch (T)
        {
            check.That(true, what);
        }
    }
}
