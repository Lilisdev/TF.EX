using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace TF.Net.Tests;

/// <summary>
/// README.md, Rules: TF.Net references only the BCL (System.*, netstandard, mscorlib); its project has
/// no PackageReference, no ProjectReference and no Reference. No file of TF.Net except README.md names an
/// implementation: the specification speaks of "a client", "the server", "the relay".
/// </summary>
public static class DependencyTests
{
    public static readonly string[] Assemblies = ["TF.Net"];

    /// <summary>
    /// Names of the first client implementation, matched case-insensitively, allowed in README.md only. Built
    /// from parts so that this file does not contain them.
    /// </summary>
    public static readonly string[] ImplementationNames = ["TF" + ".EX", "Tf" + "Ex", "TF" + "-EX", "D" + "Shad"];

    /// <summary>Paths relative to the TF.Net root that may name an implementation.</summary>
    // README.md and the protocol documentation may name the reference implementation: the user's rule is
    // that the implementation is the authority on the fixed values (240 Hz tick, rollback window, input
    // delay), so the protocols have to cite it. Code, projects and vectors still may not: naming it there
    // would mean depending on it.
    public static readonly string[] NamingAllowedIn = ["README.md"];

    public static bool IsAllowed(string reference) =>
        reference.StartsWith("System", StringComparison.Ordinal) || reference is "netstandard" or "mscorlib";

    public static List<string> ForbiddenReferences(string path)
    {
        using var pe = new PEReader(File.OpenRead(path));
        var metadata = pe.GetMetadataReader();
        return metadata.AssemblyReferences
            .Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name))
            .Where(name => !IsAllowed(name))
            .ToList();
    }

    /// <summary>"file:line: name" for every implementation name under root, outside .git, bin, obj and README.md.</summary>
    public static List<string> ImplementationNamesIn(string root)
    {
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (NamingAllowedIn.Contains(Path.GetFileName(relative))
                || relative.StartsWith("docs/", StringComparison.Ordinal)
                || relative.Contains("/docs/", StringComparison.Ordinal)) continue;
            if (relative.Split('/').Any(part => part is ".git" or "bin" or "obj")) continue;

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var name in ImplementationNames.Where(n => lines[i].Contains(n, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add($"{relative}:{i + 1}: {name}");
                }
            }
        }

        return found;
    }

    public static void Run(Check check, string repoRoot)
    {
        foreach (var name in Assemblies)
        {
            var path = Path.Combine(AppContext.BaseDirectory, name + ".dll");
            check.Run($"{name}.dll references", () =>
            {
                var bad = ForbiddenReferences(path);
                check.That(bad.Count == 0, $"{name}.dll references {string.Join(", ", bad)}");
            });

            var project = Path.Combine(repoRoot, "src", name, name + ".csproj");
            check.Run($"{name}.csproj", () =>
            {
                var xml = XDocument.Load(project);
                var packages = xml.Descendants("PackageReference").Select(e => (string?)e.Attribute("Include")).ToList();
                check.That(packages.Count == 0, $"{name}.csproj has package references: {string.Join(", ", packages)}");
                var projects = xml.Descendants("ProjectReference").Select(e => Path.GetFileName(((string?)e.Attribute("Include") ?? "").Replace('\\', '/'))).ToList();
                check.That(projects.Count == 0, $"{name}.csproj references {string.Join(", ", projects)}");
                check.That(!xml.Descendants("Reference").Any(), $"{name}.csproj has <Reference> items");
            });
        }

        // The rule itself must catch any non-BCL assembly: a game or mod assembly, a serializer, a JSON library.
        foreach (var bad in new[] { "Some.Game", "TowerFall", "FNA", "FortRise", "0Harmony", "MonoMod.Utils", "Newtonsoft.Json", "MessagePack", ImplementationNames[0] + ".Domain", ImplementationNames[0] + ".Net" })
        {
            check.That(!IsAllowed(bad), $"dependency rule allows {bad}");
        }

        // And it does run on real metadata: this test assembly references TF.Net, which is not allowed for TF.Net itself.
        var self = typeof(DependencyTests).Assembly.Location;
        check.That(ForbiddenReferences(self).Contains("TF.Net"), "dependency check does not see TF.Net.Tests -> TF.Net");

        // Only README.md names an implementation.
        check.Run("implementation names", () =>
        {
            check.That(File.Exists(Path.Combine(repoRoot, "README.md")), $"{repoRoot}: no README.md (not the TF.Net root?)");
            foreach (var hit in ImplementationNamesIn(repoRoot)) check.That(false, $"names an implementation outside README.md and docs/: {hit}");
        });

        // TF.Netplay.UI may reference the protocol records and nothing else (user 14/12: the screens are
        // uncoupled from the protocols — no transport, no game type, no serializer reached through them).
        check.Run("netplay ui references", () =>
        {
            var csproj = Path.Combine(repoRoot, "src", "TF.Netplay.UI", "TF.Netplay.UI.csproj");
            if (!File.Exists(csproj)) return; // the project is optional in a bare TF.Net checkout
            var xml = File.ReadAllText(csproj);
            var refs = System.Text.RegularExpressions.Regex.Matches(xml, "ProjectReference\\s+Include=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value.Replace('\\', '/')).ToArray();
            check.That(refs.Length == 1 && refs[0].EndsWith("TF.Net/TF.Net.csproj"), $"TF.Netplay.UI references: {string.Join(", ", refs)}");
            check.That(!xml.Contains("PackageReference"), "TF.Netplay.UI carries a PackageReference");
        });

        // And the scan matches any case form.
        foreach (var sample in new[] { ImplementationNames[0].ToLowerInvariant(), ImplementationNames[1].ToUpperInvariant() })
        {
            check.That(ImplementationNames.Any(n => sample.Contains(n, StringComparison.OrdinalIgnoreCase)), $"name scan misses {sample}");
        }
    }
}
