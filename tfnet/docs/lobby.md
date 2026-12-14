# TF.Netplay.Protocols — lobby

Lobby — the room before a match. §3 below is the section other documents cite.
## 3. Lobbies (on `/ws`)


| Message | Dir | Fields | Answer / effect | Examples |
|---|---|---|---|---|
| `GetLobbies` | C→S | — | `GetLobbiesResponse{lobbies}` (visible lobbies only) | [c](../protocol/examples/v0/client/GetLobbies.json) [s](../protocol/examples/v0/server/GetLobbiesResponse.json) |
| `CreateLobby` | C→S | `lobby: Lobby`, `local_players` (default 1) | leaves queues and stale lobbies, then `CreateLobbyResponse{success,message,lobby}` | [c](../protocol/examples/v0/client/CreateLobby.json) [ok](../protocol/examples/v0/server/CreateLobbyResponse.json) [refused](../protocol/examples/v0/server/CreateLobbyResponse-refused.json) |
| `JoinLobby` | C→S | `room_id`, `name`, `is_player`, `local_players` | `JoinLobbyResponse{success,message,room_peer_id,lobby}`, then `LobbyUpdate` to all; a spectator also triggers `SpectatorJoined` to the host | [c](../protocol/examples/v0/client/JoinLobby.json) [ok](../protocol/examples/v0/server/JoinLobbyResponse.json) [full](../protocol/examples/v0/server/JoinLobbyResponse-full.json) |
| `JoinPrivate` | C→S | `code` (5 chars from `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`), `name`, `is_player`, `local_players` | `PrivateJoinResult{…}` (same fields); 3 s cooldown between attempts | [c](../protocol/examples/v0/client/JoinPrivate.json) [ok](../protocol/examples/v0/server/PrivateJoinResult.json) [bad code](../protocol/examples/v0/server/PrivateJoinResult-invalid.json) |
| `UpdatePlayer` | C→S | `player: Player` | `LobbyUpdate` to all; may start a series game | [c](../protocol/examples/v0/client/UpdatePlayer.json) |
| `UpdateLobbySettings` | C→S | `max_players`, `game_data`, `mods: [CustomMod]` | host only; `LobbyUpdate` | [c](../protocol/examples/v0/client/UpdateLobbySettings.json) |
| `LeaveLobby` | C→S | `link_lost` (default false) | `LeaveLobbyResponse{success,message}`; `link_lost` = game link lost | [c](../protocol/examples/v0/client/LeaveLobby.json) [link lost](../protocol/examples/v0/client/LeaveLobby-link-lost.json) [s](../protocol/examples/v0/server/LeaveLobbyResponse.json) |
| `LobbyUpdate` | S→C | `lobby` | full lobby after every change | [s](../protocol/examples/v0/server/LobbyUpdate.json) [series](../protocol/examples/v0/server/LobbyUpdate-series.json) [votes](../protocol/examples/v0/server/LobbyUpdate-end-game-votes.json) |
| `KickedFromLobby` | S→C | `reason` | texts: `"The lobby leader removed you from the lobby"`, `"The lobby leader left"`, `"Connection failed, check your firewall"`, `"Server updated, try again"` | [s](../protocol/examples/v0/server/KickedFromLobby.json) |
| `SpectatorJoined` | S→C | `room_peer_id` | to the host, which adds the late spectator to its session | [s](../protocol/examples/v0/server/SpectatorJoined.json) |
| `SkinChunk` | C→S / S→C | `chunk{bundle_id,custom_archer_id,chunk_index,chunk_count,data(base64)}`, S→C adds `from` | relayed to the lobby, size-limited | [c](../protocol/examples/v0/client/SkinChunk.json) [s](../protocol/examples/v0/server/SkinChunk.json) |

**Extension: host controls (extended servers only; manifest `servers: extended`).** Each one answers with
a `LobbyUpdate`, or logs a refusal and sends nothing back. A server without the extension ignores them
(§0.2 rule 2).

| Message | Fields | Refusals (log text) | Example |
|---|---|---|---|
| `SetHostEditing` | `editing` | "Only the host can do that", "Ranked lobbies can't change" | [c](../protocol/examples/v0/client/SetHostEditing.json) |
| `SetSeatClosed` | `seat`, `closed` | + "Lobby already started", "No seat N", "Seat N is taken" | [c](../protocol/examples/v0/client/SetSeatClosed.json) |
| `KickSeat` | `seat` | + "The host can't kick itself" | [c](../protocol/examples/v0/client/KickSeat.json) |
| `GiveCrown` | `seat` | + "Already the host", "No main player on that device" | [c](../protocol/examples/v0/client/GiveCrown.json) |
| `SetVisibility` | `visibility` ∈ `public`/`private`/`off` | "This lobby's visibility can't change", "Unknown visibility X" | [c](../protocol/examples/v0/client/SetVisibility.json) |
| `SetJoinCode` | `code?` (absent = new random code) | "Codes use 5 letters or digits, without I, O, 0 or 1", "That code is taken", "This lobby has no code" | [new](../protocol/examples/v0/client/SetJoinCode-new.json) [given](../protocol/examples/v0/client/SetJoinCode-given.json) |
| `AddBot` / `RemoveBot` | `seat` | "No seat left for a bot", seat errors | [add](../protocol/examples/v0/client/AddBot.json) [remove](../protocol/examples/v0/client/RemoveBot.json) |

**Lobby object.** The schema is `protocol/schema/v0/lobby.json`. Servers and clients write a few members
differently; both forms are part of v0, every implementation accepts both, and the examples test them:
- `JoinCode`: servers send `null` when there is no code; clients write `""`.
- `EndGameChoice`: servers send `null` before the first match; clients write `[]`.
- `MissingVariants` is written by clients only (computed client-side, §9.1). Clients write it back;
  servers ignore it.
- `RankedSeats[].Bot` is sent by extended servers; clients may drop it.
  `RankedSeats[].FavoriteArcher` may be written by clients (`null`); servers ignore it.
- `Mods: [CustomMod{Name, Data}]`. Entries in use: `Teuria.WiderSet {IsWide, Version}`, one entry
  `{Version}` per owner of a custom variant in use (§9.1), and, written by extended clients,
  `Hyperfold.Netplay {Ticks, Forecast, Delay}` (§9.6). What clients do with these entries: §9.1.

---
