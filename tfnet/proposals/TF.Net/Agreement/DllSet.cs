using System.Text;
using TF.Net.Json;

namespace TF.Net.Agreement;

/// <summary>
/// <c>dlls.set</c> (docs/proposals.md §10.4): SHA-256 over the distinct lines <c>name:version:sha256\n</c>, sorted
/// by code point; <c>count</c> = number of distinct lines. Which DLLs are compared is decided by the peer
/// (every loaded DLL that can touch state, minus the exemptions of §10.4).
/// </summary>
public static class DllSet
{
    public static IReadOnlyList<string> Lines(IEnumerable<DllEntry> entries) =>
        entries.Select(e => $"{e.Name}:{e.Version}:{e.Sha256}\n").Distinct(StringComparer.Ordinal)
            .Order(CanonicalJson.CodePointOrder).ToList();

    public static DllSetRef Compute(IEnumerable<DllEntry> entries)
    {
        var lines = Lines(entries);
        return new DllSetRef { Set = CanonicalJson.Sha256(Encoding.UTF8.GetBytes(string.Concat(lines))), Count = lines.Count };
    }
}
