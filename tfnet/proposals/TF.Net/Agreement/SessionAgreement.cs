using System.Text.Json.Serialization;

namespace TF.Net.Agreement;

// SessionAgreement v1 (docs/proposals.md §10, proposals/protocol/schema/v1/agreement.json): everything every peer must
// share before frame 0. Proposed by the lobby host, echoed by every peer; hashed by AgreementHash.

public sealed record SessionAgreement
{
    [JsonPropertyName("version")] public int Version { get; init; } = 1;
    [JsonPropertyName("match")] public MatchId Match { get; init; } = new();
    [JsonPropertyName("authority_seat")] public int AuthoritySeat { get; init; }
    [JsonPropertyName("net")] public NetConfig Net { get; init; } = new();
    [JsonPropertyName("state_schema")] public StateSchemaRef StateSchema { get; init; } = new();
    [JsonPropertyName("input_schema")] public string InputSchema { get; init; } = "tfnet-input/0";
    [JsonPropertyName("rng")] public RngConfig Rng { get; init; } = new();
    [JsonPropertyName("content")] public ContentConfig Content { get; init; } = new();
    [JsonPropertyName("platform")] public PlatformConfig Platform { get; init; } = new();

    /// <summary>State/logic mods only (declared Gameplay, or undeclared DLL mods): see AgreementMods.</summary>
    [JsonPropertyName("mods")] public List<StateMod> Mods { get; init; } = [];

    [JsonPropertyName("dlls")] public DllSetRef Dlls { get; init; } = new();

    /// <summary>AgreementHash.Compute of everything above; left out when hashing.</summary>
    [JsonPropertyName("hash")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hash { get; init; }
}

public sealed record MatchId
{
    [JsonPropertyName("room_id")] public string RoomId { get; init; } = "";
    [JsonPropertyName("index")] public int Index { get; init; }
}

/// <summary>Resolved session settings (no AUTO): docs/proposals.md §10.1.</summary>
public sealed record NetConfig
{
    [JsonPropertyName("game_fps")] public int GameFps { get; init; } = 60;
    [JsonPropertyName("ticks_per_frame")] public int TicksPerFrame { get; init; } = 1;

    /// <summary>Frames forecast; 0 = lockstep.</summary>
    [JsonPropertyName("prediction_window")] public int PredictionWindow { get; init; }

    /// <summary>= PredictionWindow in GGRS.</summary>
    [JsonPropertyName("rollback_max")] public int RollbackMax { get; init; }

    [JsonPropertyName("input_delay_frames")] public int InputDelayFrames { get; init; }

    /// <summary>round(InputDelayFrames × 1000 / GameFps): see <see cref="InputDelayMsOf"/>.</summary>
    [JsonPropertyName("input_delay_ms")] public int InputDelayMs { get; init; }

    [JsonPropertyName("max_input_delay_frames")] public int MaxInputDelayFrames { get; init; } = 8;
    [JsonPropertyName("digest_interval")] public int DigestInterval { get; init; } = 60;

    /// <summary>resync_then_abort, abort or log_only (DesyncPolicies).</summary>
    [JsonPropertyName("desync_policy")] public string DesyncPolicy { get; init; } = DesyncPolicies.ResyncThenAbort;

    [JsonPropertyName("disconnect_timeout_ms")] public int DisconnectTimeoutMs { get; init; } = 30000;

    /// <summary>Half away from zero, as the docs' round().</summary>
    public static int InputDelayMsOf(int frames, int gameFps) =>
        (int)Math.Round(frames * 1000.0 / gameFps, MidpointRounding.AwayFromZero);
}

public static class DesyncPolicies
{
    public const string ResyncThenAbort = "resync_then_abort";
    public const string Abort = "abort";
    public const string LogOnly = "log_only";
}

public sealed record StateSchemaRef
{
    /// <summary>e.g. "TF.State/0".</summary>
    [JsonPropertyName("base")] public string Base { get; init; } = "";

    /// <summary>StateSchemaHash.Compute(Base, Extensions).</summary>
    [JsonPropertyName("hash")] public string Hash { get; init; } = "";

    [JsonPropertyName("extensions")] public List<StateExtensionRef> Extensions { get; init; } = [];
}

/// <summary>A declared state extension: id "{mod id}/{key}", its version, StateSchemaHash.Extension of its declaration.</summary>
public sealed record StateExtensionRef
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("version")] public int Version { get; init; }
    [JsonPropertyName("hash")] public string Hash { get; init; } = "";
}

public sealed record RngConfig
{
    [JsonPropertyName("seed")] public long Seed { get; init; }
    [JsonPropertyName("streams")] public List<RngStream> Streams { get; init; } = [];
}

public sealed record RngStream
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("seed")] public long Seed { get; init; }
}

public sealed record ContentConfig
{
    [JsonPropertyName("game")] public string Game { get; init; } = "";
    [JsonPropertyName("dlc")] public List<string> Dlc { get; init; } = [];
    [JsonPropertyName("levels")] public string Levels { get; init; } = "";
    [JsonPropertyName("fortrise")] public string FortRise { get; init; } = "";
}

public sealed record PlatformConfig
{
    [JsonPropertyName("math")] public string Math { get; init; } = "";

    /// <summary>any, desktop or browser.</summary>
    [JsonPropertyName("runtime")] public string Runtime { get; init; } = "any";
}

public sealed record StateMod
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("version")] public string Version { get; init; } = "";

    /// <summary>StateSchemaHash.ModExtensions of the mod's extensions; null without any.</summary>
    [JsonPropertyName("schema_ext")] public string? SchemaExt { get; init; }

    /// <summary>CanonicalJson hash of the mod's MatchSettings (an object of strings; {} without any).</summary>
    [JsonPropertyName("settings")] public string Settings { get; init; } = "";
}

public sealed record DllSetRef
{
    /// <summary>DllSet.Hash of the compared DLLs.</summary>
    [JsonPropertyName("set")] public string Set { get; init; } = "";
    [JsonPropertyName("count")] public int Count { get; init; }
}

/// <summary>One compared DLL (docs/proposals.md §10.4); Sha256 = hex of the file bytes, or "mvid:{guid}" without a file.</summary>
public sealed record DllEntry
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";
}

/// <summary>Per-part hashes exchanged in TFN Agreement (docs/proposals.md §8.2, §10.5).</summary>
public sealed record AgreementParts
{
    [JsonPropertyName("net")] public string Net { get; init; } = "";
    [JsonPropertyName("state_schema")] public string StateSchema { get; init; } = "";
    [JsonPropertyName("mods")] public string Mods { get; init; } = "";
    [JsonPropertyName("dlls")] public string Dlls { get; init; } = "";
    [JsonPropertyName("content")] public string Content { get; init; } = "";
    [JsonPropertyName("rng")] public string Rng { get; init; } = "";
    [JsonPropertyName("platform")] public string Platform { get; init; } = "";
}
