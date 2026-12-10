# TF.Net protocol

Status: M1 of the TF.Net proposal (`PROPOSAL.md`, 10/12/2026). **v0** is the protocol TF.EX and
the matchmaking server actually speak today. It was derived from the code and is checked by the
conformance tests. **v1** is *proposed*: no server or client implements it yet. Every v1 item is
marked **(proposed)**.

Sources, read-only: matchmaking server `mm-tfnet/src` (fork of `tf-ex-matchmaking-server`, branch
`tfnet-m1`), TF.EX fork `src/network` (9cd7261 + this branch), and Hyperfold
`Hyperfold.Inner` / `Hyperfold.Outer/wwwroot`. Line numbers refer to those trees.

Contents:
0. Principles: one shared definition, versioning, compatibility with current TF.EX
1. Layers and ownership
2. Connection, identity, keep-alive, version (`/ws`)
3. Lobbies
4. Matchmaking: Quick Play, Ranked, ratings
5. WebRTC signaling and ping measurement
6. Server relay (UDP and WebSocket control)
7. Match lifecycle, end-of-match votes, reports
8. Peer ↔ peer: GGRS and the TFN control channel
9. v1: Hello and capability negotiation **(proposed)**
10. v1: SessionAgreement: NetConfig + state schema + mods/DLLs + content **(proposed)**
11. v1: state schema, digests and desync handling **(proposed)**
12. Mod declaration on the wire **(proposed)**
13. More proposed sections (A–J)
14. Compatibility with current TF.EX: requirements and checklist
15. Example and schema index

---

## 0. Principles

### 0.1 One shared definition (`tfnet-protocol`)

Every server (our Rust matchmaking server, any future relay) and every client or peer (TF.EX and
later TF.Net in the game, the browser runtime's JS/Rust bridge, desktop) uses **one** definition
of the protocol. That definition is a folder, `protocol/`, which this branch seeds. It is
byte-identical in the TF.EX fork and in the matchmaking server:

```
protocol/
  schema/                    JSON Schema 2020-12, versioned by folder
    v0/client.json           client -> server messages on /ws
    v0/server.json           server -> client messages on /ws
    v0/lobby.json            Lobby, Player, GameData, CustomMod, Series, SkinChunk, SeatStats
    v0/signaling-request.json, v0/signaling-event.json   matchbox signaling (/room, /ping_measurement)
    v0/relay-event.json      relay control events (/relay/room)
    v0/relay-udp.json        relay UDP datagrams, as test vectors
    v1/client.json, v1/server.json   v0 + extensions (proposed)
    v1/agreement.json        SessionAgreement (proposed)
    v1/peer.json             TFN envelope (proposed)
  examples/                  one JSON file per message case, plus manifest.json
  conformance/validate_examples.py   checks every example against its schema
  conformance/generate_vectors.py    reference implementation of the v1 hash/digest/desync rules
  vectors/                   v1 test vectors (10.5, 11.2, 11.4), checked by TF.Net and the server
```

`manifest.json` lists every example with its `direction`, its `version`, the server flavour
(`servers`: both / `hyperfold` / `official`) and, for each side, how that side must treat it:

| key | meaning | checked by |
|---|---|---|
| `rust: client` | deserializes into `ClientMsg` | `mm-tfnet/src/protocol_examples.rs` |
| `rust: client-unknown` | must **not** parse (unknown to this server: logged, ignored) | same |
| `rust: server` | deserializes into `ServerMsg` **and serializes back to the same JSON** | same |
| `rust: server-ignores-fields` | still parses as the v0 variant (extra v1 fields ignored) | same |
| `rust: signaling-*`, `relay-*` | matchbox_protocol / `ConnectionEvent` / `relay::wire` round trip | same |
| `tfex: <class>` | TF.EX reads it with that class and writes back the same JSON, except `tfex_dropped` / `tfex_added` | `tests/ProtocolTests` |
| `tfex_tag_only` | TF.EX dispatches on the tag only (`IsServerMsg`) | same |
| `tfex_ignores` | v1 message that a current TF.EX must not mistake for a v0 one | same |

**Generation or checking?** Recommendation: **checking now, generation later, and only for new
code.** The v0 wire format belongs to code that already exists: TF.EX's DataContract/MessagePack
classes, Hyperfold's raw JSON, and the server's serde enums. Generating those classes would change
the files that the compatibility rule (section 14) requires to stay unchanged, and generators
handle this format badly: serde externally tagged enums, `[]` for empty messages, `null` against
`""` defaults. The conformance tests give the same safety. A message type missing on one side fails
the test ("`ClientMsg` variants without an example", "TF.EX message class without an example"),
and a field mismatch fails the round trip. When TF.Net's own C# protocol assembly is written (M5),
its v1 types can be generated from `schema/v1/*.json`. They stay checked against the same examples.

**Where it lives.** It should become a standalone repository, `tfnet-protocol`, containing schemas,
examples, test vectors, and the conformance runner. Each consumer includes it as a git submodule
or as a copied folder pinned to a commit: the TF.EX fork, the mm server, Hyperfold's runtime
(`matchbox.js`, the ws bridge), and later TF.Net. For now it is a copied folder, and
`diff -r tfnet-m1/protocol mm-tfnet/protocol` must be empty.

**Shared vs per-side.**

| Shared (in `tfnet-protocol`) | Per side |
|---|---|
| message types and examples (server, signaling, relay, TFN) | transports (ClientWebSocket / ws_bridge / tokio / WebRTC / UDP) |
| versioning and capability rules (0.2) | UI, notifications, menus |
| SessionAgreement definition and hash rules (10) | lobby policy decisions (server) |
| state schema v0 + extension rules + digest algorithm, with test vectors (11) | computing states: capture, restore, simulation, rollback (TF.State / game binding) |
| desync state machine spec and test vectors (11.4) | matchmaking and rating logic (server) |
| input schema (13.B) | device handling (keyboards, pads, touch) |

### 0.2 Versioning rules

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
5. **Nothing v1 is sent before negotiation.** A v1-only message is sent only after `HelloAck`
   lists its feature. The exception is v1 *fields* on v0 messages, which are safe by rule 3.
6. **`proto` = `tfnet/N`.** A client accepts N and N−1. Each new function is a named
   `feature`. An existing message never changes meaning.

---

## 1. Layers and ownership (D1: TF.Net is a separate FortRise mod)

```
 UI ............ Hyperfold.Inner (our screens)      | TF.EX UI (screens, replays, leaderboard)
                         │ uses                                     │ uses
 API ........... TF.Net.Api: contracts (interfaces, events, records); declarations (mods, DLLs, state extensions)
                         │ implemented by
 Protocol ...... TF.Net (definitions): messages v0/v1, SessionAgreement, state schema + extension
                 rules, digest algorithm, TFN envelope, versioning      ◄── tfnet-protocol (shared)
                         │ carried by
 Transport ..... per side: ClientWebSocket | ws_bridge (browser); matchbox/WebRTC | UDP relay; tokio (server)
 ─────────────────────────────────────────────────────────────────────────────────────────────────
 Peer implementation (NOT TF.Net): TF.State (capture, restore, digest computed over the schema),
                 TF.EX game binding (GGRS session, frame loop, rollback, inputs), TowerFall
```

| Assembly (target, see `docs/tfnet-module.md`) | Owns | References |
|---|---|---|
| `TF.Net.Api` | public interfaces and records (`INetClient`, `NetEvent`, `IGameStateHost` contract, `NetMods.Declare`, `[assembly: NetplayMod]`) | BCL only |
| `TF.Net` | message definitions (v0/v1), SessionAgreement and hashing rules, state schema v0 + extension registry, digest algorithm, TFN envelope codec, version/caps rules | `TF.Net.Api`, BCL |
| peer implementation: TF.EX (+ its game binding), TF.State | transport, GGRS, frame loop, capture/restore/rollback, digest *computation* | TF.Net, TowerFall, FortRise |
| servers (Rust) | the same definitions, through `tfnet-protocol` (schemas + examples) | — |

TF.Net computes no state and runs no rollback. It defines what a state *is* (the schema), how a
mod *extends* it, how a digest is *defined*, and the messages that carry hashes, digests and
opaque state payloads.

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
  (`NetplaySettings.cs:97-107`). Section 12 shows how v1 maps onto it.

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
The official server's relay is UDP-only. A browser-compatible replacement is **(proposed)**: the
same GAME framing carried in binary WebSocket frames on `/relay/room/:room_id` (one binary frame
= one datagram, HELLO implied by the socket). See 13.J for the transport order.

---

## 7. Match lifecycle, end-of-match votes, reports

Today's order (v0):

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
  host, which adds a late spectator to GGRS). Rejoining one's own seat is **(proposed)** (13.D).
- v1 additions **(proposed)**: `StartLobby{agreement}` (section 10); `MatchEnded.checksum` filled
  with the full digest even in lockstep
  ([ex](../protocol/examples/v1/client/MatchEnded-digest.json)); `MatchAborted{match,reason,frame,scores}`
  ([ex](../protocol/examples/v1/client/MatchAborted.json)); `DesyncReport` / `DesyncVerdict`
  (section 11).

---

## 8. Peer ↔ peer

### 8.1 GGRS (v0, unchanged)

GGRS datagrams (fork of `ggrs`, inside ggrs-ffi) are opaque to TF.Net and the servers:
`SyncRequest/SyncReply`, `Input{start_frame, ack_frame, bytes}` (delta-compressed),
`InputAck`, `QualityReport/QualityReply` (ping, frame advantage), `ChecksumReport{frame,
checksum:u128}`, and `KeepAlive`, behind a per-session `magic: u16`. They travel on WebRTC channel
`id 0` (unordered, no retransmits) or through the UDP relay as the GAME payload.

The per-frame input is TF.EX's `Input` struct (`Models/Input.cs`): `jump_check`, `jump_pressed`,
`shoot_check`, `shoot_pressed`, `alt_shoot_check`, `alt_shoot_pressed`, `dodge_check`,
`dodge_pressed`, `arrow_pressed`, `move_x`, `move_y`, `aim_axis{X,Y}`, `aim_right_axis{X,Y}`,
`disconnected`. The fork carries host flags in bits 1-7 of `arrow_pressed`
(`HostUi.InputFlags`). A current official TF.EX reads `arrow_pressed` as a bool and would see
false presses, so these flags are only allowed between peers that announce the capability (13.B).

Disconnects: GGRS raises `NetworkInterrupted` and then `Disconnected` after
`CONNECTION_TIMEOUT_MS = 30000` (`Constants.cs:15`).

### 8.2 TFN control channel (proposed)

These are small, reliable, ordered messages for everything that is not a per-frame input. The
transport, in order of preference: a second WebRTC data channel `id 1` with `ordered: true` (D4),
then server relay through `PeerControl` (section 9). Without either (official server, or a peer
running the official TF.EX), there is no TFN, and only GGRS functions exist.

Envelope (MessagePack array on the wire; the examples use the logical form, `schema/v1/peer.json`):

```
[v=1, type, match_index:u32, epoch:u16, seq:u32, payload]     max 16 KiB per message
```

| type | Message | Payload | Example |
|---|---|---|---|
| 1 | `Agreement` | `hash`, `parts{net,state_schema,mods,dlls,content,rng,platform}` | [ex](../protocol/examples/v1/peer/Agreement.json) |
| 2 | `AgreementRefuse` | `hash`, `reason`, `parts[]` | [ex](../protocol/examples/v1/peer/AgreementRefuse.json) |
| 3 | `StateDigest` | `frame`, `digest` (u64 hex), `kind` light/full | [ex](../protocol/examples/v1/peer/StateDigest.json) |
| 4 | `DesyncNotice` | `frame`, `digests{seat:digest}` | [ex](../protocol/examples/v1/peer/DesyncNotice.json) |
| 5 | `ResyncPropose` | `id`, `frame`, `authority_seat`, `reason` | [ex](../protocol/examples/v1/peer/ResyncPropose.json) |
| 6 | `ResyncHold` | `id`, `frame` | [ex](../protocol/examples/v1/peer/ResyncHold.json) |
| 7 | `StateChunk` | `id`, `frame`, `index`, `count`, `total_len`, `codec`, `bytes` (opaque) | [ex](../protocol/examples/v1/peer/StateChunk.json) |
| 8 | `StateLoaded` | `id`, `frame`, `digest_full` | [ex](../protocol/examples/v1/peer/StateLoaded.json) |
| 9 | `Resume` | `id`, `frame`, `epoch` | [ex](../protocol/examples/v1/peer/Resume.json) |
| 10 | `Abort` | `reason`, `frame` | [ex](../protocol/examples/v1/peer/Abort.json) |
| 11 | `Leaving` | `reason` | [ex](../protocol/examples/v1/peer/Leaving.json) |
| 12 | `RejoinOffer` | `seat`, `frame` | (later) |

`seq` lets a peer drop duplicates after a reconnection. Pause, votes and synchronized menus stay
**inside the input** (synced flags) so that they apply on the same frame on every peer.

---

## 9. v1: Hello and capability negotiation (proposed)

```
C→S {"Hello":{"proto":"tfnet/1","client":"TF.Net 1.0.0","features":[...]}}      right after Identify
S→C {"HelloAck":{"proto":"tfnet/1","features":[intersection]}}
```

If no `HelloAck` arrives within 3 s, the server is v0: Caps are empty, Hyperfold-only commands
return `NotSupported`, and the client sends nothing else from v1. Today's server ignores `Hello`
(tested as `client-unknown`). Features: `host_controls`, `bots`, `agreement`, `desync_v1`,
`peer_control`, `relay_ws`, `synced_flags`. Examples:
[Hello](../protocol/examples/v1/client/Hello.json), [HelloAck](../protocol/examples/v1/server/HelloAck.json),
[PeerControl C→S](../protocol/examples/v1/client/PeerControl.json),
[PeerControl S→C](../protocol/examples/v1/server/PeerControl.json) (server relay of a TFN envelope, base64).

---

## 10. v1: SessionAgreement (proposed)

One structure covers everything that must be identical on every peer before frame 0. It is
proposed by the **lobby host** and validated by the server when it speaks v1. Each peer echoes
its hash, and the match starts only when every hash matches. Schema: `protocol/schema/v1/agreement.json`.
Example: [StartLobby-agreement](../protocol/examples/v1/server/StartLobby-agreement.json).

### 10.1 Contents

| Part | Fields | Source today |
|---|---|---|
| `match` | `room_id`, `index` (match number in the lobby) | implicit (the room) |
| `authority_seat` | seat whose state is authoritative at 2 players (D3: lobby host) | — |
| `net` (NetConfig) | `game_fps` (60, TowerFall's speed), `ticks_per_frame` (1 on our servers, 4 = TF.EX's 240/s), `prediction_window` (frames forecast; 0 = lockstep), `rollback_max` (= prediction window in GGRS, shown in frames and ticks), `input_delay_frames` + `input_delay_ms`, `max_input_delay_frames`, `digest_interval`, `desync_policy`, `disconnect_timeout_ms` | Hyperfold NETPLAY SETTINGS: TICKS PER GAME FRAME, GAME FRAMES PER SECOND, FRAMES FORECASTED, INPUT DELAY, MAX ROLLBACK (`NetplaySettings.cs:12-30,274-277`), today published as the lobby mod `Hyperfold.Netplay{Ticks,Forecast,Delay}` with `-1` = AUTO; TF.EX constants `NETPLAY_FPS=240`, `MAX_PREDICTION_FRAMES=15`, `GGRSConfig.InputDelay/MaxInputDelay` |
| `state_schema` | `base` (`TF.State/0`), `hash`, `extensions[{id,version,hash}]` | `ITfStateApi.GetStateSchemaVersion()` = `"TF.State/1"` (a string only today) |
| `input_schema` | `tfnet-input/0` (13.B) | implicit |
| `rng` | `seed`, `streams[{name,seed}]` | `GameData.Seed` |
| `content` | `game` (hash of the game executable + patch), `dlc`, `levels` (hash of the level XMLs actually used), `fortrise` version | `GameFilesIntegrity` (Windows only today, `GameFilesIntegrity.cs:16`), `Player.HaveModifiedGameFiles` |
| `platform` | `math` (`TF.State.DeterministicMath/1`), `runtime` (`any`/`desktop`/`browser`) | `Player.Platform` |
| `mods` | state/logic mods only: `{id, version, schema_ext, settings}` (12) | `Lobby.Mods` (partial) |
| `dlls` | `set` (one hash over every compared DLL) and `count` (10.4) | none |
| `hash` | SHA-256 of the canonical JSON of all the above, without `hash` | — |

**AUTO is resolved by the host before sending.** The rule today is
`NetplaySettings.Effective` (`NetplaySettings.cs:77-95`): ticks AUTO = 1; forecast AUTO = 0 when
ticks = 1, otherwise 15; delay AUTO = 0 without another device (bots run on the host), otherwise
`clamp(ceil(max(ping, 30) / 2 / (1000/60)) + 1, 1, 8)`. The agreement never contains AUTO.
`input_delay_ms = round(input_delay_frames × 1000 / game_fps)`.

**Canonical hash.** See 10.5 for the exact rules. Vectors: `protocol/vectors/agreement.json`,
`netconfig.json`, `canonical-json.json`. The v1 agreement examples carry these real hashes.

### 10.2 Handshake

```
host → server: UpdateLobbySettings / UpdatePlayer carry Player.Agreement {Hash, parts…}   (v0 carrier, ignored by old servers)
server (v1): checks every seated Player.Agreement against the host's on join and before StartLobby
             mismatch → JoinLobbyResponse{success:false, message:"MOD_MISMATCH: …"} (v0 carrier)
                       or AgreementMismatch{seat, reason, diff} (v1 clients)
server → all: StartLobby{agreement}
peers (TFN, before GGRS sync): Agreement{hash, parts} to every peer
             every peer equal → start; otherwise AgreementRefuse{reason, parts} and nobody starts
```

Refusal reasons: `NET_MISMATCH`, `SCHEMA_MISMATCH`, `MOD_MISMATCH`, `DLL_MISMATCH`,
`CONTENT_MISMATCH`, `PLATFORM_MISMATCH`, `VERSION_MISMATCH`. A mismatch always produces an
explicit refusal with the diff, never a silent desync. Examples:
[UpdatePlayer with agreement](../protocol/examples/v1/client/UpdatePlayer-agreement.json),
[AgreementMismatch mods](../protocol/examples/v1/server/AgreementMismatch.json),
[AgreementMismatch DLLs](../protocol/examples/v1/server/AgreementMismatch-dll.json),
[refusal through JoinLobbyResponse](../protocol/examples/v1/server/JoinLobbyResponse-mod-mismatch.json).

A v0 peer (current TF.EX) in the lobby means there is no agreement: the match runs in v0 mode,
with today's checks (14).

### 10.3 Mods in the agreement

Only mods that **modify game state or logic** are listed, with exact version, schema extension
hash and settings hash. Cosmetic, UI, local-only, page and input-remap mods are **not listed at
all**, neither in the agreement nor in lobby messages. A DLL mod that did not declare itself is
treated as state/logic-unknown: it is listed and compared by id + version, the safe default.
Section 12 and `docs/tfnet-module.md` describe the declaration side.

### 10.4 DLLs in the agreement

**Every loaded DLL that can affect state or logic is compared, whether or not it is a FortRise
mod.**

- **List.** After FortRise has loaded every mod, the peer enumerates
  `AssemblyLoadContext.All` → `.Assemblies` (this covers each mod's `ModAssemblyLoadContext`, the
  default context, and anything injected: BepInEx-style loaders, MonoMod patches), together with
  the game files themselves: `TowerFall.exe` / `TowerFall.Patch.dll`, `FNA.dll`,
  `FortRise.dll`. Dynamic assemblies (no location) are skipped. Their source is the DLL that
  emitted them, which is compared. Game content files come from the `GameFilesIntegrity`
  manifest.
- **Exempt.** These are not compared: the .NET BCL of the running runtime (`System.*`,
  `Microsoft.*` shipped with the runtime, matched by public key token), DLLs declared non-gameplay
  through TF.Net's API (`NetMods.Declare(Kind = Cosmetic | LocalOnly)` or `[assembly: NetplayMod]`),
  and an allowlist of the client runtime's own UI or platform DLLs, each pinned with its hash. The
  allowlist is part of `tfnet-protocol`.
- **Entry.** `{name, version, sha256}`. `sha256` is the hash of the file bytes. If no file is
  available, the MVID is used.
- **Field.** `dlls.set` = SHA-256 over the **distinct** lines `name:version:sha256\n` (UTF-8),
  sorted by code point, concatenated; `count` = number of distinct lines. `sha256` is lowercase hex,
  or `mvid:` + the MVID GUID without a file. Vectors: `protocol/vectors/dll-set.json`. Only the set hash and the count travel in the agreement. The per-DLL list
  (`AgreementDetail`, [ex](../protocol/examples/v1/client/AgreementDetail.json)) is sent only after
  a mismatch so that the server or host can compute the diff, which comes back in
  `AgreementMismatch{reason:"DLL_MISMATCH", diff}`.
- **Browser.** DLLs are baked into the page. The hash is the hash of the baked file the page
  actually loaded, because the browser runtime knows its manifest (`aot-cache.js`:
  `{path,size,sha256}`). AOT-compiled and JIT desktop builds of the same DLL hash the same
  source file. Whether they *simulate* the same way is decided by `platform` (13.A), not by the
  DLL hash.

### 10.5 Hash rules (v1, with test vectors)

These rules are implemented three times and pinned by `protocol/vectors/*.json`: the reference
generator `protocol/conformance/generate_vectors.py` (Python standard library), TF.Net
(`src/tfnet/TF.Net`, checked by `tests/TF.Net.Tests`), and the matchmaking server's test
(`mm-tfnet/src/protocol_vectors.rs`). `generate_vectors.py --check` fails if a vector file differs.

1. **Canonical JSON.** Object keys sorted by Unicode code point (= UTF-8 byte order; not UTF-16
   order), no whitespace, a key appears once. Numbers are integers only, |n| ≤ 2^53−1, written
   without fraction, exponent or leading `+`; any float or out-of-range integer is refused.
   Strings are UTF-8; only `"` `\\` and the control characters below U+0020 are escaped, as
   `\" \\ \b \f \n \r \t` or `\u00xx` (lowercase hex). Everything else, `/` and non-ASCII
   included, is written as is. `true`, `false`, `null` as usual.
2. **Hash.** `"sha256:" + lowercase hex` of SHA-256 over the canonical UTF-8 bytes.
3. **Agreement hash.** The agreement without its `hash` member, after sorting its unordered sets
   by code point: `mods` by `id`, `state_schema.extensions` by `id`, `rng.streams` by `name`,
   `content.dlc`. Every other list keeps its order. Members are those of
   `schema/v1/agreement.json`; a missing optional member is absent (not `null`).
4. **Part hashes** (TFN `Agreement.parts`): `net`, `mods`, `content`, `rng`, `platform` = hash of
   that member (after the sorting of rule 3); `state_schema` = `state_schema.hash`; `dlls` =
   `dlls.set`.
5. **NetConfig hash** = hash of the `net` object; all values resolved (no AUTO),
   `input_delay_ms = round_half_away(input_delay_frames × 1000 / game_fps)`.
6. **Mod settings** = hash of the mod's `MatchSettings` as an object of strings (`{}` when it
   has none: `sha256:44136fa3…`).
7. **State schema**: an extension declaration is `{"id": "{mod id}/{key}", "version": integer,
   "fields": [{"name", "type", "role"[, "of"]}] | null}`; its `hash` = hash of that object.
   `state_schema.hash` = hash of `{"base": base, "extensions": [{id, version, hash}] sorted by id}`.
   A mod's `schema_ext` = hash of its own `[{id, version, hash}]` sorted by id, `null` without
   extensions. Field types: `bool int32 uint32 int64 uint64 float double string bytes vector2 list
   struct`; roles: `gameplay cosmetic bookkeeping`.
8. **DLL set**: 10.4.

---

## 11. v1: state schema, digests and desync handling (proposed)

### 11.1 State schema

TF.Net **describes** the game state and computes nothing. **State schema version 0 is TF.State's
current captured model, as it is**: `GameState` (`src/state/TF.State.Domain/Models/GameState.cs`)
and its children, with the same MessagePack integer keys, the same field names, and the same
types, so that every snapshot TF.State produces today is a valid instance. The serializer is
MessagePack + LZ4BlockArray (`StateSerialization.cs:7`). `docs/state-size.md` lists the types
and sizes.

The schema adds two annotations per field:
- `role`: `gameplay` (it changes what happens next), `cosmetic` (rendering only: sprite timers,
  sine counters, flashes, screen shake, background layers), or `bookkeeping` (statistics, event
  logs);
- `owner`: `TF.State` or the id of the mod that added it.

**Extensions by mods.** A mod that keeps its own state registers it today through
`ITfStateApi.RegisterStateEvents(modName, key, save, load)`, which stores opaque bytes in
`GameState.AdditionnalData[mod/key]` (key 9). v1 keeps that storage and adds a declaration of the
form `{id: "Mod.Id/key", version, fields?}`. `fields` is optional; without it the bytes are
opaque and hashed whole. Extensions are namespaced by mod id, can only add, and never change a
base field. The extension's `hash` = SHA-256 of its canonical declaration, and it enters
`state_schema.extensions`. `state_schema.hash` = hash over the base schema version and the
sorted extensions.

### 11.2 Digest definition

- **Light digest** (every `digest_interval` frames, default 60 = 1 s): xxHash64 (XXH64), seed 0,
  over the `gameplay` fields of the schema, struct by struct in schema field order, starting at
  the root. Encoding, all little-endian:
  - `bool` 1 byte (0/1); `int32`/`uint32` 4 bytes; `int64`/`uint64` 8 bytes;
  - `float`/`double` by IEEE bits, `-0.0` written as `+0.0`, every NaN as the quiet NaN
    (`0x7FC00000` / `0x7FF8000000000000`); `vector2` = two floats (x, y);
  - `string` = uint32 byte length + UTF-8; `bytes` = uint32 length + bytes (an opaque mod
    extension is a `bytes` field); a null string/bytes/list = length `0xFFFFFFFF`;
  - `list` = uint32 count + elements (entities in their stable capture order);
  - `struct` (nested, nullable) = 1 presence byte (0 = null, then nothing) + its gameplay fields;
  - cosmetic and bookkeeping fields write nothing, at any depth (a cosmetic struct is skipped whole).
  The field list of schema v0 is in `docs/state-size.md` §3. TF.Net's `DigestWriter` fixes this
  encoding; TF.State writes the live values with it.
- **Full digest** (end of round, end of match, after a resync): xxHash64, seed 0, of the captured
  snapshot bytes (MessagePack + LZ4). It replaces today's SHA-256 `checksum` in `MatchEnded`, as
  `"full:" + 16 hex digits`.
- **Digests on the wire**: 16 lowercase hex digits.
- **Test vectors**: `protocol/vectors/digest.json`: XXH64 reference values, and a small sample
  schema (every type, nested and null structs, a cosmetic struct, a null list) with four sample
  states, their encoded bytes and their digests (a cosmetic-only change keeps the digest). The
  real `TF.State/0` field list and a vector over a real `GameState` remain to do in TF.State.

TF.State and the game binding compute the digests. TF.Net only defines them.

### 11.3 Desync messages

| Message | Dir | Fields | Example |
|---|---|---|---|
| `DesyncReport` | C→S | `match`, `frame`, `seat`, `digest`, `phase` suspected/confirmed/resolved/aborted, `authority_seat`, `resync_ms` | [ex](../protocol/examples/v1/client/DesyncReport.json) |
| `DesyncVerdict` | S→C | `match`, `frame`, `action` resync/abort/drop, `authority_seat`, `drop_seats` | [ex](../protocol/examples/v1/server/DesyncVerdict.json) |
| `MatchAborted` | C→S | `match`, `reason` desync/peer_left/timeout/agreement, `frame`, `scores` | [ex](../protocol/examples/v1/client/MatchAborted.json) |
| TFN `StateDigest`, `DesyncNotice`, `ResyncPropose`, `ResyncHold`, `StateChunk`, `StateLoaded`, `Resume`, `Abort` | P↔P | §8.2 | |

### 11.4 Desync state machine (shared spec)

```
InSync ──digest≠ at F──► Suspected (DesyncNotice, DesyncReport{suspected})
Suspected ──next digest equal──► InSync
Suspected ──next digest ≠──► Confirmed (DesyncReport{confirmed}); ranked: Confirmed at once
Confirmed ──policy R1 (casual/co-op, D2)──► Resyncing: ResyncPropose(F' = confirmed frame + 2·delay)
          → all hold at F' (ResyncHold) → authority StateChunk×n → StateLoaded{digest_full}
          → Resume → InSync (DesyncReport{resolved, resync_ms})
Resyncing ──timeout 5 s | digest still ≠ | 2nd desync < 30 s──► Aborting
Confirmed ──policy R2 (ranked) / R1 failed──► Aborting: Abort{desync} + MatchAborted{scores at last agreed digest}
Who is right: ≥ 3 peers → majority; 2 peers or a tie → authority_seat (D3); bots do not vote.
```

Exact rules (TF.Net `DesyncStateMachine`, a pure class; vectors `protocol/vectors/desync.json`, 10
scenarios with the expected state, desynced seats, last agreed frame and actions after each event):

- Events: `digests{at_ms, frame, {seat: digest}}` (every voting seat at a compared frame),
  `resync_loaded{at_ms, matches}`, `tick{at_ms}`. States: `in_sync`, `suspected`, `confirmed`
  (policy `log_only` only), `resyncing`, `aborted` (final).
- Equal digests: `in_sync`, `last_agreed_frame = frame`, nobody desynced (also ends `suspected`
  and `confirmed`).
- Different digests, the right one = strict majority at ≥ 3 seats, otherwise the authority seat's
  (the lowest voting seat if the authority did not vote). From `in_sync`: action `notice`, then
  `report{suspected}` and `suspected`; with policy `abort` it is confirmed at once.
  From `suspected`: confirmed. Confirmed = `report{confirmed}`, then by policy: `log_only` →
  `confirmed`; `abort`, or a previous resync resolved less than 30 000 ms earlier → abort;
  otherwise `resync{frame: F + 2·input_delay_frames, authority_seat}` and `resyncing`.
- In `resyncing`, digests are ignored; `resync_loaded{matches:true}` → `report{resolved,
  resync_ms}`, `last_agreed_frame` = the resync frame, `in_sync`; `matches:false` → abort; any
  event at ≥ 5 000 ms after the resync started → abort.
- Abort = `report{aborted}` + `abort{reason:"desync", frame: last_agreed_frame}` (null when no frame
  was ever agreed), state `aborted`; later events do nothing.

---

## 12. Mod declaration on the wire (proposed)

The C# API is described in `docs/tfnet-module.md`. On the wire:

- **v1 peers.** `Player.Agreement.StateMods = [{Id, Version, SchemaExt, Settings}]`, holding only
  state/logic mods and undeclared DLL mods. The server or host compares these on join and before
  `StartLobby`. A difference gives `MOD_MISMATCH` with the list:
  `diff: [{id, host, peer}]`.
- **v0 peers (current TF.EX).** These map onto today's `Lobby.Mods: [CustomMod{Name, Data}]`,
  with `Name = id` and `Data = {"Version": version}` (`CustomMod.VersionKey`,
  `Lobby.cs:281-286`). TF.EX already compares `Teuria.WiderSet` (`MainMenu.cs:1530-1564`) and
  missing custom variants. Other entries are shown but not enforced. A v1 host therefore writes
  its state/logic mods into `Lobby.Mods` as well, so that a v0 peer sees them.
- **Today's local check that this replaces.** `ModCollections.GetDesyncRiskMods`
  (`TF.EX.Core/Api/ModCollections.cs:57-99`) treats every loaded mod with a DLL as a risk unless
  one of three things holds: it has no DLL (`:67`), it is in the hard-coded list
  (`NetplaySafeMods`: TF.EX, TF.State, TF.Replay, TF.InputDisplayer, Teuria.WiderSet, and
  `FortRise*`, `:16-23,50-55`), or it registered state events with TF.State (`HasStateEvents`,
  `:69`). Exemption spreads to dependencies (`:73-92`). The result is only a local warning,
  "NON-COSMETIC MODS CAN DESYNC NETPLAY" + "DETECTED: …"
  (`TF.EX.Patchs/Engine/TFGame.cs:650-673`), plus "YOUR GAME FILES ARE MODIFIED - NETPLAY MAY
  DESYNC" (`:675-686`). Nothing goes on the wire. Hyperfold works around it by registering an
  *empty* state (`Hyperfold.Inner/Touch/NetplayDeclaration.cs`).

---

## 13. More proposed sections

**A. More agreement fields (proposed).** Most are already in 10.1: game content hash (executable
version + DLC + level XMLs used), FortRise version, input schema version, and RNG streams (today one
`GameData.Seed`; TF.State keeps a 4×u64 xoshiro state plus seed, `Models/Rng.cs`). Platform
determinism: TF.State routes `sin/cos/atan2/pow` through `DeterministicMath` (fdlibm ports,
`DeterministicMath.cs`) so that Windows and Linux agree. Browser WASM and desktop x64 must use the
same baked math. Rule: peers may play together if `platform.math` is equal. `runtime` is
informative until a cross-runtime synctest (G) proves browser and desktop identical, and until
then the host may set `runtime` to restrict it.

**B. Input schema `tfnet-input/0` (proposed).** It is the `Input` struct of 8.1: 9 buttons as
booleans, `move_x/y` ∈ {−1,0,1}, `aim_axis` and `aim_right_axis` as floats (quantized to 1/256 is
proposed for v1 to make the input bytes platform-independent), and `disconnected`. Bits 1-7 of
`arrow_pressed` are synced flags, allowed only under feature `synced_flags`. Touch input is turned
into the same struct by the page, so it is not part of the protocol. Bots are inputs of the host's
device (local guests), and their inputs are sent like the host's own (`AddBot`, `msg.rs:246-249`).

**C. Session phases (proposed).** `Lobby → Agreement → Loading → Playing → RoundEnd ⇄ Playing →
MatchEnd → (Rematch → Agreement | ArcherSelect → Lobby)`, with `Paused` inside Playing.
Synchronized events carry a frame number: pause/unpause and votes (synced flags, same frame
everywhere), round end (the simulation itself), resync hold (F'). Loading is a barrier: GGRS
sync starts only after every peer has loaded the level (TFN `Agreement` doubles as "ready").

**D. One state transfer protocol (proposed).** `StateChunk`/`StateLoaded` (chunked ≤ 16 KiB,
codec `TF.State/0+msgpack-lz4`, verified by full digest) is reused for desync resync (R1),
reconnect/rejoin on one's own seat (epochs, 4.5 of the proposal), and spectator late join
(today TF.EX's own catch-up).

**E. Diagnostics (proposed).** On a confirmed desync, each peer dumps its state at F using the
schema, and a field-level diff (TF.State already has `StateDiff.cs`) names the first diverging
field. The dump is uploaded with `POST /report?kind=desync`, and `DesyncReport` links to it.

**F. Replay format (proposed).** A replay = SessionAgreement + input log + digests. TF.Replay or any
replay tool reads that format, and nothing in TF.Net depends on a replay tool.

**G. Test harness (proposed).** A headless network simulator with 2-4 peers, latency, jitter and
loss injection. Synctest mode rolls back every frame and compares digests. It runs in CI on every
protocol or state schema change, together with the conformance tests of this branch.

**H. Time sync and slow peers (proposed).** GGRS's frame advantage (`QualityReport`) remains the
time sync. A device that cannot keep `game_fps × ticks_per_frame` stalls everyone in lockstep. v1
lets the host renegotiate `input_delay` only at a round boundary (a new agreement hash with the
same base, echoed by everyone) instead of mid-round.

**I. Security and limits (proposed).** Identity is `hf:NAME#secret`, and the secret is never sent
to peers (the server shows NAME only, `identity.rs`). Limits: one `/ws` per IP, cooldowns (profile
250 ms, leaderboard 2 s, private join 3 s), relay rate limit, 16 KiB per TFN message, 32 MiB per
report. Malformed messages are logged and dropped (server) or ignored (TF.EX). P2P cannot prevent
state tampering: digests only detect it, which is why ranked aborts (R2) instead of resyncing.

**J. Transport fallback order (proposed).** Direct WebRTC → WebRTC through TURN → server relay
(UDP on desktop; WebSocket-framed relay for browsers, section 6). Browser and desktop peers can
mix through WebRTC (desktop matchbox_socket speaks the same signaling).

---

## 14. Compatibility with current TF.EX (hard requirement)

TF.Net v0 is **exactly** what the current TF.EX sends and receives. This means our fork 9cd7261 and
upstream v0.31.0. The fork adds only the host-control classes (`HostControlMessages.cs`) and does
not change any shared message. Where TF.Net's definition and TF.EX's wire format differ, TF.EX
wins.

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
  TF.EX never has to read `{}`. **Rule:** a v1 server must never give a field-less v0 message a
  form that TF.EX would deserialize.
- ✔ v1 server messages do not start with a tag that TF.EX dispatches on (`tfex_ignores`), except
  `StartLobby{agreement}`, where TF.EX reads only the tag by design.
- ✔ v1 fields on v0 messages (`Player.Agreement`) are dropped by TF.EX without error
  (`UpdatePlayer-agreement.json`).
- Nothing v1 is required to play with a current TF.EX peer. Without `HelloAck`, or with a v0 peer
  in the lobby, a TF.Net peer runs in v0 mode: no agreement, no digests, no TFN, today's
  `MatchEnded` checksum rules.
- The state schema v0 is TF.State's current model with no field renamed. Extensions add and never
  change.
- Mod and DLL lists map to `CustomMod{Name, Data{Version}}` for v0 peers (section 12).
- Synced flags in `arrow_pressed` bits 1-7 are only used between peers with `synced_flags`
  (an official TF.EX reads any bit as a press).

**Migration order** (see `docs/tfnet-module.md` §6): TF.Net comes first, as definitions + an
adapter over **unmodified** TF.EX classes and services, with no behaviour change. TF.EX is
refactored only afterwards.

---

## 15. Example and schema index

`protocol/examples/manifest.json` is the index (113 examples: 48 client, 39 server, 7 signaling,
8 relay, 11 TFN). Run:

```sh
python3 -I protocol/conformance/validate_examples.py protocol            # schemas (jsonschema ≥ 4.18)
# Rust (mm-tfnet), as on cloudphone-deploy:
docker run --rm -v $PWD:/src -w /src -e CARGO_TARGET_DIR=/src/target-docker mm-hf-builder cargo test protocol_examples
# C# (TF.EX fork): needs the game's reference assemblies in $ModLoaderPath (never committed)
dotnet build tests/ProtocolTests -c Release -p:ModLoaderPath=<refs> && dotnet tests/ProtocolTests/bin/Release/net10.0/ProtocolTests.dll protocol
# v1 vectors: reference generator (stdlib), then TF.Net (no game reference needed) and the server
python3 -I protocol/conformance/generate_vectors.py protocol --check
dotnet build tests/TF.Net.Tests -c Release && dotnet tests/TF.Net.Tests/bin/Release/net10.0/TF.Net.Tests.dll protocol .
docker run … mm-hf-builder cargo test protocol_vectors
```
