# TF.Net protocol: TF.EX's network behaviour and wire format, as they are

TF.Net **invents nothing** (user, 11/12): it is the specification of what TF.EX and the matchmaking server
actually speak and do today, plus the conformance tests that check it. Reference: the TF.EX fork at
**9cd7261** and upstream TF.EX **v0.31.0** (d6ff59f); where the fork differs, it is said. Proposals for a
future protocol (Hello/caps, SessionAgreement, state schema digests, desync state machine, TFN peer channel,
mod declarations) were moved to `docs/proposals.md`: **not part of TF.Net, nothing implemented in TF.EX**.

Sources, read-only: matchmaking server `mm-tfnet/src` (fork of `tf-ex-matchmaking-server`, branch
`tfnet-m1`), TF.EX fork `src/network` (9cd7261 + this branch), ggrs-ffi / GGRS as TF.EX links them, and
Hyperfold `Hyperfold.Inner` / `Hyperfold.Outer/wwwroot` (for the Hyperfold-only messages TF.EX's servers
accept). Line numbers refer to those trees.

Contents:
0. Principles: one shared definition, rules, compatibility with current TF.EX
1. Layers and ownership
2. Connection, identity, keep-alive, version (`/ws`)
3. Lobbies
4. Matchmaking: Quick Play, Ranked, ratings
5. WebRTC signaling and ping measurement
6. Server relay (UDP and WebSocket control)
7. Match lifecycle, end-of-match votes, reports
8. Peer ↔ peer: GGRS
9. What TF.EX already does: lobby mods, desync-risk mods, game files, GGRS checksum and desync, match
   report, netplay settings, input flags
14. Compatibility with current TF.EX: requirements and checklist
15. Example and schema index

(Sections 10-13 were proposals; they are in `docs/proposals.md`, under the same numbers.)

---

## 0. Principles

### 0.1 One shared definition (`tfnet-protocol`)

Every server (our Rust matchmaking server, any future relay) and every client or peer (TF.EX, the browser
runtime's JS/Rust bridge, desktop) is checked against **one** description of the protocol. That description
is a folder, `protocol/`. It is byte-identical in the TF.EX fork and in the matchmaking server:

```
protocol/
  schema/v0/                 JSON Schema 2020-12 of TF.EX's wire format
    client.json              client -> server messages on /ws
    server.json              server -> client messages on /ws
    lobby.json               Lobby, Player, GameData, CustomMod, Series, SkinChunk, SeatStats
    signaling-request.json, signaling-event.json   matchbox signaling (/room, /ping_measurement)
    relay-event.json         relay control events (/relay/room)
    relay-udp.json           relay UDP datagrams, as test vectors
  examples/v0/               one JSON file per message case, plus examples/manifest.json
  conformance/validate_examples.py   checks every example against its schema
  proposals/                 NOT part of TF.Net (docs/proposals.md): v1 examples, schemas, vectors and
                             their generator; read by no test
```

`manifest.json` lists every example with its `direction`, its `version` (always `v0`), the server flavour
(`servers`: both / `hyperfold` / `official`) and, for each side, how that side must treat it:

| key | meaning | checked by |
|---|---|---|
| `rust: client` | deserializes into `ClientMsg` | `mm-tfnet/src/protocol_examples.rs` |
| `rust: client-unknown` | must **not** parse (unknown to this server: logged, ignored) | same |
| `rust: server` | deserializes into `ServerMsg` **and serializes back to the same JSON** | same |
| `rust: none` (server direction) | must not parse as a `ServerMsg` (official server only) | same |
| `rust: signaling-*`, `relay-*` | matchbox_protocol / `ConnectionEvent` / `relay::wire` round trip | same |
| `tfex: <class>` | TF.EX reads it with that class and writes back the same JSON, except `tfex_dropped` / `tfex_added` | `tests/ProtocolTests` |
| `tfex_tag_only` | TF.EX dispatches on the tag only (`IsServerMsg`) | same |

**Checking, not generation.** The wire format belongs to code that already exists: TF.EX's
DataContract/MessagePack classes, Hyperfold's raw JSON, and the server's serde enums. TF.Net does not generate
or replace them; it checks them. A message type missing on one side fails the test ("`ClientMsg` variants
without an example", "TF.EX message class without an example"), and a field mismatch fails the round trip.

**Where it lives.** A copied folder, pinned by commit, in the TF.EX fork and in the mm server;
`diff -r tfnet-m1/protocol mm-tfnet/protocol` must be empty. (A standalone `tfnet-protocol` repository is
possible later; nothing depends on it.)

### 0.2 Rules TF.EX and the server follow today

1. **Encoding.** On `/ws`, one WebSocket text frame carries one JSON message, encoded as a serde
   externally tagged enum, `{"MessageName": {fields}}`. Message fields are snake_case. `Lobby` and
   its children are PascalCase. A message without fields is written `{}` by the server and `[]` by
   TF.EX (see 2.4), and both sides must accept both.
2. **Unknown messages are ignored.** The server logs `Error receiving message` and continues
   (`ws_handler/matchmaking.rs:937-939`). TF.EX ignores tags it does not dispatch on
   (`MatchmakingService.HandleMessageContents`, which runs `IsServerMsg` checks one after the
   other).
3. **Unknown fields are ignored** on both sides. serde ignores them because no type uses
   `deny_unknown_fields`, and MessagePack's `keyAsPropertyName` and DataContract formatters skip
   members they do not know. The tests check this: `tfex_dropped` fields are dropped
   without error.
4. **New fields are optional.** A new field is read with `#[serde(default)]` in Rust and a
   default value in C#. It never changes the meaning of an existing field.

---

## 1. Layers and ownership

```
 TF.EX (peer implementation, unchanged): UI, MatchmakingService (/ws), NetplayManager (GGRS via ggrs-ffi),
        TF.State (capture/restore), MatchReport (/report)
                         │ speaks
 Wire format ........... /ws JSON, matchbox signaling, relay control + UDP, GGRS datagrams, /report
                         │ specified by
 TF.Net ................ docs/protocol.md + protocol/ (schemas, examples) + conformance tests
                         + src/tfnet/TF.Net: BCL-only records mirroring TF.EX's v0 models
                         + src/tfnet/TF.Net.TfEx: adapter TF.EX models <-> TF.Net records (tested both ways)
 Servers (Rust) ........ checked against the same examples (mm-tfnet/src/protocol_examples.rs)
```

TF.Net computes no state, runs no rollback, sends nothing and changes no behaviour. It describes.

---

## 2. Connection, identity, keep-alive, version: `GET /ws?version=X.Y.Z`

Transport: WebSocket. The server decodes with `axum-typed-websockets` `JsonCodec`
(`serde_json::from_slice` / `to_vec`). TF.EX connects to `{server}/ws?version={TF.EX version}`
(`MatchmakingService.cs:29`). In the browser, `MmSocket` goes through the page's `ws_bridge`.

All HTTP routes refuse a request that has an `Origin` header with **403** (`refuse_browsers`,
`ws_handler/mod.rs`, applied in `lib.rs:189`). This is why browsers reach the official server
only through the page's bridge or a server with an allowed origin.

| Order | Direction | Message | Notes |
|---|---|---|---|
| 0 | C→S | HTTP upgrade `?version=` | missing version while a minimum is set → **426**; older → upgrade, then `UpdateRequired` + close (`matchmaking.rs:49-71,144-151`). Draining server → **404**. Same IP already connected → closed at once (`matchmaking.rs:166-170`). |
| 1 | S→C | `UpdateRequired{version}` | only for outdated clients ([example](../protocol/examples/v0/server/UpdateRequired.json)) |
| 2 | C→S | `Identify{player_id,name}` | `player_id` ∈ `steam:…`, `local:…`, `hf:NAME#secret6` (≤ 64 chars, `identity.rs:28`); otherwise refused in the log only, and the client stays unidentified ([example](../protocol/examples/v0/client/Identify.json)) |
| every 3 s | S→C | `KeepAlive{}` | `KEEP_ALIVE_INTERVAL = 3` (`constants.rs`) |
| reply | C→S | `KeepAlive{}` | TF.EX echoes the frame unchanged (`MatchmakingService.cs:696-700`); 6 missed → `timeout` disconnect (`KEEP_ALIVE_MAX_MISSED`, `state/client.rs:63-69`) |
| any | S→C | `Notice{text}` | server drain/update (`state/drain.rs:117`), shown as a notification |

On disconnect, the server removes the client from queues and lobbies. A keep-alive `timeout`
counts as `Departure::Disconnected` (ranked loss rules), and a clean close as `Left`
(`matchmaking.rs:1001-1050`).

### 2.4 Empty messages (finding of the conformance test)

TF.EX serializes field-less DataContract classes as **`[]`**: `{"GetLobbies":[]}`,
`{"StartLobbyChoice":[]}`, and so on (MessagePack fixarray 0 converted to JSON). The server
accepts this because serde reads a struct variant from a JSON sequence when it parses from bytes
(`from_slice`, the codec's path). `serde_json::from_value` refuses it. The Rust test therefore
parses examples from the frame bytes (`protocol_examples.rs`). The schema allows `{}` and `[]` for
every field-less message. TF.EX also **cannot read `{}`** into its empty classes ("Unexpected
msgpack code 128 (fixmap)"). It never needs to, because it dispatches field-less server messages
on their tag only. That restriction must stay true: see the checklist in section 14.

---

## 3. Lobbies (on `/ws`)

| Message | Dir | Fields | Answer / effect | Examples |
|---|---|---|---|---|
| `GetLobbies` | C→S | — | `GetLobbiesResponse{lobbies}` (visible lobbies only) | [c](../protocol/examples/v0/client/GetLobbies.json) [s](../protocol/examples/v0/server/GetLobbiesResponse.json) |
| `CreateLobby` | C→S | `lobby: Lobby`, `local_players` (default 1) | leaves queues and stale lobbies, then `CreateLobbyResponse{success,message,lobby}` | [c](../protocol/examples/v0/client/CreateLobby.json) [ok](../protocol/examples/v0/server/CreateLobbyResponse.json) [refused](../protocol/examples/v0/server/CreateLobbyResponse-refused.json) |
| `JoinLobby` | C→S | `room_id`, `name`, `is_player`, `local_players` | `JoinLobbyResponse{success,message,room_peer_id,lobby}`, then `LobbyUpdate` to all; a spectator also triggers `SpectatorJoined` to the host | [c](../protocol/examples/v0/client/JoinLobby.json) [ok](../protocol/examples/v0/server/JoinLobbyResponse.json) [full](../protocol/examples/v0/server/JoinLobbyResponse-full.json) |
| `JoinPrivate` | C→S | `code` (5 chars from `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`, `state/codes.rs`), `name`, `is_player`, `local_players` | `PrivateJoinResult{…}` (same fields); 3 s cooldown between attempts | [c](../protocol/examples/v0/client/JoinPrivate.json) [ok](../protocol/examples/v0/server/PrivateJoinResult.json) [bad code](../protocol/examples/v0/server/PrivateJoinResult-invalid.json) |
| `UpdatePlayer` | C→S | `player: Player` | `LobbyUpdate` to all; may start a series game | [c](../protocol/examples/v0/client/UpdatePlayer.json) |
| `UpdateLobbySettings` | C→S | `max_players`, `game_data`, `mods: [CustomMod]` | host only; `LobbyUpdate` | [c](../protocol/examples/v0/client/UpdateLobbySettings.json) |
| `LeaveLobby` | C→S | `link_lost` (default false) | `LeaveLobbyResponse{success,message}`; `link_lost` = game link lost (`Departure::LinkLost`) | [c](../protocol/examples/v0/client/LeaveLobby.json) [s](../protocol/examples/v0/server/LeaveLobbyResponse.json) |
| `LobbyUpdate` | S→C | `lobby` | full lobby after every change | [s](../protocol/examples/v0/server/LobbyUpdate.json) [series](../protocol/examples/v0/server/LobbyUpdate-series.json) [votes](../protocol/examples/v0/server/LobbyUpdate-end-game-votes.json) |
| `KickedFromLobby` | S→C | `reason` | texts: `"The lobby leader removed you from the lobby"`, `"The lobby leader left"` (`host_controls.rs:12-14`), `"Connection failed, check your firewall"` (`connectivity.rs:17`), `"Server updated, try again"` (`constants.rs:66`) | [s](../protocol/examples/v0/server/KickedFromLobby.json) |
| `SpectatorJoined` | S→C | `room_peer_id` | to the host, which adds the late spectator to its session | [s](../protocol/examples/v0/server/SpectatorJoined.json) |
| `SkinChunk` | C→S / S→C | `chunk{bundle_id,custom_archer_id,chunk_index,chunk_count,data(base64)}`, S→C adds `from` | relayed to the lobby, size-limited (`broadcast.rs:137`) | [c](../protocol/examples/v0/client/SkinChunk.json) [s](../protocol/examples/v0/server/SkinChunk.json) |

**Host controls (Hyperfold servers only).** Each one answers with a `LobbyUpdate`, or logs a
refusal and sends nothing back.

| Message | Fields | Refusals (log text) | Sender today |
|---|---|---|---|
| `SetHostEditing` | `editing` | "Only the host can do that", "Ranked lobbies can't change" | TF.EX fork class |
| `SetSeatClosed` | `seat`, `closed` | + "Lobby already started", "No seat N", "Seat N is taken" | TF.EX fork class |
| `KickSeat` | `seat` | + "The host can't kick itself" | TF.EX fork class |
| `GiveCrown` | `seat` | + "Already the host", "No main player on that device" | Hyperfold raw JSON |
| `SetVisibility` | `visibility` ∈ `public`/`private`/`off` | "This lobby's visibility can't change", "Unknown visibility X" | Hyperfold raw JSON |
| `SetJoinCode` | `code?` (absent = new random code) | "Codes use 5 letters or digits, without I, O, 0 or 1", "That code is taken", "This lobby has no code" | Hyperfold raw JSON |
| `AddBot` / `RemoveBot` | `seat` | "No seat left for a bot", seat errors | Hyperfold raw JSON |

**Lobby object.** The schema is `protocol/schema/v0/lobby.json`. A few differences are part of v0
and are tested:
- `JoinCode`: the server sends `null` when there is no code. TF.EX writes `""`.
- `EndGameChoice`: the server sends `null` before the first match. TF.EX writes `[]`.
- `MissingVariants` exists only in TF.EX (client-side computation). TF.EX writes it back, and the server ignores it.
- `RankedSeats[].Bot` is sent by the server and dropped by TF.EX.
  `RankedSeats[].FavoriteArcher` is written by TF.EX (`null`) and unknown to the server.
- `Mods: [CustomMod{Name, Data}]`. Today it carries `Teuria.WiderSet {IsWide, Version}`
  (`MainMenu.cs:2204-2212`), the owners of the custom variants in use `{Version}`
  (`MainMenu.cs:2215-2236`), and Hyperfold's `Hyperfold.Netplay {Ticks, Forecast, Delay}`
  (`MainMenu.cs:2215-2236`), and Hyperfold's `Hyperfold.Netplay {Ticks, Forecast, Delay}`
  (`NetplaySettings.cs:97-107`). What TF.EX does with these entries: §9.1.

---

## 4. Matchmaking: Quick Play, Ranked, ratings

| Message | Dir | Fields | Notes | Examples |
|---|---|---|---|---|
| `EnterQuickPlay` | C→S | `name`, `is_wide`, `local_players`, `opponents` (`humans` default, `bots`, `any`, `bot:R` with R ∈ 1200/1500/1800) | TF.EX's class has no `opponents`, so Hyperfold sends it as raw JSON (`QuickMatchScreen.cs:220`) | [TF.EX](../protocol/examples/v0/client/EnterQuickPlay.json) [Hyperfold](../protocol/examples/v0/client/EnterQuickPlay-opponents.json) |
| `QuickPlayStatus` | S→C | `queued`, `searching_standard`, `searching_wide`, `message` | answer to enter/exit; `queued:false` + `message` = refusal | [ok](../protocol/examples/v0/server/QuickPlayStatus.json) [refused](../protocol/examples/v0/server/QuickPlayStatus-refused.json) |
| `QuickPlayMatchFound` | S→C | `lobby`, `room_peer_id` | to both paired players, or at once for bots; the bot = a `Player` named `BOT` with the host's `RoomPeerId` and next `LocalIndex` | [bot](../protocol/examples/v0/server/QuickPlayMatchFound-bot.json) |
| `ExitQuickPlay` | C→S | — | answered with `QuickPlayStatus{queued:false}` | [c](../protocol/examples/v0/client/ExitQuickPlay.json) |
| `EnterRanked` / `ExitRanked` | C→S | `name`, `is_wide` | on our server always `RankedStatus{queued:false, message:"RANKED IS NOT AVAILABLE ON THIS SERVER"}` (`ranking.rs:16`) | [s](../protocol/examples/v0/server/RankedStatus-unavailable.json) |
| `RankedMatchFound`, `RankedReady` | S→C | `lobby`, `room_peer_id` / — | declared in `ServerMsg` but sent by the official server only | [s](../protocol/examples/v0/server/RankedMatchFound.json) |
| `RankedAccept`, `RankedNoContestOffer`, `RankedNoContestAccept`, `RankedPingReport{rtt,spike,loss_percent,samples}` | C→S | | **official server only**: unknown here, so ignored (tested as `client-unknown`) | [ping](../protocol/examples/v0/client/RankedPingReport.json) |
| `RankedConfirm{seconds,is_decline_free}`, `RankedNoContestOffered{seconds}` | S→C | | **official server only**: no `ServerMsg` variant here | [s](../protocol/examples/v0/server/RankedConfirm.json) |
| `GetLeaderboard` → `Leaderboard{entries,own,around,total}` | C→S/S→C | entry `{rank,name,rating,matches,provisional}` | 2 s cooldown; TF.EX drops `provisional` | [s](../protocol/examples/v0/server/Leaderboard.json) |
| `GetPlayerProfile{rank?}` → `PlayerProfile{rank,profile}` | C→S/S→C | profile flattened (`msg.rs:286-299`) | 250 ms cooldown; `profile:null` if unidentified; TF.EX drops `provisional`, `matches` | [s](../protocol/examples/v0/server/PlayerProfile.json) |

Ratings (Glicko-2, tau 0.5, start 1500/350/0.06, provisional below 10 rated matches; only
`QuickPlay` lobbies whose `MatchEnded` reports agree) are described in
`mm-tfnet/docs/hyperfold-quickplay.md`. On the wire they appear as `Lobby.RankedSeats
[{Seat,Rating,Provisional,Delta,Bot}]`, filled just before `StartLobby` and after a rated result.

---

## 5. WebRTC signaling and ping measurement

| Endpoint | Purpose |
|---|---|
| `GET /room/:room_id?peer=<uuid>&next=<n>` | matchbox signaling for the match session |
| `GET /ping_measurement/:room_id?peer=<uuid>` | separate signaling room used only to measure ping between lobby members before the match |

Admission: `peer` must be the `room_peer_id` that the server gave this client for this room.
Otherwise the response is **404** (`ws_handler/mod.rs is_room_peer_known`, tested there). A peer
whose matchmaking client leaves the room is disconnected within 3 s
(`signaling.rs` loop task).

Messages follow `matchbox_protocol` 0.15 with JSON (`JsonPeerRequest` / `JsonPeerEvent`):

| Dir | Message | Example |
|---|---|---|
| C→S | `"KeepAlive"` (a bare JSON string) | [ex](../protocol/examples/v0/signaling/request-KeepAlive.json) |
| C→S | `{"Signal":{"receiver":uuid,"data":…}}`, where `data` is opaque to the server; matchbox_socket and `matchbox.js` use `{"Offer":sdp}`, `{"Answer":sdp}`, `{"IceCandidate":json-string or "null"}` | [offer](../protocol/examples/v0/signaling/request-Signal-offer.json) [ice](../protocol/examples/v0/signaling/request-Signal-ice.json) |
| S→C | `{"IdAssigned":uuid}` (first event, = the requested `peer`) | [ex](../protocol/examples/v0/signaling/event-IdAssigned.json) |
| S→C | `{"NewPeer":uuid}` (to peers already in the room: they become offerers) | [ex](../protocol/examples/v0/signaling/event-NewPeer.json) |
| S→C | `{"PeerLeft":uuid}` | [ex](../protocol/examples/v0/signaling/event-PeerLeft.json) |
| S→C | `{"Signal":{"sender":uuid,"data":…}}` | [ex](../protocol/examples/v0/signaling/event-Signal-answer.json) |

A signal to an unknown receiver is dropped with a log entry. After signaling, `PeerMeasured
{room_peer_id}` (C→S on `/ws`) tells the server that a peer pair was reached (connectivity check,
`state/connectivity.rs`).

ICE servers: desktop uses matchbox_socket defaults. The page uses `matchbox.js`, with Google STUN
by default and Hyperfold's TURN (`hyperfoldIce`) when the matchmaking host is the page's own host
(`rtc.js:68`). The data channel is `id 0`, `matchbox_socket_0`, negotiated, unordered, and has no
retransmits (`matchbox.js:3,102`).

---

## 6. Server relay

Used when two peers cannot reach each other directly. The server decides
(`Lobby.RelayedPairs`, `IsCheckingConnections`, `state/connectivity.rs`).

**Control: `GET /relay/room/:room_id?peer=<uuid>`** (also `/relay/ping_measurement/:room_id`).
Admission is the same as for signaling, and the response is 404 when the relay is disabled.
Server → client events are JSON text (`relay/mod.rs:40-47` `ConnectionEvent`):

| Event | Meaning | Example |
|---|---|---|
| `Welcome{token:u64, udp_port}` | your secret relay token and the UDP port to use | [ex](../protocol/examples/v0/relay/event-Welcome.json) |
| `UdpConfirmed{}` | the server received your UDP HELLO | [ex](../protocol/examples/v0/relay/event-UdpConfirmed.json) |
| `PeerConnected{peer, id:u8}` | `peer` is reachable through the relay as destination `id` | [ex](../protocol/examples/v0/relay/event-PeerConnected.json) |
| `PeerDisconnected{peer}` | | [ex](../protocol/examples/v0/relay/event-PeerDisconnected.json) |
| `SpectatorsFull{}` | refusal: the room already has 2 relayed spectators (`MAX_RELAYED_SPECTATORS`), and the socket closes | [ex](../protocol/examples/v0/relay/event-SpectatorsFull.json) |

**Data: UDP** on `udp_port` (default 4537), binary format from `relay/wire.rs`:

| Datagram | Bytes | Example |
|---|---|---|
| client → relay HELLO | `[0x01][token u64 LE]` | [ex](../protocol/examples/v0/relay/udp-hello.json) |
| client → relay GAME | `[0x02][token u64 LE][dst u8][payload…]` | [ex](../protocol/examples/v0/relay/udp-game-upstream.json) |
| relay → client GAME | `[0x02][src u8][payload…]` | [ex](../protocol/examples/v0/relay/udp-game-downstream.json) |
| relay → relay PORT_CHECK | `[0x03][check id u64 LE][port u16 LE]` | (internal: public port detection) |

Drops are counted by reason (`Malformed`, `UnknownToken`, `RateLimited`, `NoDestination`,
`SendFailed`). The payload is GGRS's datagram, opaque to the relay.

**Browsers.** A page cannot send UDP, so on our servers browsers use WebRTC with Hyperfold's TURN.
The official server's relay is UDP-only, so browsers cannot use it.

---

## 7. Match lifecycle, end-of-match votes, reports

Today's order:

```
host: StartLobbyChoice ──► server: checks (host, ≥2 devices, connections checked, series)
                           ──► LobbyUpdate (series only) ──► StartLobby{} to every member
every peer: signaling /room ──► GGRS session ──► match …
every device: MatchEnded{winner_seat, frame, checksum, scores, stats, tower}
server: compares reports (finalize_match_reports), starts the end-of-match countdown (15 s, 10 s ranked)
players: RematchLobbyChoice | ArcherSelectChoice | SeriesContinueChoice | SeriesPickMap{map_id}
server: votes in Lobby.EndGameChoice[{RoomPeerId, Choice: Rematch|Archer|Continue}]
        ──► RematchLobby{} | ArcherSelectLobby{} | SeriesLobby{} to the remaining members
```

- `StartLobbyChoice` refusals are logged only: "Only the host can start the lobby", "Lobby already
  started", "Waiting for another player", "Connections are still being checked", "Ranked matches
  start automatically", "Series already running" (`state/mod.rs:885-918`). Quick Play starts on
  its own when every player is ready (with a 5 s grace period, none for bot matches).
- `MatchEnded` ([full](../protocol/examples/v0/client/MatchEnded.json),
  [lockstep](../protocol/examples/v0/client/MatchEnded-lockstep-null-checksum.json),
  [bot](../protocol/examples/v0/client/MatchEnded-bot.json)). `checksum` = SHA-256 hex of the last
  captured state (`MatchmakingService.cs:505-523`). In lockstep no state is captured, so it is
  `null`. The server compares checksums only when both reports carry the same `frame`, and treats
  `null` as agreeing (`match_report.rs:203-221`). A disagreement is logged (`warn!`). In a series,
  a result mismatch aborts with `"RESULT MISMATCH"`. A `MatchEnded` without `winner_seat` only
  starts the countdown.
- End-of-match votes are resolved by `end_game.rs:79-199`: everyone voted, the host chose Archer,
  or the countdown forced it. With all Rematch votes the result is `RematchLobby`, otherwise
  `ArcherSelectLobby`. Undecided players are dropped from the lobby.
- Reports: `POST /report?group=&name=&kind=desync|disconnect|crash` with a zip body (≤ 32 MiB,
  `reports.rs`). Answers: 201, 400 (empty group/name/body), 404 (disabled), 507 (storage full).
- Rejoin today: only as a spectator (`JoinLobby{is_player:false}` → `SpectatorJoined` to the
  host, which adds a late spectator to GGRS).
- TF.EX's side of `MatchEnded` (what `checksum` and `frame` are exactly) and of `/report` (when a `desync`
  or `disconnect` report is sent): §9.4, §9.5.

---

## 8. Peer ↔ peer

### 8.1 GGRS

GGRS datagrams (fork of `ggrs`, inside ggrs-ffi) are opaque to TF.Net and the servers:
`SyncRequest/SyncReply`, `Input{start_frame, ack_frame, bytes}` (delta-compressed),
`InputAck`, `QualityReport/QualityReply` (ping, frame advantage), `ChecksumReport{frame,
checksum:u128}`, and `KeepAlive`, behind a per-session `magic: u16`. They travel on WebRTC channel
`id 0` (unordered, no retransmits) or through the UDP relay as the GAME payload.

The per-frame input is TF.EX's `Input` struct (`Models/Input.cs`): `jump_check`, `jump_pressed`,
`shoot_check`, `shoot_pressed`, `alt_shoot_check`, `alt_shoot_pressed`, `dodge_check`,
`dodge_pressed`, `arrow_pressed`, `move_x`, `move_y`, `aim_axis{X,Y}`, `aim_right_axis{X,Y}`,
`disconnected`. The fork carries host flags in bits 1-7 of `arrow_pressed` (§9.7).

Disconnects: GGRS raises `NetworkInterrupted`, then `Disconnected` (ggrs-ffi's session disconnect timeout,
15 s, `neplay.rs:204`); `CONNECTION_TIMEOUT_MS = 30000` (`Constants.cs:15`) bounds the initial
synchronization and the wait for peers (`NetplayManager.cs:287`, ggrs-ffi `connection_timeout`). Checksums
and desync detection: §9.4.

There is no other peer-to-peer channel in TF.EX.

---

## 9. What TF.EX already does: mods, desync, match report, netplay settings

This section specifies TF.EX's own mechanisms, as they are. Nothing here is new: each rule is read from
the code. Line numbers are those of the TF.EX fork at 9cd7261; upstream v0.31.0 (d6ff59f) has the same
logic at nearby lines (the fork's 28 commits move code in `MainMenu.cs` and `MatchmakingService.cs` but do
not change these rules), except the two items marked *fork only*. Native side: ggrs-ffi
(`Fcornaire/ggrs-ffi` 2f8a45a) and its GGRS fork (`Fcornaire/ggrs` c510c22). ggrs-ffi has no committed
`Cargo.lock` (its `core/Cargo.toml` asks for branch `develop`); c510c22 is the commit inside the binaries
TF.EX 0.31.0 ships (`Unmanaged/linux-x64/libggrs_ffi.so` and `win-x64/ggrs_ffi.dll` carry the Cargo
checkout path `git/checkouts/ggrs-…/c510c22`), with `matchbox_socket` 0.15.0. Paths are relative to `src/network/` unless they start with `src/state/`, `ggrs-ffi/` or
`ggrs/`. Proposed replacements are in `docs/proposals.md` and are not part of TF.Net.

### 9.1 Lobby mods (`Lobby.Mods`, `CustomMod`)

- **Model.** `Lobby.Mods: ICollection<CustomMod>` (`TF.EX.Domain/Models/WebSocket/Lobby.cs:24`);
  `CustomMod{Name: string, Data: Dictionary<string,string>}` with the one well-known key
  `CustomMod.VersionKey = "Version"` (`Lobby.cs:281-286`). On the wire: `"Mods":[{"Name":…,"Data":{…}}]`
  inside the PascalCase lobby object, sent in `CreateLobby` (whole lobby) and `UpdateLobbySettings{mods}`.
  The server stores and relays it unchanged.
- **What the host writes** (`TF.EX.Patchs/Scene/MainMenu.cs`): when creating the lobby (`:730`, `:744`) and
  when editing it (`:673-674`), in this order:
  1. `CatalogLobbyMods` (`:2215-2237`): the list is cleared, then one entry per **owner of an enabled custom
     variant** (a variant key `Owner/Title` whose title is enabled; owner = text before the first `/`),
     `Data = {"Version": <owner's loaded FortRise version, or "">}` (version from
     `ModCollections.GetVersion`, `TF.EX.Core/Api/ModCollections.cs:33-40`: the loaded mod whose
     `meta.json` name matches, case-insensitive).
  2. `AddWiderSetLobbyMod` (`:2195-2213`): only when Teuria.WiderSet's API resolves, one entry
     `Name = "Teuria.WiderSet"`, `Data = {"IsWide": "True"|"False", "Version": <version or "">}`.
  No other mod is listed by TF.EX. (Hyperfold adds its own `Hyperfold.Netplay` entry, §3.)
- **What a joiner does with it.**
  - Before joining (`EvaluateLobbyCompatibility`, `MainMenu.cs:1530-1564`, called at `:1499`; the lobby
    list does the same at `:2060-2095` to grey out lobbies): for the `Teuria.WiderSet` entry,
    `WiderSetModApiData.CanUseWiderSet` (`TF.EX.Common/Interop/IWiderSetModApi.cs:14-52`) refuses with
    `"WIDERSET MOD MISSING VALUE"`, `"WIDERSET MOD REQUIRED"`, `"WIDERSET MOD ON WIDE REQUIRED"` or
    `"WIDERSET MOD NOT WIDE REQUIRED"`; a lobby without mods refuses a wide joiner with
    `"WIDERSET MOD ON OFF REQUIRED"` (`:1551`). Then every variant title of `GameData.Variants` must exist
    locally, otherwise `"MISSING CUSTOM VARIANTS"` (`:1560`; `Lobby.MissingVariants` holds the missing ones).
    These are the only **refusals** TF.EX derives from mods.
  - After joining (`NotifyOnVersionMismatch`, `MainMenu.cs:2239-2261`, called at `:2341`): every entry with
    a non-empty `Version` whose mod is loaded here with another version is listed as
    `"<short name> <local> (HOST <host>)"`; the first one (+ `" +N MORE"`) is shown as a notification
    `"… - MAY NOT WORK"`. An entry whose mod is not loaded here is skipped. **Nothing is refused.**
- **Not compared:** any mod that is neither a variant owner nor WiderSet, DLLs, game files (see 9.3).

### 9.2 Desync-risk mods (`ModCollections.GetDesyncRiskMods`): local only

`TF.EX.Core/Api/ModCollections.cs:57-99`. Over every loaded FortRise mod (`Interop.LoadedMods`), a mod is
**exempt** when (`:66-71`): it has no DLL (`meta.DLL` empty), or it is netplay-safe by name (`:50-55`:
`FortRise`, `FortRise.*`, or `NetplaySafeMods` `:16-23` = `TF.EX`, `TF.State`, `TF.Replay`,
`TF.InputDisplayer`, `Teuria.WiderSet`), or it registered state events with TF.State
(`ITfStateApi.HasStateEvents(name)`, `src/state/TF.State.Domain/Services/APIManager.cs:38`; a mod registers
with `RegisterStateEvents(modName, key, save, load)`, `:52`). Exemption then spreads to every dependency and
optional dependency of an exempt mod, until stable (`:73-92`). The rest, by name, are the risk mods.

Use: once, on entering the netplay menu, `WarnAboutDesyncRiskMods` (`TF.EX.Patchs/Engine/TFGame.cs:650-673`,
called at `:642`) logs `Mods with desync risk in netplay: …` and shows `"NON-COSMETIC MODS CAN DESYNC
NETPLAY"` + `"DETECTED: …"`. **Nothing is sent on the wire, nothing is compared between peers.**

### 9.3 Game files and platform (`Player.HaveModifiedGameFiles`, `Player.Platform`)

- `Player.HaveModifiedGameFiles` (`Lobby.cs:242`) = `GameFilesIntegrity.IsModified`
  (`TF.EX.Domain/Utils/GameFilesIntegrity.cs:16-18`: a scan of the game folder, **Windows only**; on other
  OSes the list is empty, so `false`). `Player.Platform` (`Lobby.cs:244`) = `"Windows"`, `"Linux"`,
  `"macOS"` or `"Unknown"` (`TF.EX.Domain/Utils/Platform.cs:5-9`). Both are written on every `UpdatePlayer`
  (`TF.EX.Domain/Services/MatchmakingService.cs:468-472`) and on the host's own player at lobby creation
  (`MainMenu.cs:741-742`).
- Use, local warnings only: on the lobby screen, once per other player, `"<NAME> HAS MODIFIED GAME FILES -
  NETPLAY MAY DESYNC"` and `"<NAME> IS PLAYING ON <PLATFORM> - NETPLAY MAY DESYNC"` when it differs from
  ours (`MatchmakingService.cs:1811-1822`); the same two reasons again at match start
  (`ShowMatchStartWarnings`, `:2641-2678`, called from `TF.EX.Patchs/Scene/Level.cs:228`); and our own
  `"YOUR GAME FILES ARE MODIFIED - NETPLAY MAY DESYNC"` in the netplay menu (`TFGame.cs:675-686`).
  **Nothing is refused.**

### 9.4 In-match desync detection: the GGRS checksum

- **What is checksummed.** At each GGRS `SaveGameState` request TF.EX captures the state with TF.State
  (`TFGame.cs:776-783`: `ExFlags.CurrentFrame = netplay_current_frame()`, `captured =
  StateApi.Current.CaptureGameState()`, kept in `ExFlags.LastCapturedState`) and hands the bytes, as they
  are, to ggrs-ffi (`NetplayManager.SaveGameState`, `TF.EX.Domain/Services/NetplayManager.cs:707-720`).
  ggrs-ffi computes the checksum (`ggrs-ffi/core/src/neplay.rs:852-866`): **Fletcher-16** (`:1103-1113`:
  `sum1 = (sum1 + byte) % 255`, `sum2 = (sum2 + sum1) % 255`, result `(sum2 << 8) | sum1`) over
  `bincode::serialize` of the state bytes (bincode 1.3 encodes a `Vec<u8>` as its u64 little-endian length
  followed by the bytes), widened to `u128`.
- **When it is exchanged.** The session is built with `DesyncDetection::On { interval: 120 × fps / 60 }`
  (`neplay.rs:35`, `:209-211`; at TF.EX's `NETPLAY_FPS = 240`, every 480 ticks = 2 s of game). GGRS
  (`ggrs/src/sessions/p2p_session.rs:1405-1446`) sends, once a saved frame at or after the next interval is
  confirmed, a `ChecksumReport{checksum: u128, frame}` (`ggrs/src/network/messages.rs:111-114`) to every
  remote, and compares each received report with its own checksum of that frame once the frame is confirmed
  (`:1370-1400`). A difference raises `GgrsEvent::DesyncDetected{frame, local_checksum, remote_checksum,
  addr}`.
- **What TF.EX does on `DesyncDetected`.** ggrs-ffi turns it into the event string `"DesyncDetected from
  <addr> at frame <F> , local checksum <L> , remote checksum <R>"` (`ggrs-ffi/core/src/session.rs:93-100`,
  `:240-247`). TF.EX logs it as a warning and calls `MatchReport.MarkDesync()`
  (`NetplayManager.cs:478-482`). **The match goes on**: nothing is resynchronized, aborted or sent to the
  server at that moment. When the match's replay is exported, a marked match uploads a report
  `POST /report?group=…&name=…&kind=desync` (`TF.EX.Domain/MatchReport.cs:39-46`, `:90-104`; `kind` is
  `desync` if marked, else `disconnect` when the match has no winner, else nothing; `crash` from
  `OnCrash`; the group = sorted player names, set by `MatchReport.Begin`,
  `TF.EX.Core/RoundLogic/NetplayRoundLogic.cs:119`).
- **Sync test mode** (local test of determinism, not netplay): GGRS's `SyncTestSession` resimulates and
  returns `MismatchedChecksum` ("Detected checksum mismatch during rollback on frame …",
  `ggrs/src/error.rs:72-78`), which ggrs-ffi passes on as `"GGRSError : …"` (`neplay.rs:757-760`).
  TF.EX (`NetplayManager.cs:538-583`) then compares the stored states of that frame field by field
  (`SyncTestUtilsService.Compare`, `TF.State`'s `CompareStates`) and, in test mode, logs `Sync test desync
  detected`, plays `ui_invalid` and returns to the title (`:551-568`). The non-test branch of the same
  code (`Cross-peer desync detected`, back to the netplay menu, notification `"DESYNC DETECTED - match
  ended"`, `:571-583`) is reached only if a P2P session ever returned that error; in a P2P session GGRS
  reports a desync through the event above, not through this error.

### 9.5 End-of-match report: `MatchEnded.checksum` and `frame`

`MatchmakingService.SendMatchEnded` (`MatchmakingService.cs:505-523`, from `NotifyMatchEnded` `:2778-2788`,
once per match): `winner_seat`, `frame = ExFlags.CurrentFrame` (the frame of the last `SaveGameState`
request), `checksum = LastStateChecksum()` (`:546-553`) = **SHA-256 of `ExFlags.LastCapturedState`, as
uppercase hex** (`Convert.ToHexString`, 64 characters), or `null` when no state was captured (lockstep:
TF.State captures nothing), `scores`, `stats`, `tower`. *Fork only:* the co-op end (`NotifyCoopEnded`,
`:2762-2776`) sends `MatchEnded{frame}` only. The server compares the reports as described in §7
(`match_report.rs`): checksums only at equal `frame`, `null` agrees with anything, a difference is logged.
TF.EX itself never compares checksums from `MatchEnded`.

### 9.6 Netplay settings TF.EX really sends and uses

- **Input delay** is the only netplay setting on the wire. `Player.InputDelay: int?` (`Lobby.cs:246`),
  in **GGRS frames at 240/s**, written on every `UpdatePlayer` as `GetEffectiveInputDelay()`
  (`MatchmakingService.cs:472`; `NetplayManager.cs:934`: the session value if one was set, else
  `NetplayPreferences.InputDelayFrames` = `ToFrames(InputDelay ms)` = `ceil(ms × 240 / 1000)`,
  `TF.EX.Domain/Models/NetplayPreferences.cs:28,39,41`; default 20 ms → 5 frames).
  In a series lobby the host's value wins: `Lobby.SeriesInputDelay` (`Lobby.cs:92`) =
  the host player's `InputDelay`; the session uses it when set (`NetplayManager.cs:155`). Otherwise each
  peer uses its own value: input delays are **not** agreed between peers.
- **Local only, never sent:** `MaxInputDelay` (`NetplayManager.cs:156`: `ToFrames(332 ms)` = 80 frames,
  `NetplayPreferences.cs:19`), `Fps = NETPLAY_FPS = 240` (`Models/Constants.cs:8`, `GGRSConfig.cs:7`),
  `MAX_PREDICTION_FRAMES = 15` (`Constants.cs:10`), `ConnectionTimeoutMs = 30000` (`Constants.cs:15`,
  `GGRSConfig.cs:8`). ggrs-ffi fixes the rest when it builds the session (`neplay.rs:193-211`, with
  `scale(n) = n × fps / 60`): prediction window `scale(15)` = 60 ticks, rollback window `scale(45)`,
  disconnect timeout 15 s, max frames behind `scale(50)`, catch-up speed `scale(4)`, desync interval §9.4.
  Every peer runs the same build, so these agree by construction, not by negotiation.
- Hyperfold's `Hyperfold.Netplay {Ticks, Forecast, Delay}` lobby entry (§3) is Hyperfold's, not TF.EX's:
  TF.EX carries it in `Lobby.Mods` like any entry; it has no `Version` key, so `NotifyOnVersionMismatch`
  skips it, and TF.EX reads nothing else from it.

### 9.7 Peer input flags (*fork only*)

The fork sends host UI flags in bits 1-7 of `Input.arrow_pressed` (`TF.EX.Patchs/Engine/TFGame.cs:741-743`,
`HostUi.InputFlags`, `TF.EX.Domain/Context/HostUi.cs:33`) and reads bit 0 only as the arrow button
(`TF.EX.Domain/Models/Input.cs:139`). Upstream v0.31.0 reads `arrow_pressed` as a bool; a fork peer and an
upstream peer must therefore not play together while flags are set. TF.EX has no capability exchange that
would detect this.

---

## 14. Compatibility with current TF.EX (hard requirement)

TF.Net is **exactly** what the current TF.EX sends, receives and does: our fork 9cd7261 and upstream v0.31.0.
The fork adds only the host-control classes (`HostControlMessages.cs`), the co-op `MatchEnded{frame}` and
the input flags of §9.7, and does not change any shared message. Where TF.Net's description and TF.EX
differ, TF.EX wins and the description is fixed.

Checklist (✔ = checked by a test in this branch):

- ✔ Every v0 example with a TF.EX class round-trips through that class with TF.EX's serializer
  (MessagePack → `ConvertToJson`; `ConvertFromJson` → `Deserialize`): `tests/ProtocolTests`
  (75 checks, 48/51 classes; the 3 others are never used on the wire).
- ✔ Every TF.EX message class has an example (or is listed as unused, with the reason).
- ✔ Every `ClientMsg` and `ServerMsg` variant of our server has an example, and server messages
  serialize back byte-for-byte: `mm-tfnet/src/protocol_examples.rs`.
- ✔ Differences resolved in favour of TF.EX's wire format and recorded in the manifest:
  `[]` for empty messages; `JoinCode ""` vs `null`; `EndGameChoice []` vs `null`;
  `MissingVariants` and `RankedSeats[].FavoriteArcher` written by TF.EX;
  `RankedSeats[].Bot`, `Leaderboard.*.provisional`, `PlayerProfile.profile.{provisional,matches}`
  and `EnterQuickPlay.opponents` dropped by TF.EX.
- ✔ Field-less server messages are dispatched by TF.EX on their tag only (`tfex_tag_only`), so
  TF.EX never has to read `{}`. **Rule:** a server must never give a field-less message a form
  that TF.EX would deserialize.
- ✔ `protocol/examples` holds only v0 (TF.EX's wire format): `tests/ProtocolTests` and `tests/TF.Net.Tests`
  fail on any other version; `protocol/proposals/` is read by no test.
- ✔ TF.Net's v0 records write every v0 example back unchanged (`tests/TF.Net.Tests`), and the adapter maps
  TF.EX's models to them and back (`tests/TF.Net.TfEx.Tests`, with TF.EX's own serializer).
- ✔ TF.Net references only the BCL (`tests/TF.Net.Tests`, dependency checks).

---

## 15. Example and schema index

`protocol/examples/manifest.json` is the index (88 examples: 41 client, 32 server, 7 signaling, 8 relay).
Run:

```sh
python3 -I protocol/conformance/validate_examples.py protocol            # schemas (jsonschema ≥ 4.18)
# Rust (mm-tfnet), as on cloudphone-deploy:
docker run --rm -v $PWD:/src -w /src -e CARGO_TARGET_DIR=/src/target-docker mm-hf-builder cargo test
# C# (TF.EX fork): ProtocolTests and TF.Net.TfEx.Tests need the game's reference assemblies in $ModLoaderPath (never committed)
dotnet build tests/ProtocolTests -c Release -p:ModLoaderPath=<refs> && dotnet tests/ProtocolTests/bin/Release/net10.0/ProtocolTests.dll protocol
dotnet build tests/TF.Net.TfEx.Tests -c Release -p:ModLoaderPath=<refs> && dotnet tests/TF.Net.TfEx.Tests/bin/Release/net10.0/TF.Net.TfEx.Tests.dll protocol
# TF.Net (no game reference needed)
dotnet build tests/TF.Net.Tests -c Release && dotnet tests/TF.Net.Tests/bin/Release/net10.0/TF.Net.Tests.dll protocol .
```
