# TF.Net proposals (NOT part of TF.Net)

> **NOT part of TF.Net: proposals only, nothing implemented in TF.EX.** No server, no TF.EX build and no
> test implements or checks anything in this file (user, 11/12: "TF.Net must invent nothing, it only
> specifies TF.EX"). TF.Net itself is `docs/protocol.md`: TF.EX's network behaviour and wire format as they
> are today (fork 9cd7261 / upstream v0.31.0). Everything below was moved out of `docs/protocol.md` on 11/12
> unchanged except for paths; section numbers are the old ones, kept so that older notes still resolve.

Where the proposals' files went:

| What | Where now (not built, not run) |
|---|---|
| v1 / TFN examples (25) | `protocol/proposals/examples/v1/`, index `protocol/proposals/examples/manifest.json` |
| v1 schemas (client, server, agreement, TFN peer) | `protocol/proposals/schema/v1/` |
| v1 vectors (canonical JSON, NetConfig, agreement, DLL set, state schema, digest, desync) | `protocol/proposals/vectors/` |
| reference generator of those vectors | `protocol/proposals/conformance/generate_vectors.py` |
| C# types (TF.Net.Api: NetModKind, NetModDeclaration, NetMods, StateExtension, IGameStateHost; SessionAgreement, NetConfig, AgreementHash, DllSet, AgreementMods, CanonicalJson, StateSchema(Hash), DigestWriter, XxHash64, DesyncStateMachine, V1/TFN messages) and their tests | `src/tfnet-proposals/` (no project file: excluded from every build) |
| server-side checks of the vectors | `mm-tfnet/src/protocol_vectors.rs` removed from the build (kept in that repository's history, commit 6f6a6d1) |

What TF.EX already does in each area, specified exactly, is in `docs/protocol.md` §9 (lobby mods, desync
risk mods, GGRS checksum and its desync handling, `MatchEnded` report, input delay and the other netplay
settings TF.EX really sends).

---

## Proposed versioning rules (old §0.2, rules 5-6)

5. **Nothing v1 is sent before negotiation.** A v1-only message is sent only after `HelloAck`
   lists its feature. The exception is v1 *fields* on v0 messages, which are safe by rule 3.
6. **`proto` = `tfnet/N`.** A client accepts N and N−1. Each new function is a named
   `feature`. An existing message never changes meaning.

## Proposed layering (old §1)

(Old title: "Layers and ownership (D1: TF.Net is a separate FortRise mod)".)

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

## Proposed match lifecycle additions (old §7)

- v1 additions **(proposed)**: `StartLobby{agreement}` (section 10); `MatchEnded.checksum` filled
  with the full digest even in lockstep
  ([ex](../protocol/proposals/examples/v1/client/MatchEnded-digest.json)); `MatchAborted{match,reason,frame,scores}`
  ([ex](../protocol/proposals/examples/v1/client/MatchAborted.json)); `DesyncReport` / `DesyncVerdict`
  (section 11).

## Proposed relay for browsers (old §6)

A browser-compatible relay: the same GAME framing carried in binary WebSocket frames on
`/relay/room/:room_id` (one binary frame = one datagram, HELLO implied by the socket). See 13.J for the
transport order.

## 8.2 TFN control channel (proposed)


These are small, reliable, ordered messages for everything that is not a per-frame input. The
transport, in order of preference: a second WebRTC data channel `id 1` with `ordered: true` (D4),
then server relay through `PeerControl` (section 9). Without either (official server, or a peer
running the official TF.EX), there is no TFN, and only GGRS functions exist.

Envelope (MessagePack array on the wire; the examples use the logical form, `protocol/proposals/schema/v1/peer.json`):

```
[v=1, type, match_index:u32, epoch:u16, seq:u32, payload]     max 16 KiB per message
```

| type | Message | Payload | Example |
|---|---|---|---|
| 1 | `Agreement` | `hash`, `parts{net,state_schema,mods,dlls,content,rng,platform}` | [ex](../protocol/proposals/examples/v1/peer/Agreement.json) |
| 2 | `AgreementRefuse` | `hash`, `reason`, `parts[]` | [ex](../protocol/proposals/examples/v1/peer/AgreementRefuse.json) |
| 3 | `StateDigest` | `frame`, `digest` (u64 hex), `kind` light/full | [ex](../protocol/proposals/examples/v1/peer/StateDigest.json) |
| 4 | `DesyncNotice` | `frame`, `digests{seat:digest}` | [ex](../protocol/proposals/examples/v1/peer/DesyncNotice.json) |
| 5 | `ResyncPropose` | `id`, `frame`, `authority_seat`, `reason` | [ex](../protocol/proposals/examples/v1/peer/ResyncPropose.json) |
| 6 | `ResyncHold` | `id`, `frame` | [ex](../protocol/proposals/examples/v1/peer/ResyncHold.json) |
| 7 | `StateChunk` | `id`, `frame`, `index`, `count`, `total_len`, `codec`, `bytes` (opaque) | [ex](../protocol/proposals/examples/v1/peer/StateChunk.json) |
| 8 | `StateLoaded` | `id`, `frame`, `digest_full` | [ex](../protocol/proposals/examples/v1/peer/StateLoaded.json) |
| 9 | `Resume` | `id`, `frame`, `epoch` | [ex](../protocol/proposals/examples/v1/peer/Resume.json) |
| 10 | `Abort` | `reason`, `frame` | [ex](../protocol/proposals/examples/v1/peer/Abort.json) |
| 11 | `Leaving` | `reason` | [ex](../protocol/proposals/examples/v1/peer/Leaving.json) |
| 12 | `RejoinOffer` | `seat`, `frame` | (later) |

`seq` lets a peer drop duplicates after a reconnection. Pause, votes and synchronized menus stay
**inside the input** (synced flags) so that they apply on the same frame on every peer.

## 9. v1: Hello and capability negotiation (proposed)

```
C→S {"Hello":{"proto":"tfnet/1","client":"TF.Net 1.0.0","features":[...]}}      right after Identify
S→C {"HelloAck":{"proto":"tfnet/1","features":[intersection]}}
```

If no `HelloAck` arrives within 3 s, the server is v0: Caps are empty, Hyperfold-only commands
return `NotSupported`, and the client sends nothing else from v1. Today's server ignores `Hello`
(tested as `client-unknown`). Features: `host_controls`, `bots`, `agreement`, `desync_v1`,
`peer_control`, `relay_ws`, `synced_flags`. Examples:
[Hello](../protocol/proposals/examples/v1/client/Hello.json), [HelloAck](../protocol/proposals/examples/v1/server/HelloAck.json),
[PeerControl C→S](../protocol/proposals/examples/v1/client/PeerControl.json),
[PeerControl S→C](../protocol/proposals/examples/v1/server/PeerControl.json) (server relay of a TFN envelope, base64).

---

## 10. v1: SessionAgreement (proposed)

One structure covers everything that must be identical on every peer before frame 0. It is
proposed by the **lobby host** and validated by the server when it speaks v1. Each peer echoes
its hash, and the match starts only when every hash matches. Schema: `protocol/proposals/schema/v1/agreement.json`.
Example: [StartLobby-agreement](../protocol/proposals/examples/v1/server/StartLobby-agreement.json).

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

**Canonical hash.** See 10.5 for the exact rules. Vectors: `protocol/proposals/vectors/agreement.json`,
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
[UpdatePlayer with agreement](../protocol/proposals/examples/v1/client/UpdatePlayer-agreement.json),
[AgreementMismatch mods](../protocol/proposals/examples/v1/server/AgreementMismatch.json),
[AgreementMismatch DLLs](../protocol/proposals/examples/v1/server/AgreementMismatch-dll.json),
[refusal through JoinLobbyResponse](../protocol/proposals/examples/v1/server/JoinLobbyResponse-mod-mismatch.json).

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
  or `mvid:` + the MVID GUID without a file. Vectors: `protocol/proposals/vectors/dll-set.json`. Only the set hash and the count travel in the agreement. The per-DLL list
  (`AgreementDetail`, [ex](../protocol/proposals/examples/v1/client/AgreementDetail.json)) is sent only after
  a mismatch so that the server or host can compute the diff, which comes back in
  `AgreementMismatch{reason:"DLL_MISMATCH", diff}`.
- **Browser.** DLLs are baked into the page. The hash is the hash of the baked file the page
  actually loaded, because the browser runtime knows its manifest (`aot-cache.js`:
  `{path,size,sha256}`). AOT-compiled and JIT desktop builds of the same DLL hash the same
  source file. Whether they *simulate* the same way is decided by `platform` (13.A), not by the
  DLL hash.

### 10.5 Hash rules (v1, with test vectors)

These rules are implemented three times and pinned by `protocol/proposals/vectors/*.json`: the reference
generator `protocol/proposals/conformance/generate_vectors.py` (Python standard library), TF.Net
(`src/tfnet-proposals/TF.Net`, formerly checked by `tests/TF.Net.Tests`), and the matchmaking server's former test
(`mm-tfnet/src/protocol_vectors.rs`, out of the build since 11/12). `generate_vectors.py --check` fails if a vector file differs.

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
   `protocol/proposals/schema/v1/agreement.json`; a missing optional member is absent (not `null`).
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
- **Test vectors**: `protocol/proposals/vectors/digest.json`: XXH64 reference values, and a small sample
  schema (every type, nested and null structs, a cosmetic struct, a null list) with four sample
  states, their encoded bytes and their digests (a cosmetic-only change keeps the digest). The
  real `TF.State/0` field list and a vector over a real `GameState` remain to do in TF.State.

TF.State and the game binding compute the digests. TF.Net only defines them.

### 11.3 Desync messages

| Message | Dir | Fields | Example |
|---|---|---|---|
| `DesyncReport` | C→S | `match`, `frame`, `seat`, `digest`, `phase` suspected/confirmed/resolved/aborted, `authority_seat`, `resync_ms` | [ex](../protocol/proposals/examples/v1/client/DesyncReport.json) |
| `DesyncVerdict` | S→C | `match`, `frame`, `action` resync/abort/drop, `authority_seat`, `drop_seats` | [ex](../protocol/proposals/examples/v1/server/DesyncVerdict.json) |
| `MatchAborted` | C→S | `match`, `reason` desync/peer_left/timeout/agreement, `frame`, `scores` | [ex](../protocol/proposals/examples/v1/client/MatchAborted.json) |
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

Exact rules (TF.Net `DesyncStateMachine`, a pure class; vectors `protocol/proposals/vectors/desync.json`, 10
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


## Proposed compatibility rules (old §14, v1 items)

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
