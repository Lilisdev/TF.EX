using TF.Net.Agreement;
using Ex = TF.EX.Domain.Models.WebSocket;
using ExClient = TF.EX.Domain.Models.WebSocket.Client;
using ExServer = TF.EX.Domain.Models.WebSocket.Server;
using V0 = TF.Net.Messages.V0;

namespace TF.Net.TfEx;

/// <summary>
/// Maps TF.EX's WebSocket models (TF.EX.Domain, unchanged) to TF.Net's v0 records and back, with no change of
/// meaning: a value goes through as is, null included, so both sides write the same JSON (tested against
/// protocol/examples by tests/TF.Net.TfEx.Tests). Only where a TF.Net field is non-nullable does a null TF.EX
/// collection become empty; only where TF.EX has no member (RankedSeat.Bot) is a value dropped, as TF.EX drops it.
/// </summary>
public static class TfExV0
{
    // ---------------------------------------------------------------- Lobby and its children

    public static V0.Lobby ToNet(Ex.Lobby lobby) => new()
    {
        Name = lobby.Name,
        RoomId = lobby.RoomId,
        MaxPlayers = lobby.MaxPlayers,
        Players = Map(lobby.Players, ToNet),
        Spectators = Map(lobby.Spectators, ToNet),
        GameData = ToNet(lobby.GameData),
        EndGameChoice = lobby.EndGameChoice?.Select(ToNet).ToList(),
        InGame = lobby.InGame,
        MatchPlayers = Map(lobby.MatchPlayers, ToNet),
        Mods = Map(lobby.Mods, ToNet),
        Kind = lobby.Kind,
        JoinCode = lobby.JoinCode,
        Series = lobby.Series == null ? null : ToNet(lobby.Series),
        RankedSeats = Map(lobby.RankedSeats, ToNet),
        RelayedPairs = Map(lobby.RelayedPairs, pair => pair.ToList()),
        IsCheckingConnections = lobby.IsCheckingConnections,
        IsReportEnabled = lobby.IsReportEnabled,
        IsSpectatorHosted = lobby.IsSpectatorHosted,
        HostEditing = lobby.HostEditing,
        ClosedSeats = lobby.ClosedSeats?.ToList() ?? [],
        MissingVariants = lobby.MissingVariants?.ToList(),
    };

    public static Ex.Lobby ToTfEx(V0.Lobby lobby) => new()
    {
        Name = lobby.Name,
        RoomId = lobby.RoomId,
        MaxPlayers = lobby.MaxPlayers,
        Players = lobby.Players.Select(ToTfEx).ToList(),
        Spectators = lobby.Spectators.Select(ToTfEx).ToList(),
        GameData = ToTfEx(lobby.GameData),
        EndGameChoice = lobby.EndGameChoice?.Select(ToTfEx).ToList()!,
        InGame = lobby.InGame,
        MatchPlayers = lobby.MatchPlayers.Select(ToTfEx).ToList(),
        Mods = lobby.Mods.Select(ToTfEx).ToList(),
        Kind = lobby.Kind,
        JoinCode = lobby.JoinCode!,
        Series = lobby.Series == null ? null! : ToTfEx(lobby.Series),
        RankedSeats = lobby.RankedSeats.Select(ToTfEx).ToList(),
        RelayedPairs = lobby.RelayedPairs.Select(pair => pair.ToArray()).ToList(),
        IsCheckingConnections = lobby.IsCheckingConnections,
        IsReportEnabled = lobby.IsReportEnabled,
        IsSpectatorHosted = lobby.IsSpectatorHosted,
        HostEditing = lobby.HostEditing,
        ClosedSeats = lobby.ClosedSeats.ToList(),
        MissingVariants = lobby.MissingVariants?.ToList() ?? [],
    };

    public static V0.Player ToNet(Ex.Player player) => new()
    {
        Name = player.Name,
        ArcherIndex = player.ArcherIndex,
        ArcherAltIndex = player.ArcherAltIndex,
        Ready = player.Ready,
        RoomPeerId = player.RoomPeerId,
        IsHost = player.IsHost,
        Seat = player.Seat,
        Team = player.Team,
        CustomArcherId = player.CustomArcherId,
        ArcherMods = player.ArcherMods?.ToList() ?? [],
        StartsWithoutHat = player.StartsWithoutHat,
        CustomVariants = player.CustomVariants?.ToList() ?? [],
        UseInstantReplay = player.UseInstantReplay,
        HaveModifiedGameFiles = player.HaveModifiedGameFiles,
        Platform = player.Platform,
        InputDelay = player.InputDelay,
        LocalIndex = player.LocalIndex,
    };

    /// <summary>TF.EX's Player has no v1 Agreement member: it is dropped, as TF.EX drops it on read.</summary>
    public static Ex.Player ToTfEx(V0.Player player) => new()
    {
        Name = player.Name,
        ArcherIndex = player.ArcherIndex,
        ArcherAltIndex = player.ArcherAltIndex,
        Ready = player.Ready,
        RoomPeerId = player.RoomPeerId,
        IsHost = player.IsHost,
        Seat = player.Seat,
        Team = player.Team,
        CustomArcherId = player.CustomArcherId,
        ArcherMods = player.ArcherMods.ToList(),
        StartsWithoutHat = player.StartsWithoutHat,
        CustomVariants = player.CustomVariants.ToList(),
        UseInstantReplay = player.UseInstantReplay,
        HaveModifiedGameFiles = player.HaveModifiedGameFiles,
        Platform = player.Platform,
        InputDelay = player.InputDelay,
        LocalIndex = player.LocalIndex,
    };

    public static V0.GameData ToNet(Ex.GameData data) => new()
    {
        MapId = data.MapId,
        Mode = data.Mode,
        MatchLength = data.MatchLength,
        Variants = data.Variants?.ToList() ?? [],
        Seed = data.Seed,
        BestOf = data.BestOf,
    };

    public static Ex.GameData ToTfEx(V0.GameData data) => new()
    {
        MapId = data.MapId,
        Mode = data.Mode,
        MatchLength = data.MatchLength,
        Variants = data.Variants.ToList(),
        Seed = data.Seed,
        BestOf = data.BestOf,
    };

    public static V0.CustomMod ToNet(Ex.CustomMod mod) => new()
    {
        Name = mod.Name,
        Data = mod.Data == null ? [] : new Dictionary<string, string>(mod.Data),
    };

    public static Ex.CustomMod ToTfEx(V0.CustomMod mod) => new()
    {
        Name = mod.Name,
        Data = new Dictionary<string, string>(mod.Data),
    };

    /// <summary>
    /// A v1 state/logic mod as a v0 lobby entry (docs/protocol.md §12): <c>Name = id</c>, <c>Data = {Version}</c>,
    /// so that a v0 peer (today's TF.EX) sees it in <c>Lobby.Mods</c>.
    /// </summary>
    public static Ex.CustomMod ToTfEx(StateMod mod) => new()
    {
        Name = mod.Id,
        Data = new Dictionary<string, string> { [Ex.CustomMod.VersionKey] = mod.Version },
    };

    public static V0.EndGameVote ToNet(Ex.EndGameVote vote) => new() { RoomPeerId = vote.RoomPeerId, Choice = vote.Choice };

    public static Ex.EndGameVote ToTfEx(V0.EndGameVote vote) => new() { RoomPeerId = vote.RoomPeerId, Choice = vote.Choice };

    public static V0.RankedSeat ToNet(Ex.RankedSeat seat) => new()
    {
        Seat = seat.Seat,
        Rating = seat.Rating,
        Provisional = seat.Provisional,
        Delta = seat.Delta,
        FavoriteArcher = seat.FavoriteArcher == null ? null : new V0.FavoriteArcher
        {
            Archer = seat.FavoriteArcher.Archer,
            ArcherAlt = seat.FavoriteArcher.ArcherAlt,
            CustomArcherId = seat.FavoriteArcher.CustomArcherId,
        },
    };

    public static Ex.RankedSeat ToTfEx(V0.RankedSeat seat) => new()
    {
        Seat = seat.Seat,
        Rating = seat.Rating,
        Provisional = seat.Provisional,
        Delta = seat.Delta,
        FavoriteArcher = seat.FavoriteArcher == null ? null! : new Ex.FavoriteArcher
        {
            Archer = seat.FavoriteArcher.Archer,
            ArcherAlt = seat.FavoriteArcher.ArcherAlt,
            CustomArcherId = seat.FavoriteArcher.CustomArcherId,
        },
    };

    public static V0.Series ToNet(Ex.Series series) => new()
    {
        BestOf = series.BestOf,
        Sides = Map(series.Sides, side => side.ToList()),
        Games = Map(series.Games, game => new V0.SeriesGame { MapId = game.MapId, WinnerSide = game.WinnerSide, Scores = game.Scores?.ToList() ?? [] }),
        Status = series.Status,
        WinnerSide = series.WinnerSide,
        PickerSide = series.PickerSide,
        NextMapId = series.NextMapId,
        AbortReason = series.AbortReason,
        AwaitingResult = series.AwaitingResult,
        Picks = Map(series.Picks, pick => new V0.SeriesPick { Seat = pick.Seat, MapId = pick.MapId }),
        ForfeitSide = series.ForfeitSide,
    };

    public static Ex.Series ToTfEx(V0.Series series) => new()
    {
        BestOf = series.BestOf,
        Sides = series.Sides.Select(side => side.ToList()).ToList(),
        Games = series.Games.Select(game => new Ex.SeriesGame { MapId = game.MapId, WinnerSide = game.WinnerSide, Scores = game.Scores.ToList() }).ToList(),
        Status = series.Status,
        WinnerSide = series.WinnerSide,
        PickerSide = series.PickerSide,
        NextMapId = series.NextMapId,
        AbortReason = series.AbortReason!,
        AwaitingResult = series.AwaitingResult,
        Picks = series.Picks.Select(pick => new Ex.SeriesPick { Seat = pick.Seat, MapId = pick.MapId }).ToList(),
        ForfeitSide = series.ForfeitSide,
    };

    // ---------------------------------------------------------------- MatchEnded

    public static V0.MatchEnded ToNet(ExClient.MatchEnded match) => new()
    {
        WinnerSeat = match.WinnerSeat,
        Frame = match.Frame,
        Checksum = match.Checksum,
        Scores = match.Scores?.ToList(),
        Stats = match.Stats?.Select(stats => new V0.SeatStats
        {
            Seat = stats.Seat,
            Archer = stats.Archer,
            ArcherAlt = stats.ArcherAlt,
            CustomArcherId = stats.CustomArcherId,
            Awards = stats.Awards?.ToList() ?? [],
            RawStats = stats.RawStats == null ? [] : new Dictionary<string, double>(stats.RawStats),
        }).ToList(),
        Tower = match.Tower,
    };

    public static ExClient.MatchEnded ToTfEx(V0.MatchEnded match) => new()
    {
        WinnerSeat = match.WinnerSeat,
        Frame = match.Frame,
        Checksum = match.Checksum!,
        Scores = match.Scores?.ToList()!,
        Stats = match.Stats?.Select(stats => new ExClient.SeatStats
        {
            Seat = stats.Seat,
            Archer = stats.Archer,
            ArcherAlt = stats.ArcherAlt,
            CustomArcherId = stats.CustomArcherId,
            Awards = stats.Awards.ToList(),
            RawStats = new Dictionary<string, double>(stats.RawStats),
        }).ToList()!,
        Tower = match.Tower,
    };

    // ---------------------------------------------------------------- message bodies that carry these models

    public static V0.CreateLobby ToNet(ExClient.CreateLobby body) => new() { Lobby = ToNet(body.Lobby), LocalPlayers = body.LocalPlayers };

    public static ExClient.CreateLobby ToTfEx(V0.CreateLobby body) => new() { Lobby = ToTfEx(body.Lobby), LocalPlayers = body.LocalPlayers };

    public static V0.UpdatePlayer ToNet(ExClient.UpdatePlayer body) => new() { Player = ToNet(body.Player) };

    public static ExClient.UpdatePlayer ToTfEx(V0.UpdatePlayer body) => new() { Player = ToTfEx(body.Player) };

    public static V0.UpdateLobbySettings ToNet(ExClient.UpdateLobbySettings body) =>
        new() { MaxPlayers = body.MaxPlayers, GameData = ToNet(body.GameData), Mods = Map(body.Mods, ToNet) };

    public static ExClient.UpdateLobbySettings ToTfEx(V0.UpdateLobbySettings body) =>
        new() { MaxPlayers = body.MaxPlayers, GameData = ToTfEx(body.GameData), Mods = body.Mods.Select(ToTfEx).ToList() };

    public static V0.GetLobbiesResponse ToNet(ExServer.GetLobbiesResponse body) => new() { Lobbies = Map(body.Lobbies, ToNet) };

    public static ExServer.GetLobbiesResponse ToTfEx(V0.GetLobbiesResponse body) => new() { Lobbies = body.Lobbies.Select(ToTfEx).ToList() };

    public static V0.LobbyResult ToNet(ExServer.CreateLobbyResponse body) =>
        new() { Success = body.Success, Message = body.Message, Lobby = body.Lobby == null ? null : ToNet(body.Lobby) };

    public static ExServer.CreateLobbyResponse ToTfExCreateLobbyResponse(V0.LobbyResult body) =>
        new() { Success = body.Success, Message = body.Message, Lobby = body.Lobby == null ? null! : ToTfEx(body.Lobby) };

    public static V0.JoinResult ToNet(ExServer.JoinLobbyResponse body) =>
        new() { Success = body.Success, Message = body.Message, RoomPeerId = body.RoomPeerId, Lobby = body.Lobby == null ? null : ToNet(body.Lobby) };

    public static ExServer.JoinLobbyResponse ToTfExJoinLobbyResponse(V0.JoinResult body) =>
        new() { Success = body.Success, Message = body.Message, RoomPeerId = body.RoomPeerId, Lobby = body.Lobby == null ? null! : ToTfEx(body.Lobby) };

    public static V0.JoinResult ToNet(ExServer.PrivateJoinResult body) =>
        new() { Success = body.Success, Message = body.Message, RoomPeerId = body.RoomPeerId, Lobby = body.Lobby == null ? null : ToNet(body.Lobby) };

    public static ExServer.PrivateJoinResult ToTfExPrivateJoinResult(V0.JoinResult body) =>
        new() { Success = body.Success, Message = body.Message, RoomPeerId = body.RoomPeerId, Lobby = body.Lobby == null ? null! : ToTfEx(body.Lobby) };

    public static V0.LobbyUpdate ToNet(ExServer.LobbyUpdate body) => new() { Lobby = ToNet(body.Lobby) };

    public static ExServer.LobbyUpdate ToTfEx(V0.LobbyUpdate body) => new() { Lobby = ToTfEx(body.Lobby) };

    public static V0.MatchFound ToNet(ExServer.QuickPlayMatchFound body) => new() { Lobby = ToNet(body.Lobby), RoomPeerId = body.RoomPeerId };

    public static ExServer.QuickPlayMatchFound ToTfExQuickPlayMatchFound(V0.MatchFound body) =>
        new() { Lobby = ToTfEx(body.Lobby), RoomPeerId = body.RoomPeerId };

    public static V0.MatchFound ToNet(ExServer.RankedMatchFound body) => new() { Lobby = ToNet(body.Lobby), RoomPeerId = body.RoomPeerId };

    public static ExServer.RankedMatchFound ToTfExRankedMatchFound(V0.MatchFound body) =>
        new() { Lobby = ToTfEx(body.Lobby), RoomPeerId = body.RoomPeerId };

    private static List<TOut> Map<TIn, TOut>(IEnumerable<TIn>? items, Func<TIn, TOut> map) => items?.Select(map).ToList() ?? [];
}
