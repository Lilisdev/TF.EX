using System.Text.Json;
using System.Text.Json.Nodes;
using MessagePack;
using TF.Net.Json;
using TF.EX.Net;
using TF.EX.Protocol.Tests;
using ExClient = TF.EX.Domain.Models.WebSocket.Client;
using ExServer = TF.EX.Domain.Models.WebSocket.Server;
using V0 = TF.Net.Messages.V0;

// Round trip of every v0 example that carries TF.EX's Lobby / Player / GameData / CustomMod / MatchEnded
// models, between TF.EX's unchanged classes (read and written with TF.EX's serializer: MessagePack default
// options + ConvertFromJson/ConvertToJson, as MatchmakingService does) and TF.Net's v0 records:
//   1. TF.EX reads the example; TfExV0.ToNet; TF.Net writes it: the JSON equals the example, except
//      TfExExpectations.Dropped (TF.EX has no such member) and .Added (TF.EX's defaults), shared with
//      tests/TF.EX.Protocol.Tests.
//   2. TF.Net reads the example; TfExV0.ToTfEx; TF.EX writes it: the JSON equals what TF.EX writes after
//      reading the example itself (the adapter changes nothing TF.EX would send).
// Usage: TF.EX.Net.Tests <tfnet/protocol dir>

System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var candidate = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
    return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
};

var root = args.Length > 0 ? args[0] : "protocol";
var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "examples", "manifest.json")))!;

// Keyed by the example's direction and tag; the TF.EX class is the route's message type.
var routes = new Dictionary<(string Direction, string Tag), Route>
{
    [("client", "CreateLobby")] = Route.Of<ExClient.CreateLobbyMessage, V0.CreateLobby>(
        m => TfExV0.ToNet(m.CreateLobby), r => new() { CreateLobby = TfExV0.ToTfEx(r) }),
    [("client", "UpdatePlayer")] = Route.Of<ExClient.UpdatePlayerMessage, V0.UpdatePlayer>(
        m => TfExV0.ToNet(m.UpdatePlayer), r => new() { UpdatePlayer = TfExV0.ToTfEx(r) }),
    [("client", "UpdateLobbySettings")] = Route.Of<ExClient.UpdateLobbySettingsMessage, V0.UpdateLobbySettings>(
        m => TfExV0.ToNet(m.UpdateLobbySettings), r => new() { UpdateLobbySettings = TfExV0.ToTfEx(r) }),
    [("client", "MatchEnded")] = Route.Of<ExClient.MatchEndedMessage, V0.MatchEnded>(
        m => TfExV0.ToNet(m.MatchEnded), r => new() { MatchEnded = TfExV0.ToTfEx(r) }),
    [("server", "GetLobbiesResponse")] = Route.Of<ExServer.GetLobbiesResponseMessage, V0.GetLobbiesResponse>(
        m => TfExV0.ToNet(m.GetLobbiesResponse), r => new() { GetLobbiesResponse = TfExV0.ToTfEx(r) }),
    [("server", "CreateLobbyResponse")] = Route.Of<ExServer.CreateLobbyResponseMessage, V0.LobbyResult>(
        m => TfExV0.ToNet(m.CreateLobbyResponse), r => new() { CreateLobbyResponse = TfExV0.ToTfExCreateLobbyResponse(r) }),
    [("server", "JoinLobbyResponse")] = Route.Of<ExServer.JoinLobbyResponseMessage, V0.JoinResult>(
        m => TfExV0.ToNet(m.JoinLobbyResponse), r => new() { JoinLobbyResponse = TfExV0.ToTfExJoinLobbyResponse(r) }),
    [("server", "PrivateJoinResult")] = Route.Of<ExServer.PrivateJoinResultMessage, V0.JoinResult>(
        m => TfExV0.ToNet(m.PrivateJoinResult), r => new() { PrivateJoinResult = TfExV0.ToTfExPrivateJoinResult(r) }),
    [("server", "LobbyUpdate")] = Route.Of<ExServer.LobbyUpdateMessage, V0.LobbyUpdate>(
        m => TfExV0.ToNet(m.LobbyUpdate), r => new() { LobbyUpdate = TfExV0.ToTfEx(r) }),
    [("server", "QuickPlayMatchFound")] = Route.Of<ExServer.QuickPlayMatchFoundMessage, V0.MatchFound>(
        m => TfExV0.ToNet(m.QuickPlayMatchFound), r => new() { QuickPlayMatchFound = TfExV0.ToTfExQuickPlayMatchFound(r) }),
    [("server", "RankedMatchFound")] = Route.Of<ExServer.RankedMatchFoundMessage, V0.MatchFound>(
        m => TfExV0.ToNet(m.RankedMatchFound), r => new() { RankedMatchFound = TfExV0.ToTfExRankedMatchFound(r) }),
};

var failures = new List<string>();
var passed = 0;
var used = new HashSet<(string Direction, string Tag)>();

foreach (var entry in manifest["examples"]!.AsArray())
{
    var file = entry!["file"]!.GetValue<string>();
    var direction = entry["direction"]!.GetValue<string>();
    if (direction is not ("client" or "server")) continue;
    var text = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "examples", file)))!.ToJsonString();
    var (tag, body) = TfNetJson.ReadFrame(text);
    if (!routes.TryGetValue((direction, tag), out var route)) continue;
    used.Add((direction, tag));

    try
    {
        // 1. TF.EX → TF.Net.
        var viaNet = JsonNode.Parse(route.TfExToNetJson(tag, text));
        var expected = JsonNode.Parse(text);
        foreach (var path in TfExExpectations.DroppedFrom(file)) Remove(expected, path.Split('.'));
        foreach (var path in TfExExpectations.AddedTo(file)) Remove(viaNet, path.Split('.'));
        foreach (var path in TfExExpectations.DroppedFrom(file)) Remove(viaNet, path.Split('.'));
        Check(Diff(expected, viaNet, tag), $"{file}: TF.EX -> TF.Net");

        // 2. TF.Net → TF.EX, against TF.EX reading the example itself.
        var tfexDirect = JsonNode.Parse(route.TfExWritesBack(text));
        var tfexViaNet = JsonNode.Parse(route.NetToTfExJson(body));
        Check(Diff(tfexDirect, tfexViaNet, tag), $"{file}: TF.Net -> TF.EX");
    }
    catch (Exception e)
    {
        failures.Add($"{file}: {e.GetType().Name}: {e.Message}");
    }
}

foreach (var missing in routes.Keys.Where(k => !used.Contains(k))) failures.Add($"no example for {missing}");

foreach (var failure in failures) Console.WriteLine("FAIL " + failure);
Console.WriteLine($"{passed} round trips passed over {used.Count} TF.EX message classes, {failures.Count} failures");
return failures.Count == 0 ? 0 : 1;

void Check(string? diff, string what)
{
    if (diff == null) passed++;
    else failures.Add($"{what}: {diff}");
}

static void Remove(JsonNode? node, string[] path)
{
    if (node == null || path.Length == 0) return;
    var head = path[0];
    var each = head.EndsWith("[]");
    var key = each ? head[..^2] : head;
    if (node is not JsonObject obj || !obj.ContainsKey(key)) return;
    if (path.Length == 1 && !each)
    {
        obj.Remove(key);
        return;
    }

    if (each && obj[key] is JsonArray items)
    {
        foreach (var item in items) Remove(item, path[1..]);
    }
    else
    {
        Remove(obj[key], path[1..]);
    }
}

static string? Diff(JsonNode? a, JsonNode? b, string at)
{
    if (a == null || b == null) return a == null && b == null ? null : $"{at}: {Show(a)} vs {Show(b)}";
    switch (a)
    {
        case JsonObject oa when b is JsonObject ob:
            foreach (var key in oa.Select(p => p.Key).Union(ob.Select(p => p.Key)))
            {
                if (!oa.ContainsKey(key)) return $"{at}.{key}: added ({Show(ob[key])})";
                if (!ob.ContainsKey(key)) return $"{at}.{key}: dropped";
                var d = Diff(oa[key], ob[key], $"{at}.{key}");
                if (d != null) return d;
            }

            return null;
        case JsonArray xa when b is JsonArray xb:
            if (xa.Count != xb.Count) return $"{at}: {xa.Count} items vs {xb.Count}";
            for (var i = 0; i < xa.Count; i++)
            {
                var d = Diff(xa[i], xb[i], $"{at}[{i}]");
                if (d != null) return d;
            }

            return null;
        case JsonValue va when b is JsonValue vb:
            var ea = JsonSerializer.SerializeToElement(va);
            var eb = JsonSerializer.SerializeToElement(vb);
            if (ea.ValueKind == JsonValueKind.Number && eb.ValueKind == JsonValueKind.Number)
                return ea.GetDouble() == eb.GetDouble() ? null : $"{at}: {ea} vs {eb}";
            return ea.ToString() == eb.ToString() && ea.ValueKind == eb.ValueKind ? null : $"{at}: {Show(a)} vs {Show(b)}";
        default:
            return $"{at}: {Show(a)} vs {Show(b)}";
    }
}

static string Show(JsonNode? node) => node?.ToJsonString() ?? "null";

/// <summary>One TF.EX message class and the TF.Net body record it maps to.</summary>
sealed class Route
{
    public required Func<string, string, string> TfExToNetJson { get; init; }
    public required Func<string, string> TfExWritesBack { get; init; }
    public required Func<JsonElement, string> NetToTfExJson { get; init; }

    public static Route Of<TMessage, TBody>(Func<TMessage, TBody> toNet, Func<TBody, TMessage> toTfEx) => new()
    {
        TfExToNetJson = (tag, json) => TfNetJson.WriteFrame(tag, toNet(TfExRead<TMessage>(json))),
        TfExWritesBack = json => TfExWrite(TfExRead<TMessage>(json)),
        NetToTfExJson = body => TfExWrite(toTfEx(TfNetJson.ReadBody<TBody>(body))),
    };

    // TF.EX's receive and send paths (MatchmakingService: ConvertFromJson + Deserialize; Serialize + ConvertToJson).
    private static T TfExRead<T>(string json) => MessagePackSerializer.Deserialize<T>(MessagePackSerializer.ConvertFromJson(json));

    private static string TfExWrite<T>(T message) => MessagePackSerializer.ConvertToJson(MessagePackSerializer.Serialize(message));
}
