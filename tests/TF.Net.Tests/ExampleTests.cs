using System.Text.Json.Nodes;
using TF.Net.Agreement;
using TF.Net.Json;
using V0 = TF.Net.Messages.V0;
using V1 = TF.Net.Messages.V1;
using Tfn = TF.Net.Messages.Tfn;

namespace TF.Net.Tests;

/// <summary>
/// Every example of protocol/examples whose body TF.Net types: read into the TF.Net record and written back,
/// the JSON must equal the example (TF.Net v0 is exactly the wire format). Agreement examples must carry hashes
/// that match TF.Net's rules.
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
        [V1.Tags.Hello] = (tag, body) => Through<V1.Hello>(tag, body),
        [V1.Tags.HelloAck] = (tag, body) => Through<V1.HelloAck>(tag, body),
        [V1.Tags.AgreementDetail] = (tag, body) => Through<V1.AgreementDetail>(tag, body),
        [V1.Tags.AgreementMismatch] = (tag, body) => Through<V1.AgreementMismatch>(tag, body),
        [V1.Tags.DesyncReport] = (tag, body) => Through<V1.DesyncReport>(tag, body),
        [V1.Tags.DesyncVerdict] = (tag, body) => Through<V1.DesyncVerdict>(tag, body),
        [V1.Tags.MatchAborted] = (tag, body) => Through<V1.MatchAborted>(tag, body),
        [V1.Tags.Tfn] = (tag, body) => Through<Tfn.TfnEnvelope>(tag, body),
    };

    // Tags whose body depends on the direction.
    private static string Through(string tag, string direction, string body) => (tag, direction) switch
    {
        (V1.Tags.PeerControl, "client") => Through<V1.PeerControlToSeat>(tag, body),
        (V1.Tags.PeerControl, "server") => Through<V1.PeerControlFromSeat>(tag, body),
        (V1.Tags.StartLobby, _) => Through<V1.StartLobby>(tag, body),
        _ => RoundTrips[tag](tag, body),
    };

    private static string Through<T>(string tag, string body) => TfNetJson.WriteFrame(tag, TfNetJson.Read<T>(body));

    private static readonly Dictionary<string, Func<string, string>> TfnPayloads = new()
    {
        ["Agreement"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.AgreementOffer>(p)),
        ["AgreementRefuse"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.AgreementRefuse>(p)),
        ["StateDigest"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.StateDigest>(p)),
        ["DesyncNotice"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.DesyncNotice>(p)),
        ["ResyncPropose"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.ResyncPropose>(p)),
        ["ResyncHold"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.ResyncHold>(p)),
        ["StateChunk"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.StateChunk>(p)),
        ["StateLoaded"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.StateLoaded>(p)),
        ["Resume"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.Resume>(p)),
        ["Abort"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.Abort>(p)),
        ["Leaving"] = p => TfNetJson.Write(TfNetJson.Read<Tfn.Leaving>(p)),
    };

    public static void Run(Check check, string protocolDir)
    {
        var examples = Path.Combine(protocolDir, "examples");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(examples, "manifest.json")))!;
        var covered = new HashSet<string>();
        foreach (var entry in manifest["examples"]!.AsArray())
        {
            var file = entry!["file"]!.GetValue<string>();
            var direction = entry["direction"]!.GetValue<string>();
            if (direction is not ("client" or "server" or "peer")) continue;
            var text = File.ReadAllText(Path.Combine(examples, file));
            var (tag, body) = TfNetJson.ReadFrame(text);
            var typed = RoundTrips.ContainsKey(tag) || tag is V1.Tags.PeerControl || (tag == V1.Tags.StartLobby && body.ValueKind == System.Text.Json.JsonValueKind.Object);
            if (!typed) continue;

            check.Run(file, () =>
            {
                covered.Add(tag);
                var written = Through(tag, direction, body.GetRawText());
                // TF.Net writes v0 exactly as TF.EX does, so it may add the members TF.EX adds (null defaults).
                var actual = JsonNode.Parse(written);
                foreach (var path in entry["tfex_added"]?.AsArray().Select(n => n!.GetValue<string>()) ?? []) Check.Remove(actual, path.Split('.'));
                var diff = Check.Diff(JsonNode.Parse(text), actual, tag);
                check.That(diff == null, $"{file} through TF.Net: {diff}");

                if (tag == V1.Tags.Tfn)
                {
                    var envelope = TfNetJson.Read<Tfn.TfnEnvelope>(body.GetRawText());
                    var payload = TfnPayloads[envelope.Type](envelope.Payload.GetRawText());
                    var payloadDiff = Check.Diff(JsonNode.Parse(envelope.Payload.GetRawText()), JsonNode.Parse(payload), envelope.Type);
                    check.That(payloadDiff == null, $"{file} payload: {payloadDiff}");
                    check.That(Enum.TryParse<Tfn.TfnType>(envelope.Type, out _), $"{file}: unknown TFN type {envelope.Type}");
                }
            });
        }

        foreach (var tag in RoundTrips.Keys.Where(t => !covered.Contains(t)))
        {
            check.That(false, $"TF.Net message without an example: {tag}");
        }

        check.Run("agreement examples", () => AgreementExamples(check, examples));
    }

    /// <summary>The v1 agreement examples carry real hashes (protocol/vectors/agreement.json, case 0).</summary>
    private static void AgreementExamples(Check check, string examples)
    {
        var start = TfNetJson.Read<V1.StartLobby>(TfNetJson.ReadFrame(File.ReadAllText(Path.Combine(examples, "v1/server/StartLobby-agreement.json"))).Body.GetRawText());
        var agreement = start.Agreement!;
        check.Equal(agreement.Hash, AgreementHash.Compute(agreement), "StartLobby agreement hash");
        check.Equal(agreement.StateSchema.Hash, State.StateSchemaHash.Compute(agreement.StateSchema.Base, agreement.StateSchema.Extensions), "StartLobby schema hash");

        var peer = TfNetJson.Read<Tfn.TfnEnvelope>(TfNetJson.ReadFrame(File.ReadAllText(Path.Combine(examples, "v1/peer/Agreement.json"))).Body.GetRawText());
        var offer = TfNetJson.Read<Tfn.AgreementOffer>(peer.Payload.GetRawText());
        check.Equal(agreement.Hash, offer.Hash, "TFN Agreement hash");
        check.Equal(AgreementHash.Parts(agreement), offer.Parts, "TFN Agreement parts");

        var update = TfNetJson.Read<V0.UpdatePlayer>(TfNetJson.ReadFrame(File.ReadAllText(Path.Combine(examples, "v1/client/UpdatePlayer-agreement.json"))).Body.GetRawText());
        var carried = update.Player.Agreement!;
        check.Equal(agreement.Hash, carried.Hash, "Player.Agreement.Hash");
        check.Equal(agreement.StateSchema.Hash, carried.StateSchema, "Player.Agreement.StateSchema");
        check.Equal(agreement.Dlls.Set, carried.Dlls, "Player.Agreement.Dlls");
        check.That(carried.StateMods.Select(m => (m.Id, m.Version, m.SchemaExt, m.Settings))
            .SequenceEqual(agreement.Mods.OrderBy(m => m.Id, CanonicalJson.CodePointOrder).Select(m => (m.Id, m.Version, m.SchemaExt, m.Settings))),
            "Player.Agreement.StateMods");
    }
}
