using System.Text.Json.Serialization;

namespace TF.Net.Messages.V0;

/// <summary>
/// Body of <c>{"MatchEnded": …}</c> (C→S, docs/protocol.md §7). <see cref="Checksum"/> is the SHA-256 hex
/// (uppercase, <c>Convert.ToHexString</c>) of the last state TF.State captured, null when none was captured
/// (TF.EX <c>MatchmakingService.LastStateChecksum</c>).
/// </summary>
public sealed record MatchEnded
{
    [JsonPropertyName("winner_seat")] public int? WinnerSeat { get; init; }
    [JsonPropertyName("frame")] public int? Frame { get; init; }
    [JsonPropertyName("checksum")] public string? Checksum { get; init; }
    [JsonPropertyName("scores")] public List<int>? Scores { get; init; }
    [JsonPropertyName("stats")] public List<SeatStats>? Stats { get; init; }
    [JsonPropertyName("tower")] public int? Tower { get; init; }
}

public sealed record SeatStats
{
    [JsonPropertyName("seat")] public int Seat { get; init; }
    [JsonPropertyName("archer")] public int Archer { get; init; }
    [JsonPropertyName("archer_alt")] public int ArcherAlt { get; init; }
    [JsonPropertyName("custom_archer_id")] public string CustomArcherId { get; init; } = "";
    [JsonPropertyName("awards")] public List<int> Awards { get; init; } = [];
    [JsonPropertyName("raw_stats")] public Dictionary<string, double> RawStats { get; init; } = [];
}
