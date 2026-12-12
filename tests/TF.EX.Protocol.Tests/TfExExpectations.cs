namespace TF.EX.Protocol.Tests;

/// <summary>
/// What TF.EX does with the TF.Net examples (tfnet/protocol/examples), kept on TF.EX's side: TF.Net's manifest
/// names no implementation. Shared by tests/TF.EX.Protocol.Tests and tests/TF.EX.Net.Tests
/// (docs/tfex-conformance.md §2).
/// </summary>
public static class TfExExpectations
{
    /// <summary>
    /// The TF.EX class (under TF.EX.Domain.Models.WebSocket) that reads and writes each tag, per direction. Tags
    /// without an entry (KeepAlive from a client, and the extension host controls SetHostEditing, SetSeatClosed,
    /// KickSeat, GiveCrown, SetVisibility, SetJoinCode, AddBot, RemoveBot) have no TF.EX class: their examples
    /// are skipped by TF.EX's tests.
    /// </summary>
    public static readonly Dictionary<(string Direction, string Tag), string> ClassByTag = new()
    {
        [("client", "ArcherSelectChoice")] = "Client.ArcherSelectChoiceMessage",
        [("client", "CreateLobby")] = "Client.CreateLobbyMessage",
        [("client", "EnterQuickPlay")] = "Client.EnterQuickPlayMessage",
        [("client", "EnterRanked")] = "Client.EnterRankedMessage",
        [("client", "ExitQuickPlay")] = "Client.ExitQuickPlayMessage",
        [("client", "ExitRanked")] = "Client.ExitRankedMessage",
        [("client", "GetLeaderboard")] = "Client.GetLeaderboardMessage",
        [("client", "GetLobbies")] = "Client.GetLobbiesMessage",
        [("client", "GetPlayerProfile")] = "Client.GetPlayerProfileMessage",
        [("client", "Identify")] = "Client.IdentifyMessage",
        [("client", "JoinLobby")] = "Client.JoinLobbyMessage",
        [("client", "JoinPrivate")] = "Client.JoinPrivateMessage",
        [("client", "LeaveLobby")] = "Client.LeaveLobbyMessage",
        [("client", "MatchEnded")] = "Client.MatchEndedMessage",
        [("client", "PeerMeasured")] = "Client.PeerMeasuredMessage",
        [("client", "RankedAccept")] = "Client.RankedAcceptMessage",
        [("client", "RankedNoContestAccept")] = "Client.RankedNoContestAcceptMessage",
        [("client", "RankedNoContestOffer")] = "Client.RankedNoContestOfferMessage",
        [("client", "RankedPingReport")] = "Client.RankedPingReportMessage",
        [("client", "RematchLobbyChoice")] = "Client.RematchLobbyChoiceMessage",
        [("client", "SeriesContinueChoice")] = "Client.SeriesContinueChoiceMessage",
        [("client", "SeriesPickMap")] = "Client.SeriesPickMapMessage",
        [("client", "SkinChunk")] = "Client.SkinChunkMessage",
        [("client", "StartLobbyChoice")] = "Client.StartLobbyChoiceMessage",
        [("client", "UpdateLobbySettings")] = "Client.UpdateLobbySettingsMessage",
        [("client", "UpdatePlayer")] = "Client.UpdatePlayerMessage",
        [("server", "CreateLobbyResponse")] = "Server.CreateLobbyResponseMessage",
        [("server", "GetLobbiesResponse")] = "Server.GetLobbiesResponseMessage",
        [("server", "JoinLobbyResponse")] = "Server.JoinLobbyResponseMessage",
        [("server", "KickedFromLobby")] = "Server.KickedFromLobbyMessage",
        [("server", "Leaderboard")] = "Server.LeaderboardMessage",
        [("server", "LeaveLobbyResponse")] = "Server.LeaveLobbyResponseMessage",
        [("server", "LobbyUpdate")] = "Server.LobbyUpdateMessage",
        [("server", "Notice")] = "Server.NoticeMessage",
        [("server", "PlayerProfile")] = "Server.PlayerProfileMessage",
        [("server", "PrivateJoinResult")] = "Server.PrivateJoinResultMessage",
        [("server", "QuickPlayMatchFound")] = "Server.QuickPlayMatchFoundMessage",
        [("server", "QuickPlayStatus")] = "Server.QuickPlayStatusMessage",
        [("server", "RankedConfirm")] = "Server.RankedConfirmMessage",
        [("server", "RankedMatchFound")] = "Server.RankedMatchFoundMessage",
        [("server", "RankedNoContestOffered")] = "Server.RankedNoContestOfferedMessage",
        [("server", "RankedStatus")] = "Server.RankedStatusMessage",
        [("server", "SkinChunk")] = "Server.SkinChunkServerMessage",
        [("server", "SpectatorJoined")] = "Server.SpectatorJoinedMessage",
        [("server", "UpdateRequired")] = "Server.UpdateRequiredMessage",
    };

    /// <summary>
    /// Members of an example TF.EX has no member for: ignored on read, so not written back. Lobby.HostEditing and
    /// Lobby.ClosedSeats are extension members (extended servers' host controls) TF.EX v0.31.0 does not model.
    /// </summary>
    public static readonly Dictionary<string, string[]> Dropped = new()
    {
        ["v0/client/EnterQuickPlay-opponents.json"] = ["EnterQuickPlay.opponents"],
        ["v0/client/CreateLobby.json"] = ["CreateLobby.lobby.HostEditing", "CreateLobby.lobby.ClosedSeats"],
        ["v0/server/GetLobbiesResponse.json"] = ["GetLobbiesResponse.lobbies[].HostEditing", "GetLobbiesResponse.lobbies[].ClosedSeats"],
        ["v0/server/CreateLobbyResponse.json"] = ["CreateLobbyResponse.lobby.HostEditing", "CreateLobbyResponse.lobby.ClosedSeats"],
        ["v0/server/JoinLobbyResponse.json"] = ["JoinLobbyResponse.lobby.HostEditing", "JoinLobbyResponse.lobby.ClosedSeats"],
        ["v0/server/PrivateJoinResult.json"] = ["PrivateJoinResult.lobby.HostEditing", "PrivateJoinResult.lobby.ClosedSeats"],
        ["v0/server/LobbyUpdate.json"] = ["LobbyUpdate.lobby.HostEditing", "LobbyUpdate.lobby.ClosedSeats"],
        ["v0/server/LobbyUpdate-end-game-votes.json"] = ["LobbyUpdate.lobby.HostEditing", "LobbyUpdate.lobby.ClosedSeats"],
        ["v0/server/LobbyUpdate-series.json"] = ["LobbyUpdate.lobby.HostEditing", "LobbyUpdate.lobby.ClosedSeats"],
        ["v0/server/QuickPlayMatchFound-bot.json"] = ["QuickPlayMatchFound.lobby.RankedSeats[].Bot", "QuickPlayMatchFound.lobby.HostEditing", "QuickPlayMatchFound.lobby.ClosedSeats"],
        ["v0/server/RankedMatchFound.json"] = ["RankedMatchFound.lobby.HostEditing", "RankedMatchFound.lobby.ClosedSeats"],
        ["v0/server/Leaderboard.json"] = ["Leaderboard.entries[].provisional", "Leaderboard.own.provisional", "Leaderboard.around[].provisional"],
        ["v0/server/PlayerProfile.json"] = ["PlayerProfile.profile.provisional", "PlayerProfile.profile.matches"],
    };

    /// <summary>Members TF.EX always writes back although the example (a server's form) does not carry them.</summary>
    public static readonly Dictionary<string, string[]> Added = new()
    {
        ["v0/server/GetLobbiesResponse.json"] = ["GetLobbiesResponse.lobbies[].MissingVariants"],
        ["v0/server/CreateLobbyResponse.json"] = ["CreateLobbyResponse.lobby.MissingVariants"],
        ["v0/server/JoinLobbyResponse.json"] = ["JoinLobbyResponse.lobby.MissingVariants"],
        ["v0/server/PrivateJoinResult.json"] = ["PrivateJoinResult.lobby.MissingVariants"],
        ["v0/server/LobbyUpdate.json"] = ["LobbyUpdate.lobby.MissingVariants"],
        ["v0/server/LobbyUpdate-end-game-votes.json"] = ["LobbyUpdate.lobby.MissingVariants"],
        ["v0/server/LobbyUpdate-series.json"] = ["LobbyUpdate.lobby.MissingVariants"],
        ["v0/server/QuickPlayMatchFound-bot.json"] = ["QuickPlayMatchFound.lobby.MissingVariants", "QuickPlayMatchFound.lobby.RankedSeats[].FavoriteArcher"],
        ["v0/server/RankedMatchFound.json"] = ["RankedMatchFound.lobby.MissingVariants"],
    };

    /// <summary>Server examples TF.EX dispatches on by tag only (MatchmakingService.IsServerMsg), never deserializing the body.</summary>
    public static readonly string[] TagOnly =
    [
        "v0/server/KeepAlive.json",
        "v0/server/StartLobby.json",
        "v0/server/RematchLobby.json",
        "v0/server/ArcherSelectLobby.json",
        "v0/server/SeriesLobby.json",
        "v0/server/RankedReady.json",
    ];

    public static string[] DroppedFrom(string file) => Dropped.TryGetValue(file, out var paths) ? paths : [];

    public static string[] AddedTo(string file) => Added.TryGetValue(file, out var paths) ? paths : [];
}
