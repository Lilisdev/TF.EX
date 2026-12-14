# TF.Netplay.Protocols — what a peer and a server may expect from each other

This is the index of the protocol documentation. It says **what the interactions are**, not how any
program implements them: a second implementation is written against these documents, and every rule
below is meant to be checkable.

`protocol.md` holds the specification as it stands today (v0). The three protocols below are the way it
is organised and read; nothing in `protocol.md` is superseded by this page, and the eventual split into
one file per protocol must preserve every rule (the mapping is at the end of this page).

## The three protocols, in dependency order

**1. Matchmaking** — finding players. The `/ws` connection: version, identity, keep-alive; Quick Play;
Ranked and ratings; the extensions a server may implement. Then WebRTC signaling (`/room`) and ping
measurement. `protocol.md` §2, §4, §5.

**2. Lobby** — the room before a match. Creating, joining and leaving a lobby; seats and players; lobby
mods and custom mods; netplay settings; the session agreement that fixes what the match will be; the
end-of-match votes. `protocol.md` §3, the agreement part of §8, the votes in §7.

**3. Game** — the match itself. The server relay (UDP and the WebSocket control channel); the peer-to-peer
lockstep channel and per-frame inputs; client behaviour during a match; state checksums and desync
detection; the match lifecycle and its reports. `protocol.md` §6, §8, §9, §7.

Each document must state, for every interaction: who speaks to whom and in which order; the fields,
types, units and optionality of each message; what each side **MUST** do on receipt and what it must do
when the message never arrives (drop, rejoin, refuse, fall back); the error and refusal paths; version
negotiation; and the invariants that keep both sides in step (same frame, same decision, ordering
guarantees of the relay). Anything another party can observe belongs here even if it looks accidental.

## What is deliberately not here

- **`TF.Netplay.UI`** — the menus, the pause screen, the scoreboard, the lobby browser's layout. It is
  **uncoupled** from the protocols: the UI reads state the protocols produce and asks for actions the
  protocols define, but no protocol rule depends on how it looks or where a button sits. A second
  implementation may draw it differently and still interoperate.
- **Local settings** that neither peer can observe (art, audio, key bindings, local preferences).
- **The state a game chooses to put in a snapshot** beyond what the protocol requires to compare two
  peers (see `state-size.md`); that belongs to `TF.States`, not to the wire.

## Values TF.EX fixes

Some numbers are not implementation choices: TF.EX decides them, and a peer that does not reproduce
them does not interoperate. They must be stated as fixed, quoted with the code that fixes them at the
pinned commit (`docs/tfex-conformance.md` gives the file:line convention):

- the **240 Hz** simulation tick and the per-frame input the lockstep channel carries;
- the **rollback** policy and window (how many frames may be re-simulated, and what a peer must do when
  it exceeds them);
- the **input delay** window and how a frame's inputs are matched across peers.

A mod may expose a setting **inside** those limits, never outside them, and the document must say where
the limit comes from.

## Where the conformance vectors live

`tfnet/protocol/examples/v0/` is grouped by **direction**, not by protocol: `server/` (client → server
messages), `client/` (server → client), `signaling/` and `relay/`. That grouping is what the runner and
the tests walk (one `manifest.json`), and it stays: moving the files would churn every check for no
rule gained. The mapping to the three protocols is:

| Directory | Protocol |
|---|---|
| `server/`, `client/` — the `/ws` messages about lobbies (create, join, leave, players, mods, settings, start) | Lobby |
| `server/`, `client/` — the `/ws` messages about Quick Play, Ranked, ratings, version and identity | Matchmaking |
| `signaling/` | Matchmaking |
| `relay/` | Game |

Each protocol can be checked on its own over those same vectors:

```sh
python3 -I protocol/conformance/validate_examples.py protocol --protocol matchmaking   # 36 examples
python3 -I protocol/conformance/validate_examples.py protocol --protocol lobby         # 40 examples
python3 -I protocol/conformance/validate_examples.py protocol --protocol game          # 12 examples
```

The filter narrows what is validated, never what must exist: the manifest/disk consistency check still
covers every example, so a filter cannot hide a missing or an unlisted file. Every example states its
protocol **in the manifest** (`"protocol": "matchmaking" | "lobby" | "game"`), so the Python runner and
the C# tests cannot disagree, and both refuse to run when one has none.

The same filter exists on the C# side, where a filtered run also says that it cannot judge coverage:

```sh
dotnet tests/TF.Net.Tests/bin/Release/net10.0/TF.Net.Tests.dll tfnet/protocol tfnet --protocol lobby
```

## The state a peer compares (`TF.State/0`)

`Game` needs two peers to agree that they have the same world, and that needs a list of the fields the
world is made of — not a copy of the world's code. TF.State's snapshot model is that list, and it is
published as `tfnet/protocol/state/tf-state-0.json`: every class with its `[Key(n)]`, the type and the
name of each entry (**103 classes, 868 keys** at the pinned commit).

It is **generated**, not written by hand (`tfnet/tools/state_fields.py`), and checked against the model:

```sh
python3 -I tfnet/tools/state_fields.py --check src/state/TF.State.Domain tfnet/protocol/state/tf-state-0.json
```

So the field list cannot drift from the model it describes. What it does *not* fix: the digest itself.
`LightDigest` (which fields, in which order, into which hash) is decided by the implementation, and a
vector over a real `GameState` — captured from a running match, not hand-written — is still missing;
until it exists, the digest is documented but not checkable by a second implementation.

## Mapping, for the split

| `protocol.md` | Protocol | Notes |
|---|---|---|
| §0 Principles, §1 Layers | all three | shared vocabulary; stays as the preamble |
| §2 Connection, identity, keep-alive, version | Matchmaking | |
| §3 Lobbies | Lobby | |
| §4 Quick Play, Ranked, ratings | Matchmaking | |
| §5 Signaling and ping | Matchmaking | the room is opened from matchmaking, kept by the lobby |
| §6 Server relay | Game | |
| §7 Match lifecycle, votes, reports | Game + Lobby | votes are the lobby's, the rest is the match's |
| §8 Peer ↔ peer | Game + Lobby | the agreement is the lobby's, the per-frame channel is the match's |
| §9 Client behaviour | Game | with the settings a lobby fixes |
| §14 Conformance, §15 Running the checks | all three | one conformance runner per protocol |
