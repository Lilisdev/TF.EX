using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TF.Net.Json;

/// <summary>
/// Canonical JSON and its SHA-256 (docs/proposals.md §10.5): object keys sorted by Unicode code point (= UTF-8
/// byte order), no whitespace, integers only (|n| ≤ 2^53−1, no fraction, no exponent), strings in UTF-8 with
/// only <c>\" \\ \b \f \n \r \t</c> and <c>\u00xx</c> (lowercase hex, other code points below 0x20) escaped.
/// Hashes are written <c>"sha256:" + lowercase hex</c>.
/// </summary>
public static class CanonicalJson
{
    public const long MaxSafeInteger = 9007199254740991;
    public const string HashPrefix = "sha256:";

    /// <exception cref="FormatException">A float, an out-of-range integer, or a duplicate key.</exception>
    public static string Write(JsonElement value)
    {
        var text = new StringBuilder();
        Write(value, text);
        return text.ToString();
    }

    public static string Write(string json)
    {
        using var document = JsonDocument.Parse(json);
        return Write(document.RootElement);
    }

    public static string Hash(JsonElement value) => Sha256(Encoding.UTF8.GetBytes(Write(value)));

    public static string Hash(string json) => Sha256(Encoding.UTF8.GetBytes(Write(json)));

    public static string Sha256(ReadOnlySpan<byte> bytes) => HashPrefix + Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Orders strings by Unicode code point, as UTF-8 bytes do (UTF-16 ordinal order differs above U+D7FF).</summary>
    public static int CompareCodePoints(string? a, string? b)
    {
        if (a == null || b == null) return a == null ? (b == null ? 0 : -1) : 1;
        var x = a.EnumerateRunes().GetEnumerator();
        var y = b.EnumerateRunes().GetEnumerator();
        while (true)
        {
            var hasX = x.MoveNext();
            var hasY = y.MoveNext();
            if (!hasX || !hasY) return hasX ? 1 : hasY ? -1 : 0;
            var c = x.Current.Value.CompareTo(y.Current.Value);
            if (c != 0) return c;
        }
    }

    public static readonly IComparer<string> CodePointOrder = Comparer<string>.Create(CompareCodePoints);

    private static void Write(JsonElement value, StringBuilder text)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var members = value.EnumerateObject().ToList();
                members.Sort((a, b) => CompareCodePoints(a.Name, b.Name));
                for (var i = 1; i < members.Count; i++)
                {
                    if (members[i - 1].Name == members[i].Name) throw new FormatException($"duplicate key {members[i].Name}");
                }

                text.Append('{');
                for (var i = 0; i < members.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    WriteString(members[i].Name, text);
                    text.Append(':');
                    Write(members[i].Value, text);
                }

                text.Append('}');
                break;
            case JsonValueKind.Array:
                text.Append('[');
                var first = true;
                foreach (var item in value.EnumerateArray())
                {
                    if (!first) text.Append(',');
                    first = false;
                    Write(item, text);
                }

                text.Append(']');
                break;
            case JsonValueKind.String:
                WriteString(value.GetString()!, text);
                break;
            case JsonValueKind.Number:
                var raw = value.GetRawText();
                if (raw.IndexOfAny(['.', 'e', 'E']) >= 0 || !long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                    || number > MaxSafeInteger || number < -MaxSafeInteger)
                {
                    throw new FormatException($"not a canonical integer: {raw}");
                }

                text.Append(number.ToString(CultureInfo.InvariantCulture));
                break;
            case JsonValueKind.True:
                text.Append("true");
                break;
            case JsonValueKind.False:
                text.Append("false");
                break;
            case JsonValueKind.Null:
                text.Append("null");
                break;
            default:
                throw new FormatException($"not JSON: {value.ValueKind}");
        }
    }

    private static void WriteString(string value, StringBuilder text)
    {
        text.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\b': text.Append("\\b"); break;
                case '\f': text.Append("\\f"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }

        text.Append('"');
    }
}
