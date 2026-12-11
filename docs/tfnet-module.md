# TF.Net: the specification of TF.EX's network behaviour and wire format

Status (11/12, user: "TF.Net must invent nothing, it only specifies TF.EX"): **TF.Net = the specification of
TF.EX's network behaviour and wire format as they are, plus conformance tests.** Reference: the TF.EX fork at
9cd7261 and upstream TF.EX v0.31.0. Whether TF.Net ever ships as a FortRise mod is **out of scope**. The
previous design note (TF.Net as a definitions-only FortRise mod with v1 agreement, digests, desync state
machine and a mod declaration API) is not part of TF.Net any more: its proposals are in `docs/proposals.md`,
its code in `src/tfnet-proposals/` (outside every build).

## 1. What TF.Net is

| Part | Where | What it holds |
|---|---|---|
| Specification | `docs/protocol.md` | every protocol TF.EX speaks with the matchmaking server, signaling, the relay and its peers (§2-8), and TF.EX's own mechanisms around them, with file:line references: lobby mods, desync-risk mods, game files/platform warnings, GGRS checksum and desync handling, `MatchEnded` report, input delay and the fixed netplay settings, fork-only input flags (§9) |
| Shared protocol folder | `protocol/` (identical copy in the matchmaking server, `mm-tfnet/protocol`) | JSON Schemas (`schema/v0`) and one example per message case (`examples/v0`, `examples/manifest.json`): only what TF.EX really sends or receives |
| Conformance tests | `tests/ProtocolTests` (TF.EX's own classes and serializer), `mm-tfnet/src/protocol_examples.rs` (the server's serde types), `protocol/conformance/validate_examples.py` (schemas) | every example goes through each side and comes back unchanged |
| C# records | `src/tfnet/TF.Net` (BCL only) | records that mirror TF.EX's v0 models: `Lobby`, `Player`, `GameData`, `CustomMod`, `Series`, `RankedSeat`, `EndGameVote`, `MatchEnded`, `SeatStats` and the `/ws` bodies that carry them; checked by `tests/TF.Net.Tests` (every v0 example read and written back unchanged, BCL-only dependency rule) |
| Adapter | `src/tfnet/TF.Net.TfEx` | `TfExV0`: TF.EX's unchanged `Models/WebSocket` classes ⇄ TF.Net's records, value for value; checked by `tests/TF.Net.TfEx.Tests` with TF.EX's own MessagePack serializer, both directions |

## 2. What TF.Net is not

- It adds no message, field, hash, digest, handshake, state machine or declaration API. If TF.EX does not do
  it today, it is not in TF.Net (it may be in `docs/proposals.md`, marked as a proposal).
- It computes no state, runs no rollback, sends nothing and changes no behaviour of TF.EX or the server.
- It does not decide packaging: no `meta.json`, no FortRise module, no kit entry.

## 3. Dependency rules (checked)

1. `TF.Net` references **only the BCL** (`System.*`, `netstandard`, `mscorlib`): its project has no
   `PackageReference`, no `ProjectReference` and no `Reference`. Checked by
   `tests/TF.Net.Tests/DependencyTests.cs` on the built DLL (`System.Reflection.Metadata`) and on the
   `.csproj`, with a self-check that the rule does catch a forbidden reference.
2. `TF.Net.TfEx` is the only project that references TF.EX (`TF.EX.Domain`); TF.Net never does.
3. TF.EX's sources and solution are unchanged by TF.Net (`git diff 9cd7261 -- src/network src/state` is
   empty on this branch). The TF.Net projects are built by path, not through `TF.EX.slnx`.

## 4. Keeping the specification true

- A change of TF.EX's wire format or of a mechanism of `docs/protocol.md` §9 is a change of the
  specification: update the examples (`protocol/examples`, then the same copy in `mm-tfnet/protocol`), the
  schemas, TF.Net's records if they mirror the model, and the line references.
- Where the description and TF.EX disagree, TF.EX wins (`docs/protocol.md` §14) and the description is fixed
  (example: 11/12, `MatchEnded.checksum` is uppercase hex, `Convert.ToHexString`; the example was lowercase).
- Commands: `docs/protocol.md` §15.

## 5. What moved out on 11/12 (not part of TF.Net)

| Moved | From | To |
|---|---|---|
| v1 / TFN / agreement / desync / mod declaration text (old §8.2, §9-13, v1 rules of §0.2, §1, §7, §14) | `docs/protocol.md` | `docs/proposals.md` |
| the previous TF.Net design note (FortRise mod layout, declaration API, migration plan) | `docs/tfnet-module.md` | this file's history (`git show 347d332:docs/tfnet-module.md`); its proposals are summarized in `docs/proposals.md` |
| 25 v1 examples, v1 schemas, v1 vectors, `generate_vectors.py` | `protocol/examples/v1`, `protocol/schema/v1`, `protocol/vectors`, `protocol/conformance` | `protocol/proposals/…` (read by no test) |
| `TF.Net.Api` (NetModKind, NetModDeclaration, NetMods, StateExtension, IGameStateHost), agreement (SessionAgreement, NetConfig, AgreementHash, DllSet, AgreementMods), CanonicalJson, state schema + digest (StateSchema, StateSchemaHash, DigestWriter, XxHash64), DesyncStateMachine, V1 + TFN messages, `Player.Agreement` | `src/tfnet/` | `src/tfnet-proposals/` (no project file, not compiled) |
| their tests (VectorTests, AgreementModsTests, the v1/TFN parts of ExampleTests) | `tests/TF.Net.Tests` | `src/tfnet-proposals/tests/` (VectorTests, AgreementModsTests); the v1/TFN example checks deleted |
| `TfExV0.ToTfEx(StateMod)` (a v1 mod as a lobby entry) | `src/tfnet/TF.Net.TfEx` | deleted (it mapped an invented type) |
| server-side vector checks | `mm-tfnet/src/protocol_vectors.rs` | removed from the server's build |
