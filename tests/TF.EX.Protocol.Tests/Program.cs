using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MessagePack;
using TF.EX.Domain.Models.WebSocket;
using TF.EX.Protocol.Tests;

// Conformance of TF.EX's own WebSocket models with the TF.Net protocol examples
// (tfnet/protocol/examples/manifest.json, the same folder as in the matchmaking server). TF.Net does not know
// TF.EX: the tag -> class mapping and what TF.EX drops, adds or reads by tag only live here (TfExExpectations.cs).
// The serializer is TF.EX's: MessagePackSerializer with the default options, then
// ConvertToJson to send (Services/MatchmakingService.cs:271-272 and every Send*), and
// ConvertFromJson + Deserialize<T> to receive (MatchmakingService.cs:706-1122).
//
// For each client or server example whose tag has a TF.EX class:
// - TF.EX reads it (Deserialize) and writes it back (Serialize + ConvertToJson);
// - the JSON written back must equal the example, except the fields the manifest lists in
//   TfExExpectations.Dropped (TF.EX has no such member: ignored on read) and TfExExpectations.Added
//   (TF.EX always writes them).
// Examples TF.EX only dispatches on (TfExExpectations.TagOnly) must carry a tag TF.EX handles. Only the v0
// wire format is listed: protocol/proposals/ is not read here.
// Every TF.EX message class must have at least one example.
//
// Usage: TF.EX.Protocol.Tests <tfnet/protocol dir>

// The models' defaults touch TowerFall/FNA enums: their reference assemblies sit next to this
// program (copied at build, see the .csproj) but are not in deps.json, so resolve them by hand.
System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var candidate = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
    return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
};

var root = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "protocol");
var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "examples", "manifest.json")))!;
var domain = typeof(Lobby).Assembly;

// The tags MatchmakingService.HandleMessageContents dispatches on (IsServerMsg, MatchmakingService.cs:689-1135).
string[] tfexHandledTags =
[
    "KeepAlive", "SkinChunk", "Leaderboard", "PlayerProfile", "GetLobbiesResponse", "CreateLobbyResponse",
    "JoinLobbyResponse", "QuickPlayMatchFound", "QuickPlayStatus", "RankedMatchFound", "RankedConfirm",
    "RankedReady", "RankedNoContestOffered", "RankedStatus", "PrivateJoinResult", "LobbyUpdate",
    "LeaveLobbyResponse", "RematchLobby", "StartLobby", "SpectatorJoined", "ArcherSelectLobby",
    "KickedFromLobby", "Notice", "UpdateRequired", "SeriesLobby",
];

// TF.EX message classes that no server sends or expects (kept out of the coverage check, with why).
var unusedClasses = new Dictionary<string, string>
{
    ["TF.EX.Domain.Models.WebSocket.Server.ArcherSelectMessage"] =
        "tag \"ArcherSelect\" is never sent; servers send ArcherSelectLobby, which TF.EX dispatches on its tag only",
    ["TF.EX.Domain.Models.WebSocket.KeepAliveMessage"] =
        "never serialized: TF.EX echoes the server's KeepAlive frame as received (MatchmakingService.cs:696-700)",
    ["TF.EX.Domain.Models.WebSocket.Server.RematchLobbyMessage"] =
        "never deserialized: TF.EX dispatches RematchLobby on its tag only (MatchmakingService.cs:1041)",
};

var failures = new List<string>();
var covered = new HashSet<string>();
var checkedCount = 0;

foreach (var entry in manifest["examples"]!.AsArray())
{
    var file = entry!["file"]!.GetValue<string>();
    var text = File.ReadAllText(Path.Combine(root, "examples", file));
    var compact = JsonNode.Parse(text)!.ToJsonString();
    var tag = Tag(compact);

    try
    {
        if (TfExExpectations.TagOnly.Contains(file))
        {
            Check(tfexHandledTags.Any(t => IsServerMsg(compact, t)), $"{file}: TF.EX does not dispatch on {tag}");
            checkedCount++;
        }

        Check(entry["version"]?.GetValue<string>() == "v0", $"{file}: protocol/examples holds v0 (the wire format TF.EX speaks) only");

        var direction = entry["direction"]!.GetValue<string>();
        if (!TfExExpectations.ClassByTag.TryGetValue((direction, tag), out var className))
        {
            continue;
        }

        var type = domain.GetType("TF.EX.Domain.Models.WebSocket." + className)
            ?? throw new Exception($"no TF.EX class {className}");
        covered.Add(type.FullName!);

        // TF.EX's receive path, then its send path.
        var read = MessagePackSerializer.Deserialize(type, MessagePackSerializer.ConvertFromJson(compact));
        var written = MessagePackSerializer.ConvertToJson(MessagePackSerializer.Serialize(type, read));

        var expected = JsonNode.Parse(compact)!;
        var actual = JsonNode.Parse(written)!;
        foreach (var path in TfExExpectations.DroppedFrom(file)) Remove(expected, path.Split('.'));
        foreach (var path in TfExExpectations.AddedTo(file)) Remove(actual, path.Split('.'));

        var diff = Diff(expected, actual, tag);
        Check(diff == null, $"{file} through {className}: {diff}\n    TF.EX wrote: {Shorten(written)}");
        checkedCount++;
    }
    catch (Exception e)
    {
        failures.Add($"{file}: {e.GetType().Name}: {e.Message} / {e.InnerException?.GetType().Name}: {e.InnerException?.Message}");
    }
}

var messageClasses = domain.GetTypes()
    .Where(t => t.Namespace?.StartsWith("TF.EX.Domain.Models.WebSocket") == true
        && t.Name.EndsWith("Message") && t.GetCustomAttribute<DataContractAttribute>() != null)
    .Select(t => t.FullName!)
    .ToList();

var listed = manifest["examples"]!.AsArray().Select(e => e!["file"]!.GetValue<string>()).ToHashSet();
foreach (var file in TfExExpectations.Dropped.Keys.Concat(TfExExpectations.Added.Keys).Concat(TfExExpectations.TagOnly).Where(f => !listed.Contains(f)))
{
    failures.Add($"TfExExpectations names an example that is not in the manifest: {file}");
}

foreach (var name in TfExExpectations.ClassByTag.Values.Select(c => "TF.EX.Domain.Models.WebSocket." + c).Where(n => !messageClasses.Contains(n)).Distinct())
{
    failures.Add($"ClassByTag names a class that is not a TF.EX message class: {name}");
}

foreach (var name in messageClasses.Where(n => !covered.Contains(n) && !unusedClasses.ContainsKey(n)))
{
    failures.Add($"TF.EX message class without an example: {name}");
}

foreach (var failure in failures)
{
    Console.WriteLine("FAIL " + failure);
}

Console.WriteLine($"{checkedCount} checks, {covered.Count}/{messageClasses.Count} TF.EX message classes covered " +
    $"({unusedClasses.Count} unused), {failures.Count} failures");
return failures.Count == 0 ? 0 : 1;

void Check(bool ok, string message)
{
    if (!ok) failures.Add(message);
}

// MatchmakingService.IsServerMsg: the frame must start exactly with {"Tag" (compact JSON).
static bool IsServerMsg(string message, string tag) => message.StartsWith($"{{\"{tag}\"", StringComparison.Ordinal);

static string Tag(string compact) => JsonNode.Parse(compact) is JsonObject o && o.Count == 1 ? o.First().Key : "";

// Removes the member at path ("a.b[].c": every element of the array b).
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
                if (!oa.ContainsKey(key)) return $"{at}.{key}: added by TF.EX ({Show(ob[key])})";
                if (!ob.ContainsKey(key)) return $"{at}.{key}: dropped by TF.EX";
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
            var ea = va.GetValue<JsonElement>();
            var eb = vb.GetValue<JsonElement>();
            if (ea.ValueKind == JsonValueKind.Number && eb.ValueKind == JsonValueKind.Number)
                return ea.GetDouble() == eb.GetDouble() ? null : $"{at}: {ea} vs {eb}";
            return ea.ToString() == eb.ToString() && ea.ValueKind == eb.ValueKind ? null : $"{at}: {Show(a)} vs {Show(b)}";
        default:
            return $"{at}: {Show(a)} vs {Show(b)}";
    }
}

static string Show(JsonNode? node) => node?.ToJsonString() ?? "null";

static string Shorten(string text) => text.Length <= 400 ? text : text[..400] + "…";
