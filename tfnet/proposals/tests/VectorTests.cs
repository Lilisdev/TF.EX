using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TF.Net.Agreement;
using TF.Net.Api;
using TF.Net.Desync;
using TF.Net.Json;
using TF.Net.State;

namespace TF.Net.Tests;

/// <summary>protocol/vectors/*.json (written by protocol/conformance/generate_vectors.py) through TF.Net's definitions.</summary>
public static class VectorTests
{
    public static void Run(Check check, string protocolDir)
    {
        var dir = Path.Combine(protocolDir, "vectors");
        JsonNode Load(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(dir, name)))!;

        check.Run("canonical-json", () => CanonicalJsonVectors(check, Load("canonical-json.json")));
        check.Run("netconfig", () => NetConfigVectors(check, Load("netconfig.json")));
        check.Run("state-schema", () => StateSchemaVectors(check, Load("state-schema.json")));
        check.Run("dll-set", () => DllSetVectors(check, Load("dll-set.json")));
        check.Run("agreement", () => AgreementVectors(check, Load("agreement.json")));
        check.Run("digest", () => DigestVectors(check, Load("digest.json")));
        check.Run("desync", () => DesyncVectors(check, Load("desync.json")));
    }

    private static JsonElement Element(JsonNode? node) => JsonSerializer.SerializeToElement(node, TfNetJsonContext.Default.JsonNode);

    private static void CanonicalJsonVectors(Check check, JsonNode vectors)
    {
        foreach (var item in vectors["cases"]!.AsArray())
        {
            var input = Element(item!["input"]);
            check.Equal(item["canonical"]!.GetValue<string>(), CanonicalJson.Write(input), "canonical");
            check.Equal(item["sha256"]!.GetValue<string>(), CanonicalJson.Hash(input), "canonical sha256");
        }

        foreach (var text in vectors["rejected"]!.AsArray())
        {
            var json = text!.GetValue<string>();
            var refused = false;
            try
            {
                CanonicalJson.Write(json);
            }
            catch (FormatException)
            {
                refused = true;
            }

            check.That(refused, $"canonical JSON accepted {json}");
        }
    }

    private static void NetConfigVectors(Check check, JsonNode vectors)
    {
        foreach (var item in vectors["cases"]!.AsArray())
        {
            var net = TfNetJson.Read<NetConfig>(item!["net"]!.ToJsonString());
            check.Equal(item["canonical"]!.GetValue<string>(), CanonicalJson.Write(TfNetJson.ToElement(net)), "NetConfig canonical (typed)");
            check.Equal(item["hash"]!.GetValue<string>(), AgreementHash.NetConfig(net), "NetConfig hash");
            check.Equal(net.InputDelayMs, NetConfig.InputDelayMsOf(net.InputDelayFrames, net.GameFps), "input_delay_ms rule");
        }
    }

    private static StateField Field(JsonNode node) => TfNetJson.Read<StateFieldJson>(node.ToJsonString()).ToField();

    private static void StateSchemaVectors(Check check, JsonNode vectors)
    {
        var refs = new List<StateExtensionRef>();
        foreach (var item in vectors["extensions"]!.AsArray())
        {
            var declaration = item!["declaration"]!;
            var id = declaration["id"]!.GetValue<string>();
            var slash = id.IndexOf('/');
            var fields = declaration["fields"] is JsonArray list ? list.Select(f => Field(f!)).ToList() : null;
            var extension = new StateExtension(id[(slash + 1)..], declaration["version"]!.GetValue<int>(), fields);

            var mine = StateSchemaHash.Declaration(id[..slash], extension);
            check.Equal(item["canonical"]!.GetValue<string>(), CanonicalJson.Write(Element(mine)), $"{id} declaration");
            var entry = StateSchemaHash.Extension(id[..slash], extension);
            check.Equal(item["entry"]!["hash"]!.GetValue<string>(), entry.Hash, $"{id} extension hash");
            check.Equal(item["entry"]!["version"]!.GetValue<int>(), entry.Version, $"{id} version");
            refs.Add(entry);
        }

        foreach (var item in vectors["schemas"]!.AsArray())
        {
            var extensions = TfNetJson.Read<List<StateExtensionRef>>(item!["extensions"]!.ToJsonString());
            check.Equal(item["hash"]!.GetValue<string>(), StateSchemaHash.Compute(item["base"]!.GetValue<string>(), extensions), "schema hash");
        }

        foreach (var item in vectors["mod_schema_ext"]!.AsArray())
        {
            var extensions = TfNetJson.Read<List<StateExtensionRef>>(item!["extensions"]!.ToJsonString());
            check.Equal(item["schema_ext"]?.GetValue<string>(), StateSchemaHash.ModExtensions(extensions), "mod schema_ext");
        }

        foreach (var item in vectors["settings"]!.AsArray())
        {
            var settings = item!["settings"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
            check.Equal(item["hash"]!.GetValue<string>(), AgreementHash.Settings(settings), "settings hash");
        }

        // The declaration API builds the same entries as the vectors.
        var registry = new NetModRegistry();
        var brain = vectors["extensions"]![0]!["declaration"]!;
        registry.Declare(new NetModDeclaration
        {
            Id = "Lili.ExampleBot", Version = "1.0.0", Kind = NetModKind.Gameplay,
            StateExtensions = [new("brain", 1, brain["fields"]!.AsArray().Select(f => Field(f!)).ToList())],
        });
        registry.Declare(new NetModDeclaration { Id = "Some.Skins", Version = "2.0.0", Kind = NetModKind.Cosmetic });
        var fromApi = StateSchemaHash.Extensions(registry.Declared);
        check.Equal(1, fromApi.Count, "only Gameplay declarations add extensions");
        check.Equal(refs[0].Hash, fromApi[0].Hash, "extension from NetModRegistry");
    }

    private static void DllSetVectors(Check check, JsonNode vectors)
    {
        foreach (var item in vectors["cases"]!.AsArray())
        {
            var entries = TfNetJson.Read<List<DllEntry>>(item!["entries"]!.ToJsonString());
            var expectedLines = item["lines"]!.AsArray().Select(l => l!.GetValue<string>()).ToList();
            check.That(expectedLines.SequenceEqual(DllSet.Lines(entries)), "DLL lines");
            var set = DllSet.Compute(entries);
            check.Equal(item["set"]!.GetValue<string>(), set.Set, "DLL set hash");
            check.Equal(item["count"]!.GetValue<int>(), set.Count, "DLL count");
        }
    }

    private static void AgreementVectors(Check check, JsonNode vectors)
    {
        foreach (var item in vectors["cases"]!.AsArray())
        {
            var raw = Element(item!["agreement"]);
            check.Equal(item["canonical"]!.GetValue<string>(), AgreementHash.Canonical(raw), "agreement canonical (raw)");
            check.Equal(item["hash"]!.GetValue<string>(), AgreementHash.Compute(raw), "agreement hash (raw)");

            var typed = TfNetJson.Read<SessionAgreement>(raw.GetRawText());
            check.Equal(item["hash"]!.GetValue<string>(), AgreementHash.Compute(typed), "agreement hash (typed)");
            var parts = TfNetJson.ToElement(AgreementHash.Parts(typed));
            var diff = Check.Diff(item["parts"], JsonNode.Parse(parts.GetRawText()), "parts");
            check.That(diff == null, $"agreement parts: {diff}");
        }
    }

    private static void DigestVectors(Check check, JsonNode vectors)
    {
        foreach (var item in vectors["xxhash64"]!.AsArray())
        {
            var data = Convert.FromHexString(item!["input"]!.GetValue<string>());
            check.Equal(item["digest"]!.GetValue<string>(), XxHash64.ToHex(XxHash64.Hash(data)), $"xxHash64 of {data.Length} bytes");
        }

        foreach (var item in vectors["full"]!.AsArray())
        {
            var data = Convert.FromHexString(item!["bytes"]!.GetValue<string>());
            check.Equal(item["digest"]!.GetValue<string>(), XxHash64.ToHex(XxHash64.Hash(data)), "full digest");
        }

        var schema = TfNetJson.Read<StateSchema>(vectors["schema"]!.ToJsonString());
        foreach (var item in vectors["light"]!.AsArray())
        {
            var writer = new DigestWriter();
            SampleStateEncoder.Write(schema, schema.Root, item!["state"]!, writer);
            var name = item["name"]!.GetValue<string>();
            check.Equal(item["encoded"]!.GetValue<string>(), Convert.ToHexStringLower(writer.Written), $"light encoding {name}");
            check.Equal(item["digest"]!.GetValue<string>(), XxHash64.ToHex(writer.Digest()), $"light digest {name}");
        }
    }

    private static void DesyncVectors(Check check, JsonNode vectors)
    {
        foreach (var scenario in vectors["scenarios"]!.AsArray())
        {
            var name = scenario!["name"]!.GetValue<string>();
            var config = scenario["config"]!;
            var machine = new DesyncStateMachine(new DesyncConfig(config["policy"]!.GetValue<string>(),
                config["input_delay_frames"]!.GetValue<int>(), config["authority_seat"]!.GetValue<int>()));
            var index = 0;
            foreach (var step in scenario["steps"]!.AsArray())
            {
                var at = $"{name}[{index++}]";
                var e = step!["event"]!;
                var atMs = e["at_ms"]!.GetValue<long>();
                DesyncEvent desyncEvent = e["type"]!.GetValue<string>() switch
                {
                    "digests" => new DigestsCompared(atMs, e["frame"]!.GetValue<int>(),
                        e["digests"]!.AsObject().ToDictionary(p => int.Parse(p.Key), p => p.Value!.GetValue<string>())),
                    "resync_loaded" => new ResyncLoaded(atMs, e["matches"]!.GetValue<bool>()),
                    "tick" => new Tick(atMs),
                    var other => throw new FormatException(other),
                };
                var actions = new JsonArray(machine.Handle(desyncEvent).Select(ActionJson).ToArray());
                var diff = Check.Diff(step["actions"], actions, "actions");
                check.That(diff == null, $"{at}: {diff}");
                check.Equal(step["state"]!.GetValue<string>(), StateName(machine.State), $"{at} state");
                check.That(step["desynced_seats"]!.AsArray().Select(s => s!.GetValue<int>()).SequenceEqual(machine.DesyncedSeats), $"{at} desynced seats");
                check.Equal(step["last_agreed_frame"]?.GetValue<int>(), machine.LastAgreedFrame, $"{at} last agreed frame");
            }
        }
    }

    private static string StateName(DesyncState state) => state switch
    {
        DesyncState.InSync => "in_sync",
        DesyncState.Suspected => "suspected",
        DesyncState.Confirmed => "confirmed",
        DesyncState.Resyncing => "resyncing",
        DesyncState.Aborted => "aborted",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static JsonNode ActionJson(DesyncAction action) => action switch
    {
        SendNotice n => new JsonObject { ["type"] = "notice", ["frame"] = n.Frame },
        SendReport { ResyncMs: { } ms } r => new JsonObject { ["type"] = "report", ["phase"] = r.Phase, ["frame"] = r.Frame, ["resync_ms"] = ms },
        SendReport r => new JsonObject { ["type"] = "report", ["phase"] = r.Phase, ["frame"] = r.Frame },
        StartResync s => new JsonObject { ["type"] = "resync", ["frame"] = s.Frame, ["authority_seat"] = s.AuthoritySeat },
        AbortMatch a => new JsonObject { ["type"] = "abort", ["reason"] = a.Reason, ["frame"] = a.Frame },
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}

/// <summary>
/// Test-only encoder of the sample state (a JSON stand-in for live game objects) with the schema's field order
/// and DigestWriter. In the game, TF.State writes live fields the same way; TF.Net ships no such encoder.
/// </summary>
public static class SampleStateEncoder
{
    public static void Write(StateSchema schema, string structName, JsonNode value, DigestWriter writer)
    {
        foreach (var field in schema.Struct(structName).Fields.Where(f => f.Role == "gameplay"))
        {
            WriteValue(schema, field.Type, field.Of, value[field.Name], writer);
        }
    }

    private static void WriteValue(StateSchema schema, string type, string? of, JsonNode? value, DigestWriter writer)
    {
        switch (type)
        {
            case "bool": writer.Bool(value!.GetValue<bool>()); break;
            case "int32": writer.Int32(value!.GetValue<int>()); break;
            case "uint32": writer.UInt32(value!.GetValue<uint>()); break;
            case "int64": writer.Int64(value!.GetValue<long>()); break;
            case "uint64": writer.UInt64(value!.GetValue<ulong>()); break;
            case "float": writer.Float(value!.GetValue<float>()); break;
            case "double": writer.Double(value!.GetValue<double>()); break;
            case "string": writer.String(value?.GetValue<string>()); break;
            case "bytes":
                if (value == null) writer.NullBytes();
                else writer.Bytes(Convert.FromHexString(value.GetValue<string>()));
                break;
            case "vector2": writer.Vector2(value![0]!.GetValue<float>(), value[1]!.GetValue<float>()); break;
            case "list":
                if (value == null)
                {
                    writer.NullList();
                    break;
                }

                var items = value.AsArray();
                writer.ListCount(items.Count);
                foreach (var item in items) WriteValue(schema, StateNames.IsPrimitive(of!) ? of! : "struct", of, item, writer);
                break;
            case "struct":
                writer.Present(value != null);
                if (value != null) Write(schema, of!, value, writer);
                break;
            default:
                throw new FormatException($"unknown type {type}");
        }
    }
}
