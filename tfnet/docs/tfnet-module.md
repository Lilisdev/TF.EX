# TF.Net: what it is, what it holds, dependency rules

**TF.Net = the specification of TowerFall netplay's network behaviour and wire format as they are, plus
conformance tests.** It invents nothing. Which client implements it, at which version, is in `README.md`
(the only file of this folder that names an implementation). Whether TF.Net ever ships as a FortRise mod is
**out of scope**. An earlier design (TF.Net as a definitions-only mod with v1 agreement, digests, desync
state machine and a mod declaration API) is not part of TF.Net: its proposals are in `docs/proposals.md`,
its code in `proposals/` (outside every build).

## 1. What TF.Net is

Paths are relative to the `tfnet/` folder.

| Part | Where | What it holds |
|---|---|---|
| Specification | `docs/protocol.md` | every protocol a client speaks with the matchmaking server, signaling, the relay and its peers (§2-8), and the client behaviour around them: lobby mods, desync-risk mods, game files/platform warnings, GGRS checksum and desync handling, `MatchEnded` report, input delay and the fixed netplay settings, input flags (§9) |
| Shared protocol folder | `protocol/` (identical copy in the matchmaking server, `protocol/`) | JSON Schemas (`schema/v0`) and one example per message case (`examples/v0`, `examples/manifest.json`): only what is really sent or received today |
| Conformance tests | `protocol/conformance/validate_examples.py` (schemas), the server's `src/protocol_examples.rs` (its serde types), each client's own test (`README.md`) | every example goes through each side and comes back unchanged |
| C# records | `src/TF.Net` (BCL only) | records of the v0 messages: `Lobby`, `Player`, `GameData`, `CustomMod`, `Series`, `RankedSeat`, `EndGameVote`, `MatchEnded`, `SeatStats` and the `/ws` bodies that carry them; checked by `tests/TF.Net.Tests` (every v0 example read and written back unchanged, dependency rules) |
| Proposals (not TF.Net) | `docs/proposals.md`, `proposals/` (with its `protocol/` folder) | v1 ideas, examples, vectors and reference code; built and run by nothing |

## 2. What TF.Net is not

- It adds no message, field, hash, digest, handshake, state machine or declaration API. If no client or
  server does it today, it is not in TF.Net (it may be in `docs/proposals.md`, marked as a proposal).
- It computes no state, runs no rollback, sends nothing and changes no behaviour of a client or the server.
- It does not decide packaging: no `meta.json`, no FortRise module, no kit entry.

## 3. Dependency rules (checked)

1. `TF.Net` references **only the BCL** (`System.*`, `netstandard`, `mscorlib`): its project has no
   `PackageReference`, no `ProjectReference` and no `Reference`. Checked by
   `tests/TF.Net.Tests/DependencyTests.cs` on the built DLL (`System.Reflection.Metadata`) and on the
   `.csproj`, with a self-check that the rule does catch a forbidden reference (game, FortRise, Harmony,
   MessagePack, client assemblies).
2. Clients depend on TF.Net, never the reverse. An adapter between a client's own types and TF.Net's records,
   and the client's conformance tests, live with the client.
3. No file of this folder except `README.md` names a client implementation. Checked by the same test (a
   case-insensitive scan of every file outside `bin/`, `obj/` and `README.md`).

## 4. Keeping the specification true

- A change of the wire format or of a behaviour of `docs/protocol.md` §9 is a change of the specification:
  update the examples (`protocol/examples`, then the same copy in the matchmaking server), the schemas, and
  TF.Net's records if they mirror the message.
- Where the description and what is spoken disagree, what is spoken wins (`docs/protocol.md` §14) and the
  description is fixed (example: 11/12, `MatchEnded.checksum` is uppercase hex; the example was lowercase).
- Commands: `docs/protocol.md` §15.

## 5. What moved out on 11/12 (not part of TF.Net)

| Moved | To |
|---|---|
| v1 / TFN / agreement / desync / mod declaration text | `docs/proposals.md` |
| 25 v1 examples, v1 schemas, v1 vectors, `generate_vectors.py` | `proposals/protocol/…` (read by no test) |
| `TF.Net.Api` (NetModKind, NetModDeclaration, NetMods, StateExtension, IGameStateHost), agreement (SessionAgreement, NetConfig, AgreementHash, DllSet, AgreementMods), CanonicalJson, state schema + digest (StateSchema, StateSchemaHash, DigestWriter, XxHash64), DesyncStateMachine, V1 + TFN messages, `Player.Agreement`, and their tests | `proposals/` (no project file, not compiled) |
| server-side vector checks | removed from the server's build (kept in its history) |
