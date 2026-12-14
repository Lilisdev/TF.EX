# TF.Netplay.Protocols — game

Game — the match itself. §6 to §9 below are the sections other documents cite.
## 6. Server relay


Used when two peers cannot reach each other directly. The server decides (`Lobby.RelayedPairs`,
`Lobby.IsCheckingConnections`).

**Control: `GET /relay/room/:room_id?peer=<uuid>`** (also `/relay/ping_measurement/:room_id`).
Admission is the same as for signaling, and the response is 404 when the relay is disabled.
Server → client events are JSON text:

| Event | Meaning | Example |
|---|---|---|
| `Welcome{token:u64, udp_port}` | your secret relay token and the UDP port to use | [ex](../protocol/examples/v0/relay/event-Welcome.json) |
| `UdpConfirmed{}` | the server received your UDP HELLO | [ex](../protocol/examples/v0/relay/event-UdpConfirmed.json) |
| `PeerConnected{peer, id:u8}` | `peer` is reachable through the relay as destination `id` | [ex](../protocol/examples/v0/relay/event-PeerConnected.json) |
| `PeerDisconnected{peer}` | | [ex](../protocol/examples/v0/relay/event-PeerDisconnected.json) |
| `SpectatorsFull{}` | refusal: the room already has 2 relayed spectators (the maximum), and the socket closes | [ex](../protocol/examples/v0/relay/event-SpectatorsFull.json) |

**Data: UDP** on `udp_port` (default 4537), binary format:

| Datagram | Bytes | Example |
|---|---|---|
| client → relay HELLO | `[0x01][token u64 LE]` | [ex](../protocol/examples/v0/relay/udp-hello.json) |
| client → relay GAME | `[0x02][token u64 LE][dst u8][payload…]` | [ex](../protocol/examples/v0/relay/udp-game-upstream.json) |
| relay → client GAME | `[0x02][src u8][payload…]` | [ex](../protocol/examples/v0/relay/udp-game-downstream.json) |
| relay → relay PORT_CHECK | `[0x03][check id u64 LE][port u16 LE]` | (internal: public port detection) |

A relay counts drops by reason (`Malformed`, `UnknownToken`, `RateLimited`, `NoDestination`,
`SendFailed`). The payload is a GGRS datagram, opaque to the relay.

**Browsers.** A page cannot send UDP, so browsers use WebRTC with a TURN server. A relay that is UDP-only
cannot serve browsers.

---

## 7. Match lifecycle, end-of-match votes, reports


Order:

```
host: StartLobbyChoice ──► server: checks (host, ≥2 devices, connections checked, series)
                           ──► LobbyUpdate (series only) ──► StartLobby{} to every member
every peer: signaling /room ──► GGRS session ──► match …
every device: MatchEnded{winner_seat, frame, checksum, scores, stats, tower}
server: compares reports, starts the end-of-match countdown (15 s, 10 s ranked)
players: RematchLobbyChoice | ArcherSelectChoice | SeriesContinueChoice | SeriesPickMap{map_id}
server: votes in Lobby.EndGameChoice[{RoomPeerId, Choice: Rematch|Archer|Continue}]
        ──► RematchLobby{} | ArcherSelectLobby{} | SeriesLobby{} to the remaining members
```

Examples: [StartLobbyChoice](../protocol/examples/v0/client/StartLobbyChoice.json),
[StartLobby](../protocol/examples/v0/server/StartLobby.json),
[RematchLobbyChoice](../protocol/examples/v0/client/RematchLobbyChoice.json),
[ArcherSelectChoice](../protocol/examples/v0/client/ArcherSelectChoice.json),
[SeriesContinueChoice](../protocol/examples/v0/client/SeriesContinueChoice.json),
[SeriesPickMap](../protocol/examples/v0/client/SeriesPickMap.json),
[RematchLobby](../protocol/examples/v0/server/RematchLobby.json),
[ArcherSelectLobby](../protocol/examples/v0/server/ArcherSelectLobby.json),
[SeriesLobby](../protocol/examples/v0/server/SeriesLobby.json).

- `StartLobbyChoice` refusals are logged only: "Only the host can start the lobby", "Lobby already
  started", "Waiting for another player", "Connections are still being checked", "Ranked matches
  start automatically", "Series already running". Quick Play starts on its own when every player is
  ready (with a 5 s grace period, none for bot matches).
- `MatchEnded` ([full](../protocol/examples/v0/client/MatchEnded.json),
  [lockstep](../protocol/examples/v0/client/MatchEnded-lockstep-null-checksum.json),
  [bot](../protocol/examples/v0/client/MatchEnded-bot.json)). `checksum` = SHA-256 of the last captured
  state as uppercase hex (§9.5). In lockstep no state is captured, so it is `null`. Every field is
  optional and nullable; an absent field reads as `null`. The server compares checksums only when both
  reports carry the same `frame`, and treats `null` as agreeing. A disagreement is logged (warning). In a
  series, a result mismatch aborts with `"RESULT MISMATCH"`. A `MatchEnded` without `winner_seat` only
  starts the countdown.
- End-of-match votes are resolved when everyone voted, the host chose Archer, or the countdown forced it.
  With all Rematch votes the result is `RematchLobby`, otherwise `ArcherSelectLobby`. Undecided players
  are dropped from the lobby.
- Reports: `POST /report?group=&name=&kind=desync|disconnect|crash` with a zip body (≤ 32 MiB).
  Answers: 201, 400 (empty group/name/body), 404 (disabled), 507 (storage full).
- Rejoin: only as a spectator (`JoinLobby{is_player:false}` → `SpectatorJoined` to the host, which adds a
  late spectator to GGRS).
- What `checksum` and `frame` are exactly, and when a client sends a `desync` or `disconnect` report:
  §9.4, §9.5.

---

## 8. Peer ↔ peer


### 8.1 GGRS

Peers speak GGRS (the fork `Fcornaire/ggrs` c510c22, driven through `Fcornaire/ggrs-ffi` 2f8a45a, with
`matchbox_socket` 0.15.0). Its datagrams are opaque to TF.Net and to servers: `SyncRequest/SyncReply`,
`Input{start_frame, ack_frame, bytes}` (delta-compressed), `InputAck`, `QualityReport/QualityReply`
(ping, frame advantage), `ChecksumReport{frame, checksum:u128}`, and `KeepAlive`, behind a per-session
`magic: u16`. They travel on WebRTC channel `id 0` (unordered, no retransmits) or through the UDP relay as
the GAME payload.

The per-frame input is the struct `Input`: `jump_check`, `jump_pressed`, `shoot_check`, `shoot_pressed`,
`alt_shoot_check`, `alt_shoot_pressed`, `dodge_check`, `dodge_pressed`, `arrow_pressed`, `move_x`,
`move_y`, `aim_axis{X,Y}`, `aim_right_axis{X,Y}`, `disconnected`. The input-flags extension carries host
flags in bits 1-7 of `arrow_pressed` (§9.7).

Disconnects: GGRS raises `NetworkInterrupted`, then `Disconnected` (session disconnect timeout 15 s). A
client bounds the initial synchronization and the wait for peers with a connection timeout of 30000 ms.
Checksums and desync detection: §9.4.

There is no other peer-to-peer channel.

---

## 9. Client behaviour around the protocol


This section specifies what a client does with the data above. Items marked **local** put nothing on the
wire; they are specified so that clients behave alike. Items marked **Extension** are optional.

### 9.1 Lobby mods (`Lobby.Mods`, `CustomMod`)

- **Model.** `CustomMod{Name: string, Data: map string → string}` with one well-known key, `"Version"`.
  On the wire: `"Mods":[{"Name":…,"Data":{…}}]` inside the PascalCase lobby object, sent in `CreateLobby`
  (whole lobby) and `UpdateLobbySettings{mods}`. The server stores and relays it unchanged.
- **What the host writes**, when creating the lobby and when editing it, in this order:
  1. The list is cleared, then one entry per **owner of an enabled custom variant** (a variant key
     `Owner/Title` whose title is enabled; owner = text before the first `/`), `Data = {"Version":
     <owner's loaded FortRise mod version, or "">}` (the loaded mod whose `meta.json` name matches,
     case-insensitive).
  2. Only when the Teuria.WiderSet mod's API is available, one entry `Name = "Teuria.WiderSet"`,
     `Data = {"IsWide": "True"|"False", "Version": <version or "">}`.
  A base client lists no other mod. (An extended client adds `Hyperfold.Netplay`, §9.6.)
- **What a joiner does with it.**
  - Before joining (the lobby list does the same to grey out lobbies): for the `Teuria.WiderSet` entry,
    the joiner refuses with `"WIDERSET MOD MISSING VALUE"`, `"WIDERSET MOD REQUIRED"`, `"WIDERSET MOD ON
    WIDE REQUIRED"` or `"WIDERSET MOD NOT WIDE REQUIRED"`; a lobby without mods refuses a wide joiner with
    `"WIDERSET MOD ON OFF REQUIRED"`. Then every variant title of `GameData.Variants` must exist locally,
    otherwise `"MISSING CUSTOM VARIANTS"` (`Lobby.MissingVariants` holds the missing ones). These are the
    only **refusals** a client derives from mods.
  - After joining: every entry with a non-empty `Version` whose mod is loaded locally with another version
    is listed as `"<short name> <local> (HOST <host>)"`; the first one (+ `" +N MORE"`) is shown as a
    notification `"… - MAY NOT WORK"`. An entry whose mod is not loaded locally is skipped. **Nothing is
    refused.**
- **Not compared:** any mod that is neither a variant owner nor WiderSet, DLLs, game files (see 9.3).

### 9.2 Desync-risk mods (local)

Over every loaded FortRise mod, a mod is **exempt** when: it has no DLL, or it is netplay-safe by name
(`FortRise`, `FortRise.*`, the netplay client mod itself, `TF.State`, `TF.Replay`, `TF.InputDisplayer`,
`Teuria.WiderSet`), or it registered state save/load events with the
client's state capture. Exemption then spreads to every dependency and optional dependency of an exempt
mod, until stable. The rest, by name, are the risk mods.

Use: once, on entering the netplay menu, the client logs `Mods with desync risk in netplay: …` and shows
`"NON-COSMETIC MODS CAN DESYNC NETPLAY"` + `"DETECTED: …"`. **Nothing is sent on the wire, nothing is
compared between peers.**

### 9.3 Game files and platform (`Player.HaveModifiedGameFiles`, `Player.Platform`)

- `Player.HaveModifiedGameFiles` = the result of a scan of the game folder, **Windows only**; on other
  OSes it is `false`. `Player.Platform` = `"Windows"`, `"Linux"`, `"macOS"` or `"Unknown"`. Both are
  written on every `UpdatePlayer` and on the host's own player at lobby creation.
- Use, local warnings only: on the lobby screen, once per other player, `"<NAME> HAS MODIFIED GAME FILES -
  NETPLAY MAY DESYNC"` and `"<NAME> IS PLAYING ON <PLATFORM> - NETPLAY MAY DESYNC"` when it differs from
  ours; the same two reasons again at match start; and our own `"YOUR GAME FILES ARE MODIFIED - NETPLAY
  MAY DESYNC"` in the netplay menu. **Nothing is refused.**

### 9.4 In-match desync detection: the GGRS checksum

- **What is checksummed.** At each GGRS `SaveGameState` request the client captures the game state,
  remembers the current frame and the captured bytes (the "last captured state"), and hands the bytes, as
  they are, to GGRS. The checksum is **Fletcher-16** (`sum1 = (sum1 + byte) % 255`,
  `sum2 = (sum2 + sum1) % 255`, result `(sum2 << 8) | sum1`) over the bincode 1.3 serialization of the
  state bytes (a `Vec<u8>` encoded as its u64 little-endian length followed by the bytes), widened to
  `u128`.
- **When it is exchanged.** The session runs with desync detection on, interval `120 × fps / 60` ticks
  (at 240 fps, every 480 ticks = 2 s of game). Once a saved frame at or after the next interval is
  confirmed, GGRS sends a `ChecksumReport{checksum: u128, frame}` to every remote, and compares each
  received report with its own checksum of that frame once the frame is confirmed. A difference raises
  the event `DesyncDetected{frame, local_checksum, remote_checksum, addr}`.
- **What a client does on `DesyncDetected`.** The event is surfaced as the string `"DesyncDetected from
  <addr> at frame <F> , local checksum <L> , remote checksum <R>"`. The client logs it as a warning and
  marks the match as desynced. **The match goes on**: nothing is resynchronized, aborted or sent to the
  server at that moment. When the match's replay is exported, a marked match uploads a report
  `POST /report?group=…&name=…&kind=desync` (`kind` is `desync` if marked, else `disconnect` when the
  match has no winner, else nothing is sent; `crash` on a crash; the group = sorted player names).
- **Sync test mode** (local test of determinism, not netplay): GGRS's sync test session resimulates and
  returns a mismatched-checksum error ("Detected checksum mismatch during rollback on frame …"), surfaced
  as `"GGRSError : …"`. The client then compares the stored states of that frame field by field and, in
  test mode, logs `Sync test desync detected`, plays `ui_invalid` and returns to the title. The non-test
  branch (`Cross-peer desync detected`, back to the netplay menu, notification `"DESYNC DETECTED - match
  ended"`) is reached only if a P2P session ever returned that error; in a P2P session GGRS reports a
  desync through the event above, not through this error.

### 9.5 End-of-match report: `MatchEnded.checksum` and `frame`

A client sends `MatchEnded` once per match: `winner_seat`; `frame` = the frame of the last `SaveGameState`
request; `checksum` = **SHA-256 of the last captured state, as uppercase hex** (64 characters), or `null`
when no state was captured (lockstep captures nothing); `scores`, `stats`, `tower`. **Extension: co-op
end** — at the end of a co-op game, an extended client sends `MatchEnded{frame}` only. The server compares
the reports as described in §7: checksums only at equal `frame`, `null` agrees with anything, a difference
is logged. Clients never compare checksums from `MatchEnded`.

### 9.6 Netplay settings

- **Input delay** is the only netplay setting on the wire. `Player.InputDelay: int?`, in **GGRS frames at
  240/s**, written on every `UpdatePlayer`: the session value if one was set, else the preference
  `ceil(ms × 240 / 1000)` (default 20 ms → 5 frames). In a series lobby the host's value wins: the host
  player's `InputDelay` is the series input delay, and the session uses it when set. Otherwise each peer
  uses its own value: input delays are **not** agreed between peers.
- **Local, never sent, identical in every client:** maximum input delay 332 ms = 80 frames; `fps = 240`;
  maximum prediction 15 frames; connection timeout 30000 ms. The GGRS session uses, with
  `scale(n) = n × fps / 60`: prediction window `scale(15)` = 60 ticks, rollback window `scale(45)`,
  disconnect timeout 15 s, max frames behind `scale(50)`, catch-up speed `scale(4)`, desync interval
  §9.4. These agree by construction, not by negotiation.
- **Extension: `Hyperfold.Netplay {Ticks, Forecast, Delay}`** lobby mod entry (§3), written by extended
  clients. Other clients carry it in `Lobby.Mods` like any entry; it has no `Version` key, so the version
  check of §9.1 skips it, and nothing else reads it.

### 9.7 Extension: input flags

A client with this extension sends host UI flags in bits 1-7 of `Input.arrow_pressed` and reads bit 0
only as the arrow button. A client without it reads `arrow_pressed` as a bool. Peers with and without the
extension therefore must not play together while flags are set. There is no capability exchange that
would detect this.

---

### The checksum a match report carries (v0, fixed by the implementation)

What the `MatchEnded` report carries as `Checksum` is **SHA-256 over the MessagePack bytes of the state
captured at the end of the match, as upper-case hex** — `src/network/TF.EX.Domain/Services/MatchmakingService.cs`
`LastStateChecksum()` (v0.31.0) over `ExFlags.LastCapturedState`. Two peers that disagree about this
string disagree about the world, so:

- the bytes hashed are the serialized state of `TF.State/0` (`tfnet/protocol/state/tf-state-0.json` lists
  the fields, 103 classes and 868 keys), not a subset and not a re-encoding;
- the case is fixed (upper-case hex), because the string is compared, not parsed;
- the field list is generated and checkable, but **the vector is not yet**: a real captured state is
  still missing, so a second implementation can reproduce the field list and the hashing rule but cannot
  yet prove byte-for-byte agreement on a snapshot. Capturing one is a task, not a documentation gap:
  run a match, dump `ExFlags.LastCapturedState` at its end, and ship the bytes with their SHA-256.
