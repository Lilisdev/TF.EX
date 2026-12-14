# TF.Netplay.Protocols — matchmaking

Matchmaking — finding players. Numbering kept from `protocol.md`, so §2, §4 and §5 below are the sections other documents cite.
## 2. Connection, identity, keep-alive, version: `GET /ws?version=X.Y.Z`


Transport: WebSocket, JSON text frames. A client connects to `{server}/ws?version={client version}`. A
browser client goes through its page's WebSocket bridge.

Every HTTP route refuses a request that has an `Origin` header with **403**. This is why browsers reach a
server only through a page bridge or a server with an allowed origin.

| Order | Direction | Message | Notes |
|---|---|---|---|
| 0 | C→S | HTTP upgrade `?version=` | missing version while a minimum is set → **426**; older → upgrade, then `UpdateRequired` + close. Draining server → **404**. Same IP already connected → closed at once. |
| 1 | S→C | `UpdateRequired{version}` | only for outdated clients ([example](../protocol/examples/v0/server/UpdateRequired.json)) |
| 2 | C→S | `Identify{player_id,name}` | `player_id` ∈ `steam:…`, `local:…`, `hf:NAME#secret6` (≤ 64 chars); otherwise refused in the log only, and the client stays unidentified ([example](../protocol/examples/v0/client/Identify.json)) |
| every 3 s | S→C | `KeepAlive{}` | keep-alive interval 3 s ([example](../protocol/examples/v0/server/KeepAlive.json)) |
| reply | C→S | `KeepAlive{}` | a client echoes the frame unchanged (so `{}`); 6 missed → `timeout` disconnect ([example](../protocol/examples/v0/client/KeepAlive.json)) |
| any | S→C | `Notice{text}` | server drain/update, shown as a notification ([example](../protocol/examples/v0/server/Notice.json)) |

On disconnect, the server removes the client from queues and lobbies. A keep-alive `timeout` counts as
a disconnection (ranked loss rules), and a clean close as leaving.

### 2.4 Empty messages

A client MAY write a field-less message as **`[]`**: `{"GetLobbies":[]}`, `{"StartLobbyChoice":[]}`,
and so on. A server MUST accept it. (A serde server accepts it when it parses from the frame bytes,
`serde_json::from_slice`, which reads a struct variant from a JSON sequence; `serde_json::from_value`
refuses it, so a conformance test must parse examples from the frame bytes.) The schema allows `{}` and
`[]` for every field-less message.

A client is not required to read a `{}` body into a message type. It MUST dispatch the field-less server
messages (`KeepAlive`, `StartLobby`, `RematchLobby`, `ArcherSelectLobby`, `SeriesLobby`, `RankedReady`)
on their tag only. **Rule:** a server must never give a field-less message a body that a client would
have to deserialize. See §14.

---

## 4. Matchmaking: Quick Play, Ranked, ratings


| Message | Dir | Fields | Notes | Examples |
|---|---|---|---|---|
| `EnterQuickPlay` | C→S | `name`, `is_wide`, `local_players`; **Extension** (extended servers): `opponents` (`humans` default, `bots`, `any`, `bot:R` with R ∈ 1200/1500/1800) | a client without the extension omits `opponents`; a server without it ignores the field | [base](../protocol/examples/v0/client/EnterQuickPlay.json) [extended](../protocol/examples/v0/client/EnterQuickPlay-opponents.json) |
| `QuickPlayStatus` | S→C | `queued`, `searching_standard`, `searching_wide`, `message` | answer to enter/exit; `queued:false` + `message` = refusal | [ok](../protocol/examples/v0/server/QuickPlayStatus.json) [refused](../protocol/examples/v0/server/QuickPlayStatus-refused.json) |
| `QuickPlayMatchFound` | S→C | `lobby`, `room_peer_id` | to both paired players, or at once for bots; the bot = a `Player` named `BOT` with the host's `RoomPeerId` and next `LocalIndex` | [bot](../protocol/examples/v0/server/QuickPlayMatchFound-bot.json) |
| `ExitQuickPlay` | C→S | — | answered with `QuickPlayStatus{queued:false}` | [c](../protocol/examples/v0/client/ExitQuickPlay.json) |
| `EnterRanked` / `ExitRanked` | C→S | `name`, `is_wide` | an extended server always answers `RankedStatus{queued:false, message:"RANKED IS NOT AVAILABLE ON THIS SERVER"}` | [enter](../protocol/examples/v0/client/EnterRanked.json) [exit](../protocol/examples/v0/client/ExitRanked.json) [s](../protocol/examples/v0/server/RankedStatus-unavailable.json) |
| `RankedMatchFound`, `RankedReady` | S→C | `lobby`, `room_peer_id` / — | sent by base-only servers only; extended servers can parse them but never send them | [s](../protocol/examples/v0/server/RankedMatchFound.json) [ready](../protocol/examples/v0/server/RankedReady.json) |
| `RankedAccept`, `RankedNoContestOffer`, `RankedNoContestAccept`, `RankedPingReport{rtt,spike,loss_percent,samples}` | C→S | | **base-only servers only**: unknown to extended servers, so ignored (`parse: client-unknown`) | [accept](../protocol/examples/v0/client/RankedAccept.json) [offer](../protocol/examples/v0/client/RankedNoContestOffer.json) [no-contest accept](../protocol/examples/v0/client/RankedNoContestAccept.json) [ping](../protocol/examples/v0/client/RankedPingReport.json) |
| `RankedConfirm{seconds,is_decline_free}`, `RankedNoContestOffered{seconds}` | S→C | | **base-only servers only**: extended servers have no such message (`parse: none`) | [s](../protocol/examples/v0/server/RankedConfirm.json) [no contest](../protocol/examples/v0/server/RankedNoContestOffered.json) |
| `GetLeaderboard` → `Leaderboard{entries,own,around,total}` | C→S/S→C | entry `{rank,name,rating,matches,provisional}` | 2 s cooldown; clients may drop `provisional` | [c](../protocol/examples/v0/client/GetLeaderboard.json) [s](../protocol/examples/v0/server/Leaderboard.json) |
| `GetPlayerProfile{rank?}` → `PlayerProfile{rank,profile}` | C→S/S→C | profile members flattened into `profile` | 250 ms cooldown; `profile:null` if unidentified; clients may drop `provisional`, `matches` | [c](../protocol/examples/v0/client/GetPlayerProfile.json) [rank](../protocol/examples/v0/client/GetPlayerProfile-rank.json) [s](../protocol/examples/v0/server/PlayerProfile.json) [unidentified](../protocol/examples/v0/server/PlayerProfile-unidentified.json) |

Ratings (extended servers): Glicko-2, tau 0.5, start 1500/350/0.06, provisional below 10 rated matches;
only `QuickPlay` lobbies whose `MatchEnded` reports agree are rated. On the wire they appear as
`Lobby.RankedSeats[{Seat,Rating,Provisional,Delta,Bot}]`, filled just before `StartLobby` and after a rated
result.

---

## 5. WebRTC signaling and ping measurement


| Endpoint | Purpose |
|---|---|
| `GET /room/:room_id?peer=<uuid>&next=<n>` | matchbox signaling for the match session |
| `GET /ping_measurement/:room_id?peer=<uuid>` | separate signaling room used only to measure ping between lobby members before the match |

Admission: `peer` must be the `room_peer_id` that the server gave this client for this room. Otherwise
the response is **404**. A peer whose matchmaking client leaves the room is disconnected within 3 s.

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
{room_peer_id}` (C→S on `/ws`, [example](../protocol/examples/v0/client/PeerMeasured.json)) tells the
server that a peer pair was reached (connectivity check).

ICE servers: desktop clients use matchbox_socket defaults. Browser clients use `matchbox.js`, with Google
STUN by default and the page's own TURN server when the matchmaking host is the page's own host. The data
channel is `id 0`, `matchbox_socket_0`, negotiated, unordered, and has no retransmits.

---
