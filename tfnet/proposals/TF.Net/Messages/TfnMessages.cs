using System.Text.Json;
using System.Text.Json.Serialization;

namespace TF.Net.Messages.Tfn;

/// <summary>
/// TFN peer control envelope (docs/proposals.md §8.2). Logical JSON form as in proposals/protocol/examples/v1/peer;
/// on the wire a MessagePack array <c>[v, type id, match_index, epoch, seq, payload]</c>, ≤ 16 KiB.
/// </summary>
public sealed record TfnEnvelope
{
    public const int Version = 1;
    public const int MaxBytes = 16 * 1024;

    [JsonPropertyName("v")] public int V { get; init; } = Version;
    [JsonPropertyName("type")] public string Type { get; init; } = "";
    [JsonPropertyName("match_index")] public uint MatchIndex { get; init; }
    [JsonPropertyName("epoch")] public ushort Epoch { get; init; }
    [JsonPropertyName("seq")] public uint Seq { get; init; }
    [JsonPropertyName("payload")] public JsonElement Payload { get; init; }
}

/// <summary>Type names and wire ids of TFN messages.</summary>
public enum TfnType
{
    Agreement = 1,
    AgreementRefuse = 2,
    StateDigest = 3,
    DesyncNotice = 4,
    ResyncPropose = 5,
    ResyncHold = 6,
    StateChunk = 7,
    StateLoaded = 8,
    Resume = 9,
    Abort = 10,
    Leaving = 11,
    RejoinOffer = 12,
}

public sealed record AgreementOffer
{
    [JsonPropertyName("hash")] public string Hash { get; init; } = "";
    [JsonPropertyName("parts")] public Agreement.AgreementParts Parts { get; init; } = new();
}

public sealed record AgreementRefuse
{
    [JsonPropertyName("hash")] public string Hash { get; init; } = "";
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";
    [JsonPropertyName("parts")] public List<string> Parts { get; init; } = [];
}

public sealed record StateDigest
{
    [JsonPropertyName("frame")] public int Frame { get; init; }

    /// <summary>u64 as 16 lowercase hex digits.</summary>
    [JsonPropertyName("digest")] public string Digest { get; init; } = "";

    /// <summary>light or full.</summary>
    [JsonPropertyName("kind")] public string Kind { get; init; } = "light";
}

public sealed record DesyncNotice
{
    [JsonPropertyName("frame")] public int Frame { get; init; }

    /// <summary>Seat (as a string key) → digest.</summary>
    [JsonPropertyName("digests")] public Dictionary<string, string> Digests { get; init; } = [];
}

public sealed record ResyncPropose
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("authority_seat")] public int AuthoritySeat { get; init; }
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";
}

public sealed record ResyncHold
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("frame")] public int Frame { get; init; }
}

public sealed record StateChunk
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("index")] public int Index { get; init; }
    [JsonPropertyName("count")] public int Count { get; init; }
    [JsonPropertyName("total_len")] public int TotalLen { get; init; }

    /// <summary>e.g. "TF.State/0+msgpack-lz4"; the bytes are opaque to TF.Net.</summary>
    [JsonPropertyName("codec")] public string Codec { get; init; } = "";

    /// <summary>Base64.</summary>
    [JsonPropertyName("bytes")] public string Bytes { get; init; } = "";
}

public sealed record StateLoaded
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("digest_full")] public string DigestFull { get; init; } = "";
}

public sealed record Resume
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("frame")] public int Frame { get; init; }
    [JsonPropertyName("epoch")] public int Epoch { get; init; }
}

public sealed record Abort
{
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";
    [JsonPropertyName("frame")] public int? Frame { get; init; }
}

public sealed record Leaving
{
    [JsonPropertyName("reason")] public string Reason { get; init; } = "";
}
