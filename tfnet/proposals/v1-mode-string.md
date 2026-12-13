# Proposal: a lobby's game mode as a string id (v1)

> **NOT part of TF.Net: proposal only, implemented by no client and checked by no test.** No vector of
> `protocol/` is added or changed by this document: v0 keeps the integer it speaks today (11 examples say
> `"Mode": 3`, `schema/v0/lobby.json` types it as an integer). This is the write-up of a wire change that
> exists in the first implementation's `main` but has not been negotiated with the other implementations,
> kept here so that it can be made in one move across the three repositories that must agree.
>
> This folder does not name an implementation (`tests/TF.Net.Tests/DependencyTests.cs`), so the change is
> described in TF.Net's vocabulary; the exact implementation-side paths and line numbers are in
> `docs/` at the root of this repository, §6 of the conformance document, next to the other
> implementation references.

## 1. The change, exactly

The first implementation's `main`, commit **`2454001` "feat: mods' game modes online"**, changes one v0
field:

| Where | Today (v0, as specified) | With `2454001` |
|---|---|---|
| `GameData.Mode` in every `Lobby` payload | `int`, a `TowerFall.Modes` value (`3` in every shipped example) | `string`, a game mode **id**: `"LastManStanding"`, `"HeadHunters"`, `"TeamDeathmatch"`, or a mod's `"ModName/GameMode"` |
| `src/TF.Net/Messages/V0Lobby.cs:73-74` | `/// <summary>TowerFall.Modes (int).</summary> public int Mode` | `public string Mode`, id, at most 64 characters |
| `protocol/schema/v0/lobby.json:96-98` (`Mode`), `:115-117` (`required`) | `"type": "integer"` | `"type": "string"`, `"maxLength": 64` — the implementation enforces no other rule on an id (`MaxIdLength`); a mod's mode is written `"ModName/GameMode"` |
| `docs/protocol.md` §3 "Lobby object" | nothing to say: `Mode` is an integer of `TowerFall.Modes` | must state the id, its 64-character limit, that a mode id whose mod is missing is a **refusal to join or ready** (like a missing variant, §9.1), and that the id is what a replay records |
| The 11 examples that carry a lobby (`protocol/examples/v0/…`) | `"Mode": 3` in `client/CreateLobby.json`, `client/UpdateLobbySettings.json`, `server/CreateLobbyResponse.json`, `server/GetLobbiesResponse.json`, `server/JoinLobbyResponse.json`, `server/LobbyUpdate.json`, `server/LobbyUpdate-series.json`, `server/LobbyUpdate-end-game-votes.json`, `server/PrivateJoinResult.json`, `server/QuickPlayMatchFound-bot.json`, `server/RankedMatchFound.json` | `"Mode": "LastManStanding"` |

Why it happened, in the change's own words: online game modes come from one registry, the three built-ins
first and then every mode a mod registers; the lobby's mode is the registry entry's id, so that a lobby can
run a mode that is neither `LastManStanding`, `HeadHunters` nor `TeamDeathmatch`. Two consequences are part
of the change and not of this proposal: a player without the mode's mod (or with another version of it) can
no longer join or ready — the same path as a missing variant — and a replay records the mode id
(commit `868224f`).

The value-to-id table is not invented here: the registry's own lookup (`IdOf(TowerFall.Modes)`) is the only
mapping, and it maps the three built-ins it registers. Every other id comes from a mod.

## 2. Compatibility rule (what makes it a v1 change, not a silent v0 edit)

`GameData.Mode` is required and is written by both directions, so its type is part of v0. Changing it in
place would make a v0 reader fail on a v1 writer's first `LobbyUpdate`, and the other way round. The rule:

1. **v0 stays integer.** A client and a server that negotiated nothing keep sending and expecting
   `TowerFall.Modes` as an integer. The examples and the schema of `protocol/` do not change for v0.
2. **A string id is a v1 feature.** It is sent only after negotiation names it: the `Hello`/`HelloAck`
   handshake of `docs/proposals.md` §9 (`proto: "tfnet/1"`) with a new feature name,
   **`game_mode_ids`** — the same mechanism that already carries `host_controls`, `bots`, `agreement`,
   `desync_v1`. `SessionAgreement` (`docs/proposals.md` §10) then carries the mode id, so that every peer
   starts the same mode before frame 0.
3. **A v0 peer that receives one refuses the session; it does not reinterpret it.** Concretely, an
   implementation must not:
   - parse the string as a number, or keep the previous mode and go on;
   - fall back to `LastManStanding` (or any default) when the id is unknown;
   - write an integer back into a lobby it received with a string id.
   It answers the request that caused it with its existing refusal form for that message
   (`CreateLobbyResponse{success:false,message}`, `JoinLobbyResponse{success:false,message}`, …,
   `docs/protocol.md` §3) and sends no further v1 field. A client that receives a string id in a
   `LobbyUpdate` it cannot read leaves the lobby (`LeaveLobby`, §3) and reports the reason; it never
   forwards that lobby back to the server or to another peer.
4. **Unknown id with the feature agreed** is a refusal, not a downgrade: a client without the mod that
   defines the mode cannot join or ready, exactly as for a missing variant (§9.1).
5. **The integer keeps its meaning.** Once `game_mode_ids` is agreed, no message carries both forms: the
   field is a string everywhere in that session. There is no per-message switch and no "integer when the
   mode is known".

## 3. The three moves this change needs (checklist)

Nothing here can be done from inside one pull request: the published contract, the server's types and the
first implementation's adapter must move together, in this order.

1. **TF.Net, republished at a new commit** (`github.com/Lilisdev/TF.Net`, today `aa26df8`; the copy in this
   repository is `tfnet/`):
   - `protocol/examples/v0/**` (the 11 files of §1) and `protocol/schema/v0/lobby.json`;
   - `docs/protocol.md` §3 ("Lobby object") and §9.1 (the missing-mod refusal, next to the missing-variant
     rule);
   - `src/TF.Net/Messages/V0Lobby.cs` (`GameData.Mode`);
   - `README.md`'s version mapping: v0 stays integer; the string id is a v1 section of
     `docs/proposals.md`, never a new v0 example.
2. **The matchmaking server** (`Lilisdev`, branch `tfnet-m1`):
   - `protocol/` — the byte-identical copy of the same 11 examples and of `schema/v0/lobby.json`;
   - `src/protocol_examples.rs` — its serde types hold `game_data.mode` as an integer today, so the check
     over every example is the second thing that goes red;
   - the lobby code that stores and compares the mode, and the refusal paths of the new v1 feature.
3. **The first implementation's adapter** (this repository, `src/network/`): the `GameData` mapping stays
   value-for-value, so only its type changes; its conformance tests are the third thing that goes red if
   the two moves above are not done first — they read every example through its own models.

Until the three moves land, this repository keeps v0 as specified: `"Mode": 3`, integer schema, integer
record. Merging the first implementation's `main` (`2454001`, present since `1909ea0`) into a branch that
carries `protocol/` is what forces this proposal to become real work; it is not the base of the current pull
request for that reason.
