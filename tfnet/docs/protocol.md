# TF.Net protocol specification (v0)

This document specifies the v0 network protocol of a TowerFall netplay **client** (a game peer), the
**matchmaking server** (`/ws`), the **signaling** endpoints (`/room`, `/ping_measurement`), the **relay**
(`/relay/...` and UDP) and the peer-to-peer channel between clients (GGRS datagrams). It also specifies the
client behaviour that the protocol depends on (lobby mods, checksums, match reports, input delay).

The specification describes the protocol as deployed: it adds no message, field, hash, handshake or state
machine. Implementations depend on it and carry their own conformance tests against `protocol/` (§14).

Words: "client" = a game peer that speaks `/ws`, signaling, relay and GGRS. "Server" = a matchmaking
server (it also serves signaling, the relay and `/report`). "Extended server" = a server that implements
the extensions marked **Extension** below; "base-only server" = a server that implements the ranked
messages of §4 and none of the extensions. MUST / SHOULD / MAY have their usual meaning.

The way this specification is organised, the three protocols it describes (Matchmaking, Lobby, Game),
what is deliberately left out of them (`TF.Netplay.UI`), and the values TF.EX fixes (240 Hz tick,
rollback window, input delay) are stated in `protocols.md`; this page keeps the rules themselves.

Contents of this page:

0. Principles: one shared definition, rules
1. Layers
14. Conformance
15. Running this repository's checks

The rules themselves live in one file per protocol, kept in the numbering this page used, so that every
existing cross-reference still points at the same section:

- `matchmaking.md` — §2 connection, identity, keep-alive, version (`/ws`); §4 Quick Play, Ranked,
  ratings; §5 WebRTC signaling and ping measurement.
- `lobby.md` — §3 lobbies: creating, joining, leaving, seats and players, lobby mods and custom mods,
  netplay settings, the session agreement that starts a match.
- `game.md` — §6 server relay (UDP and WebSocket control); §7 match lifecycle, end-of-match votes and
  reports; §8 peer ↔ peer (GGRS); §9 client behaviour (lobby mods, desync-risk mods, game files, GGRS
  checksum and desync, match reports, netplay settings, input flags).

(Sections 10-13 are not used.)

---

## 0. Principles


### 0.1 One shared definition (`tfnet-protocol`)

Every server and every client is checked against **one** description of the protocol. That description
is a folder, `protocol/`:

```
protocol/
  schema/v0/                 JSON Schema 2020-12 of the v0 wire format
    client.json              client -> server messages on /ws
    server.json              server -> client messages on /ws
    lobby.json               Lobby, Player, GameData, CustomMod, Series, SkinChunk, SeatStats
    signaling-request.json, signaling-event.json   matchbox signaling (/room, /ping_measurement)
    relay-event.json         relay control events (/relay/room)
    relay-udp.json           relay UDP datagrams, as test vectors
  examples/v0/               one JSON file per message case, plus examples/manifest.json
  conformance/validate_examples.py   checks every example against its schema
```

`examples/manifest.json` (format `tfnet-protocol examples manifest 2`) lists every example with these keys:

| key | meaning |
|---|---|
| `file` | path under `examples/` |
| `message` | the message tag (or event / datagram name) |
| `direction` | `client` (C→S on `/ws`), `server` (S→C on `/ws`), `signaling-request`, `signaling-event`, `relay-event`, `relay-udp`; it selects the schema |
| `version` | always `v0` |
| `servers` | absent: every server. `extended`: only extended servers know this message (an **Extension** of §3-4). `base-only`: only base-only servers know it (the ranked messages of §4); an extended server does not |
| `parse` | how a server implementation must treat the example (below) |
| `note` | optional, why the example looks the way it does |

`parse` values:

| value | a server must |
|---|---|
| `client` | parse it as a client message (`/ws`, C→S) |
| `client-unknown` | **not** parse it as a client message: it is unknown to that server, logged and ignored (§0.2 rule 2) |
| `server` | parse it as a server message **and serialize it back to the same JSON** |
| `none` (server direction) | not parse it as a server message: base-only servers send it, an extended server never does |
| `signaling-request`, `signaling-event` | parse it as a matchbox_protocol request / event and write it back unchanged |
| `relay-event` | parse it as a relay control event and write it back unchanged |
| `relay-udp` | decode the datagram bytes and encode them back unchanged |

A client implementation checks the `client` and `server` examples against its own message types: every
message it sends must be read and written back unchanged, apart from members it does not know (rule 3) and
members it writes with a default value (§3, Lobby object).

**Checking, not generation.** The wire format belongs to the implementations. TF.Net does not generate or
replace their types; it checks them. A message type without an example, or a field mismatch in a round
trip, fails the implementation's conformance test.

**Where it lives.** Here; a server MAY keep a copy pinned by commit. Such a copy must be byte-identical
(`diff -r` empty).

### 0.2 Rules

1. **Encoding.** On `/ws`, one WebSocket text frame carries one JSON message, encoded as an externally
   tagged enum, `{"MessageName": {fields}}`. Message fields are snake_case. `Lobby` and its children are
   PascalCase. A message without fields is written `{}` or `[]` (servers write `{}`; clients may write
   `[]`, see 2.4), and every implementation MUST accept both.
2. **Unknown messages are ignored.** A server logs `Error receiving message` and continues. A client
   ignores tags it does not dispatch on.
3. **Unknown fields are ignored** on both sides: an implementation skips members it does not know, without
   error. A client that drops such members when it writes a lobby back is conforming.
4. **New fields are optional.** A new field is read with a default value when absent. It never changes the
   meaning of an existing field.

---

## 1. Layers


```
 Client (game peer) ..... UI, /ws session, GGRS session, state capture, /report upload
                          │ speaks
 Wire format ............ /ws JSON, matchbox signaling, relay control + UDP, GGRS datagrams, /report
                          │ specified by
 TF.Net ................. docs/protocol.md + protocol/ (schemas, examples, manifest)
                          + src/TF.Net: BCL-only C# records of the v0 lobby model and /ws bodies
 Servers ................ /ws, signaling, relay, /report; checked against the same examples
```

TF.Net computes no state, runs no rollback, sends nothing and changes no behaviour. It describes.

---

## 14. Conformance


An implementation conforms to v0 when it passes, against `protocol/`:

- **Schemas.** Every message it sends validates against `protocol/schema/v0` (direction as in the
  manifest), and every example validates (`protocol/conformance/validate_examples.py`).
- **Server examples.** Every example is treated as its manifest `parse` value says (§0.1): `client`
  examples parse, `client-unknown` examples do not, `server` examples parse and serialize back to the
  same JSON, `none` examples do not parse, signaling and relay examples round-trip. Every client and
  server message type of the server has at least one example. Parse from the frame bytes (§2.4).
- **Client examples.** Every `client` and `server` example of a message the client knows is read and
  written back unchanged, except members it does not know (§0.2 rule 3) and the members it writes in the
  client form of §3 (`JoinCode ""`, `EndGameChoice []`, `MissingVariants`,
  `RankedSeats[].FavoriteArcher`). Members a client may drop: `RankedSeats[].Bot`,
  `Leaderboard.*.provisional`, `PlayerProfile.profile.{provisional,matches}`, `EnterQuickPlay.opponents`.
  Every message type of the client has at least one example.
- **Empty messages.** `{}` and `[]` are both accepted for every field-less message. Field-less server
  messages are dispatched on their tag only (§2.4); a server never gives them a body a client must read.
- **Version.** `protocol/examples` holds only v0; a test fails on any other version.
- **Extensions.** A server without the extensions ignores `extended` client messages; an extended server
  ignores `base-only` client messages and never sends `base-only` server messages.

TF.Net's own records (`src/TF.Net`) write every v0 example they type back unchanged, and reference only
the BCL; `tests/TF.Net.Tests` checks both.

---

## 15. Running this repository's checks


`protocol/examples/manifest.json` is the index (88 examples: 41 client, 32 server, 7 signaling, 8 relay).

```sh
python3 -I protocol/conformance/validate_examples.py tfnet/protocol      # schemas (jsonschema ≥ 4.18)
dotnet build tests/TF.Net.Tests -c Release
dotnet tests/TF.Net.Tests/bin/Release/net10.0/TF.Net.Tests.dll tfnet/protocol tfnet
```
