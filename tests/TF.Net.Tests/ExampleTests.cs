using System.Text.Json.Nodes;
using TF.Net.Json;
using V0 = TF.Net.Messages.V0;

namespace TF.Net.Tests;

/// <summary>
/// Every v0 example of protocol/examples whose body TF.Net types: read into the TF.Net record and written back,
/// the JSON must equal the example (TF.Net v0 is exactly TF.EX's wire format).
/// </summary>
public static class ExampleTests
{
    private static readonly Dictionary<string, Func<string, string, string>> RoundTrips = new()
    {
        [V0.Tags.CreateLobby] = (tag, body) => Through<V0.CreateLobby>(tag, body),
        [V0.Tags.UpdatePlayer] = (tag, body) => Through<V0.UpdatePlayer>(tag, body),
        [V0.Tags.UpdateLobbySettings] = (tag, body) => Through<V0.UpdateLobbySettings>(tag, body),
        [V0.Tags.MatchEnded] = (tag, body) => Through<V0.MatchEnded>(tag, body),
        [V0.Tags.GetLobbiesResponse] = (tag, body) => Through<V0.GetLobbiesResponse>(tag, body),
        [V0.Tags.CreateLobbyResponse] = (tag, body) => Through<V0.LobbyResult>(tag, body),
        [V0.Tags.JoinLobbyResponse] = (tag, body) => Through<V0.JoinResult>(tag, body),
        [V0.Tags.PrivateJoinResult] = (tag, body) => Through<V0.JoinResult>(tag, body),
        [V0.Tags.LobbyUpdate] = (tag, body) => Through<V0.LobbyUpdate>(tag, body),
        [V0.Tags.QuickPlayMatchFound] = (tag, body) => Through<V0.MatchFound>(tag, body),
        [V0.Tags.RankedMatchFound] = (tag, body) => Through<V0.MatchFound>(tag, body),
    };

    private static string Through<T>(string tag, string body) => TfNetJson.WriteFrame(tag, TfNetJson.Read<T>(body));

    public static void Run(Check check, string protocolDir)
    {
        var examples = Path.Combine(protocolDir, "examples");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(examples, "manifest.json")))!;
        var covered = new HashSet<string>();
        foreach (var entry in manifest["examples"]!.AsArray())
        {
            var file = entry!["file"]!.GetValue<string>();
            var direction = entry["direction"]!.GetValue<string>();
            check.That(entry["version"]?.GetValue<string>() == "v0", $"{file}: protocol/examples holds v0 (TF.EX's wire format) only");
            if (direction is not ("client" or "server")) continue;
            var text = File.ReadAllText(Path.Combine(examples, file));
            var (tag, body) = TfNetJson.ReadFrame(text);
            if (!RoundTrips.TryGetValue(tag, out var through)) continue;

            check.Run(file, () =>
            {
                covered.Add(tag);
                var written = through(tag, body.GetRawText());
                // TF.Net writes v0 exactly as TF.EX does, so it may add the members TF.EX adds (null defaults).
                var actual = JsonNode.Parse(written);
                foreach (var path in entry["tfex_added"]?.AsArray().Select(n => n!.GetValue<string>()) ?? []) Check.Remove(actual, path.Split('.'));
                var diff = Check.Diff(JsonNode.Parse(text), actual, tag);
                check.That(diff == null, $"{file} through TF.Net: {diff}");
            });
        }

        foreach (var tag in RoundTrips.Keys.Where(t => !covered.Contains(t)))
        {
            check.That(false, $"TF.Net message without an example: {tag}");
        }
    }
}
