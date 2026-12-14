using System.Text.Json;
using System.Text.Json.Serialization;
using TF.Net.Agreement;

namespace TF.Net.Messages.V1;

// v1 messages (docs/proposals.md §9-11, proposed): sent only after HelloAck lists their feature.

public static class Tags
{
    public const string Hello = "Hello";
    public const string HelloAck = "HelloAck";
    public const string AgreementDetail = "AgreementDetail";
    public const string AgreementMismatch = "AgreementMismatch";
    public const string DesyncReport = "DesyncReport";
    public const string DesyncVerdict = "DesyncVerdict";
    public const string MatchAborted = "MatchAborted";
    public const string PeerControl = "PeerControl";
    public const string StartLobby = "StartLobby";
    public const string Tfn = "Tfn";
}

public static class Features
{
    public const string Proto = "tfnet/1";
    public const string HostControls = "host_controls";
    public const string Bots = "bots";
    public const string Agreement = "agreement";
    public const string DesyncV1 = "desync_v1";
    public const string PeerControl = "peer_control";
    public const string RelayWs = "relay_ws";
    public const string SyncedFlags = "synced_flags";
}

/// <summary>Refusal reasons of AgreementMismatch / AgreementRefuse (docs/proposals.md §10.2).</summary>
public static class MismatchReasons
{
    public const string Net = "NET_MISMATCH";
    public const string Schema = "SCHEMA_MISMATCH";
    public const string Mod = "MOD_MISMATCH";
    public const string Dll = "DLL_MISMATCH";
    public const string Content = "CONTENT_MISMATCH";
    public const string Platform = "PLATFORM_MISMATCH";
    public const string Version = "VERSION_MISMATCH";
}

public sealed record Hello
{
    [JsonPropertyName("proto")] public string Proto { get; init; } = V1.Features.Proto;
    [JsonPropertyName("client")] public string? Client { get; init; }
    [JsonPropertyName("features")] public List<string> Features { get; init; } = [];
}

public sealed record HelloAck
{
    [JsonPropertyName("proto")] public string Proto { get; init; } = V1.Features.Proto;
    [JsonPropertyName("features")] public List<string> Features { get; init; } = [];
}

/// <summary>v1 server form of StartLobby: v0 clients read only the tag.</summary>
public sealed record StartLobby
{
    [JsonPropertyName("agreement")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionAgreement? Agreement { get; init; }
}

/// <summary>v1 field on the v0 Player (PascalCase like its carrier).</summary>
public sealed record PlayerAgreement
{
    public string Hash { get; init; } = "";
    public string StateSchema { get; init; } = "";
    public List<PlayerStateMod> StateMods { get; init; } = [];
    public string Dlls { get; init; } = "";
    public string Content { get; init; } = "";
    public string Platform { get; init; } = "";
}

public sealed record PlayerStateMod
{
    public string Id { get; init; } = "";
    public string Version { get; init; } = "";
    public string? SchemaExt { get; init; }
    public string Settings { get; init; } = "";
}

public sealed record AgreementDetail
{
    [JsonPropertyName("dlls")] public List<DllEntry> Dlls { get; init; } = [];
}

public sealed record AgreementMismatch
{
    [JsonPropertyName("seat")] public int Seat { get; init; }
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";

    /// <summary>Entries depend on the reason: {id, host, peer} for mods, {dll, host, peer} for DLLs.</summary>
    [JsonPropertyName("diff")] public List<JsonElement> Diff { get; init; } = [];
}

public sealed record DesyncReport
{
    [JsonPropertyName("match")] public MatchId Match { get; init; } = new();
    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("seat")] public int Seat { get; init; }
    [JsonPropertyName("digest")] public string Digest { get; init; } = "";

    /// <summary>suspected, confirmed, resolved or aborted (TF.Net.Desync.DesyncPhase).</summary>
    [JsonPropertyName("phase")] public string Phase { get; init; } = "";

    [JsonPropertyName("authority_seat")] public int? AuthoritySeat { get; init; }
    [JsonPropertyName("resync_ms")] public int? ResyncMs { get; init; }
}

public sealed record DesyncVerdict
{
    [JsonPropertyName("match")] public MatchId Match { get; init; } = new();
    [JsonPropertyName("frame")] public int Frame { get; init; }

    /// <summary>resync, abort or drop.</summary>
    [JsonPropertyName("action")] public string Action { get; init; } = "";

    [JsonPropertyName("authority_seat")] public int? AuthoritySeat { get; init; }
    [JsonPropertyName("drop_seats")] public List<int> DropSeats { get; init; } = [];
}

public sealed record MatchAborted
{
    [JsonPropertyName("match")] public MatchId Match { get; init; } = new();

    /// <summary>desync, peer_left, timeout or agreement.</summary>
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";

    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("scores")] public List<int>? Scores { get; init; }
}

/// <summary>C→S: a TFN envelope for one seat, relayed by the server (base64 of the MessagePack envelope).</summary>
public sealed record PeerControlToSeat
{
    [JsonPropertyName("to_seat")] public int ToSeat { get; init; }
    [JsonPropertyName("data")] public string Data { get; init; } = "";
}

/// <summary>S→C: the relayed TFN envelope with its sender.</summary>
public sealed record PeerControlFromSeat
{
    [JsonPropertyName("from_seat")] public int FromSeat { get; init; }
    [JsonPropertyName("data")] public string Data { get; init; } = "";
}
