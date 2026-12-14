# TF.Net — status (worker)

## Worklist M5 (user: reconcile tfnet/extract, verify, push PR #3; then LightDigest/TF.State; parent steering 11/12: TF.Net named by protocol = TF.Net.Game/Lobby/Matchmaking)
- [done] Read STATUS.md, fetch origin, prove the 3 upstream tfnet/extract commits are contained in tfnet-m1
- [blocked, parent decision needed] Merge origin/main (ec066f6) into tfnet-m1: any current main changes the wire format (GameData.Mode int -> string, 2454001 "feat: mods' game modes online", already in the old main 1909ea0, not only in the 7 new commits). See "Main merge" below
- [todo] Depends on the decision above: port the fork's co-op modes and the int-mode call sites to main's string registry (4 conflicting files + ~20 GameData.Mode uses in 8 files)
- [done] Merged origin/tfnet/extract (008e13d) into tfnet-m1 (b71a78b): the merge changes NO file - all 124 upstream paths are in tfnet-m1, 116 byte-identical and 8 superseded by later M3/M4 commits; TF.EX.slnx kept as the local M4 version (D3), tfnet/protocol untouched
- [done] Proof: `git diff --name-only d6ff59f origin/tfnet/extract` = 123 A + 1 M, 0 D/R; every path exists in HEAD; `git diff --stat 2c84738 b71a78b` (pre-merge HEAD vs merge commit) is empty
- [done] Verify on cloudphone-deploy (~/hf-build/tfnet-m5, load 13-17, nice -n 19, DOTNET_ROLL_FORWARD=Major, ~/dotnet11, refs ~/twm-refs/run/FortRise): TF.Net.Tests 124/0, TF.EX.Protocol.Tests 66 checks 48/51 classes 0 failures, TF.EX.Net.Tests 36 round trips/0
- [done] Push: 008e13d..b71a78b (fast-forward) to tfnet/extract; `gh pr view 3` = OPEN, head b71a78b, base upstream/v0.31.0, 48 commits
- [todo] Push tfnet-m1:tfnet/extract (fast-forward only) and confirm with gh pr view 3
- [todo] LightDigest vector over a real GameState + TF.State/0 field-list schema file (or write down the exact blocker)

### Main merge: why it needs a parent decision (evidence, 11/12)
- Any current main is a wire-format bump: 2454001 changes `GameData.Mode` from `int` to `string` (a mode id: "LastManStanding", "ModName/GameMode"). It is already in the OLD main (1909ea0), not only in the 7 new commits (ec066f6).
- Consequence for TF.Net: the v0 examples say `"Mode": 3` (11 files under tfnet/protocol/examples/v0) and `tfnet/protocol/schema/v0/lobby.json` types Mode as an integer; TF.EX's conformance tests read those examples through TF.EX's own models, so they cannot stay green once main is merged unless `tfnet/protocol` changes. `tfnet/protocol` must stay byte-identical to the published neutral copy (github.com/Lilisdev/TF.Net aa26df8) and to mm-tfnet fa489c9, which still expect the integer.
- Consequence for TF.EX code: the merge is not mechanical. A trial merge (`m5-trial`, discarded) conflicts in 4 files (TF.EX.Core/meta.json, LobbyVersusModeButton.cs, Notification.cs, MatchmakingService.cs); taking upstream's side breaks the fork's own interfaces (IMatchmakingService.SetHostEditing/SetSeatClosed/KickSeat/NotifyCoopEnded, ITfReplayApi.SetGameMode/GetLoadedReplayGameMode/GetLoadedModData/SetRecordingModProvider) - 8 build errors. The union needs a real port: Hyperfold's co-op modes (Quest/DarkWorld, `Utils/CoopLobby.cs`) are not in the new `NetplayGameModes` registry, and ~20 `GameData.Mode` uses in 8 files cast it to `TowerFall.Modes`.
- Options: (A) merge main AND bump v0 to "mode is a string id" (tfnet/protocol + lobby schema + docs/protocol.md), tests green again here, but the published TF.Net repo and the matchmaking server's serde types must be republished/updated by the parent (cross-repo); (B) keep PR #3 on its current base (upstream/v0.31.0) with the green tree, and do the main merge + spec bump as its own milestone once TF.Net and the server move; (C) merge main and keep the integer spec -> conformance tests red, rejected.
- Applied default until the parent answers: (B) - the branch stays verified, pushed and coherent; nothing in main was force-pinned or dropped.
- TF.EX.slnx during the tfnet/extract merge: auto-merge produced upstream's union (TF.EX.Net + /tfnet/ + /tests/); resolved to the local M4 version (D3, the file says which projects are built by path) because the brief says the local M2-M4 state wins on the 8 differing files. Note: keeping upstream's version is a one-line revert if the parent prefers the projects in the solution.
- [todo] M5 split by protocol: docs matchmaking.md/lobby.md/game.md + protocol.md as index; namespaces TF.Net.Matchmaking/Lobby/Game; examples+vectors under protocol/{matchmaking,lobby,game}; per-message old->new mapping table in STATUS.md

## Worklist M4 (user 11/12: "TF.Net doit parler de TF.EX uniquement dans son Readme, d'un point de vue protocol et code, la dépendance sera dans l'autre sens") — done
- [done] Baseline at 8250b1e (cloudphone-deploy): TF.Net.Tests 119/0, ProtocolTests 66 checks 48/51 classes 0 fail, TF.Net.TfEx.Tests 36 round trips/0 (the brief's 75/42 are the M1/M2 figures; M3 already brought them to 66/36)
- [done] tfnet/ self-contained: README.md (the only file naming TF.EX: what TF.Net is, TF.EX = first implementation, where its conformance tests live, version mapping), docs/ (protocol, proposals, state-size, tfnet-module), protocol/, src/TF.Net, tests/TF.Net.Tests, proposals/ (C# + v1 examples/schemas/vectors under proposals/protocol)
- [done] Aligned with the already-published neutral TF.Net (github.com/Lilisdev/TF.Net aa26df8, by another session): tfnet/protocol, tfnet/docs/protocol.md, tfnet/src are byte-identical to it; tfnet/protocol is byte-identical to mm-tfnet fa489c9 (manifest format 2, key "parse", no tfex keys)
- [done] TF.EX side depends on TF.Net: src/network/TF.EX.Net (adapter TfExV0, ProjectReference tfnet/src/TF.Net + TF.EX.Domain), tests/TF.EX.Protocol.Tests (was tests/ProtocolTests), tests/TF.EX.Net.Tests (was tests/TF.Net.TfEx.Tests); TF.EX's expectations (old manifest keys tfex, tfex_dropped, tfex_added, tfex_tag_only) now in tests/TF.EX.Protocol.Tests/TfExExpectations.cs; TF.EX code references (old protocol.md §9 file:line) in docs/tfex-conformance.md
- [done] Naming + dependency test in tfnet/tests/TF.Net.Tests/DependencyTests.cs (case-insensitive scan for TF.EX / TfEx / TF-EX / DShad outside README.md, bin, obj, .git; TF.EX.Domain / TF.EX.Net references forbidden)
- [done] Validation (cloudphone-deploy, DOTNET_ROLL_FORWARD=Major, refs ~/twm-refs/run/FortRise): TF.Net.Tests 124/0 (119 + 5 naming checks); TF.EX.Protocol.Tests 66 checks, 48/51 classes, 0 failures; TF.EX.Net.Tests 36 round trips/0; validate_examples 88/0; proposals generate_vectors --check 7/0. Negative checks fail as expected: "TF.EX" planted in tfnet/docs/protocol.md, "tfex" in a .cs, "TfEx" in proposals/README.md, a TF.EX.Domain ProjectReference in TF.Net.csproj, a v1 example (TF.Net.Tests + TF.EX.Protocol.Tests), a corrupted LobbyUpdate example (TF.EX.Net.Tests + TF.EX.Protocol.Tests); all green again after restore
- [done] protocol identical: diff -rq tfnet/protocol /tmp/mm-tfnet/protocol empty; mm-tfnet needs no change (fa489c9 already neutral)
- [pending] Rust cargo test not re-run: mm-tfnet unchanged since fa489c9 (its commit reports cargo test 91/0); cloudphone-deploy load ~19 (> 9.5) and docker needs the radix sudo route
- [done] git diff vs 8250b1e under src/network: only new files (src/network/TF.EX.Net/*); src/state untouched
- [done] Commit 61d0b24 (fork, tfnet-m1); mm-tfnet: no commit needed (head fa489c9)
- [todo] (parent) push 61d0b24; optionally re-run mm-tfnet cargo test when load < 9.5

Decisions M4 (safest defaults, no question asked):
- D1: follow the published TF.Net (manifest format 2, key "parse", "extended"/"base-only" vocabulary) instead of inventing client_* manifest keys; TF.EX-specific expectations live on TF.EX's side.
- D2: tfnet/protocol stays exactly the shared copy; the proposals' protocol files moved to tfnet/proposals/protocol (vectors regenerated: example mod id "DShad.TF.EX" renamed "Example.Netcode", which changes two proposal hashes; nothing reads them).
- D3: TF.EX.slnx unchanged (it never listed the TF.Net/test projects; they build by path).
- D4: TF.EX.Net.Tests compiles TfExExpectations.cs by link from TF.EX.Protocol.Tests (no new shared project).
- D5: ntfy not sent (task rule "no ntfy"); progress kept here.

## Worklist M2
- [done] Read protocol.md / tfnet-module.md / state-size.md / PROPOSAL 2.2+5
- [done] src/tfnet/TF.Net.Api + TF.Net: records/interfaces (NetModDeclaration/Kind/StateExtension, SessionAgreement/NetConfig, StateSchema, digest contract, desync state machine, v1 messages); BCL only
- [done] Dependency test (tests/TF.Net.Tests) (System.Reflection.Metadata): only System.*/netstandard/mscorlib/TF.Net.Api
- [done] protocol/vectors v1 + rules in protocol.md §10.5/§11.2/§11.4: Python reference (--check), C# TF.Net.Tests 315/0, Rust mm-tfnet 100/100 (9 new protocol_vectors), negative checks fail as expected (mm-tfnet 6f6a6d1); protocol/ identical in both worktrees
- [done] src/tfnet/TF.Net.TfEx adapter (TfExV0) + tests/TF.Net.TfEx.Tests: 42 round trips over 11 TF.EX classes, 0 failures (negative check fails as expected); ProtocolTests still 75/0; TF.EX sources untouched (git diff empty)
- [done] Parent steering: browser M0 numbers in docs/state-size.md §2.1 (commit 7b9c5bb)
- [done] WIP commits in both worktrees (no push), final report

Plan (M2): net10.0 like TF.EX. TF.Net.Api = declarations (NetModKind, NetModDeclaration, StateExtension,
NetMods, [assembly: NetplayMod]) + IGameStateHost contract. TF.Net = v0 records (Lobby/Player/CustomMod/MatchEnded),
v1 messages (System.Text.Json), SessionAgreement/NetConfig + canonical JSON/SHA-256 hashing, StateSchema, digest
encoding + xxHash64 (definition, used by vectors), DesyncStateMachine (pure). Vectors generated by an independent
Python script, checked by C# and Rust (hand SHA-256/xxHash64 in the Rust test: no new crates).
Parent steering applied: browser M0 numbers in docs/state-size.md §2.1.
v1 examples (StartLobby-agreement, TFN Agreement/Refuse, UpdatePlayer-agreement) now carry real hashes (= vectors/agreement.json case 0); extension version is an integer.
Note: ntfy forbidden by this task ("no ntfy"); progress kept here.

## Worklist M1 (done)
- [done] Read proposal + server msg.rs / ws_handler / state / relay / signaling, TF.EX Models/WebSocket + serializer
- [done] protocol/ (seed of the shared "tfnet-protocol" folder): examples + manifest + JSON Schema + conformance runner; identical copy in /tmp/mm-tfnet/protocol
- [done] Rust cargo test (91/91 incl. 5 protocol_examples; negative check fails as expected) over protocol/examples (docker on cloudphone-deploy)
- [done] C# tests/ProtocolTests (75 checks, 48/51 classes, 3 unused; negative check fails as expected) over protocol/examples with TF.EX's model sources + MessagePack→JSON serializer
- [done] docs/protocol.md: every server-facing protocol (ws, lobbies, quick play, signaling, ping, relay, match lifecycle/reports, peer↔peer), v1 (Hello/caps, SessionAgreement = NetConfig + state schema + mods/DLLs, digests, desync, PeerControl), compatibility with current TF.EX, extra proposed sections A–J
- [done] docs/tfnet-module.md: D1 mod layout, dependency rules (definitions only, no game refs, checkable), mod/DLL declaration API, migration order (adapter over unmodified TF.EX first)
- [done] docs/state-size.md (M0 offline): snapshot size estimate + LightDigest fields
- [done] commits in both worktrees, final report

Steering applied: D1 confirmed; mod declaration API; shared protocol folder; every server protocol; SessionAgreement;
only state/logic mods + every DLL compared; TF.Net defines (does not compute) state; TF.EX-compat hard requirement.
Parent steering applied: browser M0 numbers in docs/state-size.md §2.1.
v1 examples (StartLobby-agreement, TFN Agreement/Refuse, UpdatePlayer-agreement) now carry real hashes (= vectors/agreement.json case 0); extension version is an integer.
Note: ntfy forbidden by task rules ("no ntfy"); progress kept here.

Finding: TF.EX sends empty messages as [] ({"GetLobbies":[]}); serde accepts it from bytes (from_slice) only.

## Open (not in this task's scope; for the parent)
- [todo] LightDigest vector over a real GameState + TF.State/0 field-list schema file (needs TF.State)
- [todo] Decide schema base name: "TF.State/0" (docs/TF.Net) vs GetStateSchemaVersion() "TF.State/1"
- [done 11/12 M4] TF.Net.TfEx shipped on TF.EX's side as src/network/TF.EX.Net; [todo] confirm code-point key order for JS consumers
- [todo] Browser measurement still missing: 4 players, phone, AOT
- [todo] Confirm: TF.Net.TowerFall stays out of TF.Net (peer implementation); Hyperfold.Inner declared Gameplay

## Worklist M3-spec (parent steering 11/12: "TF.Net must invent nothing, it only specifies TF.EX") — done
- [done] docs/protocol.md: §0-8 (v0 as spoken) + §14-15 kept; every invented part moved to docs/proposals.md ("NOT part of TF.Net: proposals only, nothing implemented in TF.EX")
- [done] new §9: TF.EX's own mechanisms with file:line (lobby CustomMod list + WiderSet/variant checks + version notice, GetDesyncRiskMods, game files/platform warnings, GGRS Fletcher-16 checksum every 120*fps/60 ticks + DesyncDetected handling (log + desync report, match goes on), MatchEnded checksum = uppercase SHA-256 of last captured state, Player.InputDelay = the only netplay setting on the wire, fixed GGRS settings, fork-only input flags)
- [done] protocol/: 25 v1 examples + v1 schemas + vectors + generate_vectors.py -> protocol/proposals/ (read by no test); v0 StartLobby schema no longer refers to v1; MatchEnded.json checksum fixed to uppercase (TF.EX writes Convert.ToHexString); mirrored byte-identical in /tmp/mm-tfnet
- [done] src/tfnet: kept TF.Net (v0 records, BCL only, no ProjectReference) + TF.Net.TfEx adapter; TF.Net.Api, Agreement, Desync, State, CanonicalJson, V1/TFN messages, Player.Agreement, TfExV0.ToTfEx(StateMod) -> src/tfnet-proposals/ (no csproj: excluded from builds) or deleted
- [done] docs/tfnet-module.md rewritten ("TF.Net = the specification of TF.EX's network behaviour and wire format, plus conformance tests"; shipping as a mod out of scope)
- [done] tests (cloudphone-deploy, DOTNET_ROLL_FORWARD=Major, refs ~/twm-refs/run/FortRise as in M1): TF.Net.Tests 119 passed/0; ProtocolTests 66 checks, 48/51 classes, 0 failures; TF.Net.TfEx.Tests 36 round trips/0; negative check (a v1 example put back in examples/) fails both suites as expected; Rust mm-tfnet cargo test 91 passed/0 (protocol_vectors removed from the build); validate_examples.py 88 examples, 0 failures
- [dropped] Lili.TF.Net FortRise mod packaging (hyperfold tfnet-m3 left as WIP 184b6b3, not to merge)

Decisions (safest defaults, no question asked):
- S1: invented C# code kept, not deleted, under src/tfnet-proposals/ without a project file (cheaper to revive; nothing compiles it).
- S2: mm-tfnet/src/protocol_vectors.rs deleted from the tree (git history 6f6a6d1 keeps it): the server must not test invented rules.
- S3: line refs are the fork's (9cd7261); upstream v0.31.0 has the same logic at nearby lines; fork-only items marked.
- S4: libs/ (stripped refs, tracked by upstream) cannot run the tests (TypeLoadException): the test runs use ~/twm-refs/run/FortRise, as M1 did.
- S5: docs/state-size.md kept (measurements of TF.State as it is), its LightDigest part marked as a proposal.

## M5 — TF.Netplay.Protocols (parent, 14/12, after the worker's 429)

- [done] `tfnet/docs/protocols.md`: the index — three protocols in dependency order (Matchmaking, Lobby,
  Game), what each must state, `TF.Netplay.UI` uncoupled from the protocols, the values TF.EX fixes
  (240 Hz tick, rollback policy and window, input-delay window) quoted with their file:line rule, and the
  old-section → new-protocol mapping.
- [done] the specification actually split, keeping its numbering: `matchmaking.md` (§2, §4, §5),
  `lobby.md` (§3), `game.md` (§6–§9); `protocol.md` keeps §0, §1, §14, §15 and points at them.
  Checked mechanically: every line of the original document is present in one of the four files (0
  missing).
- [done] where the vectors live, and why they are not moved: `examples/v0/` stays grouped by direction
  (`server/`, `client/`, `signaling/`, `relay/`), with the directory → protocol table in `protocols.md`.
- [done] `--protocol matchmaking|lobby|game` in `tfnet/protocol/conformance/validate_examples.py`: 36 / 40 /
  12 examples, 0 failures each, 88 together; the manifest/disk consistency check still covers every
  example, and an example with no protocol makes the runner refuse.
- [done] the same filter in `TF.Net.Tests` (`--protocol`), and the protocol moved **into the manifest** so
  Python and C# read one source: 212 checks 0 failures unfiltered, 144 / 159 / 121 filtered, each run
  saying that the coverage check is skipped when filtered.
- [done] naming rule relaxed where the user's rule requires it: the docs may name the reference
  implementation (it is the authority on the fixed values), code/projects/vectors still may not. Tests
  124/0 with the root at `tfnet` (in this fork TF.Net lives under `tfnet/`, so the old `… dll protocol .`
  scanned the whole repository and flagged the adapter's own directory).
- [done] the `TF.State/0` field list: `tfnet/protocol/state/tf-state-0.json`, generated from
  `src/state/TF.State.Domain` by `tfnet/tools/state_fields.py` (103 classes, 868 keys), with a `--check`
  mode so the committed file cannot drift from the model. Three model shapes the parser had to handle:
  keyed public **fields** (PlayerCorpse), commented-out `[Key(7)]` lines, and classes sharing a file.
- [done] the checksum rule written down where a second implementation needs it (`docs/game.md`, Game):
  SHA-256 over the MessagePack bytes of the state captured at the match's end, upper-case hex —
  `MatchmakingService.LastStateChecksum()` over `ExFlags.LastCapturedState` (v0.31.0).
- [todo] the **vector** for it, and the exact steps: run a match, dump `ExFlags.LastCapturedState` at the
  end, ship the bytes with their SHA-256. Until then the field list and the rule are checkable, agreement
  on a real snapshot is not.
- [done] `TF.Netplay.UI` as its own project, uncoupled (user 14/12): `INetplayView` gives a screen what
  the protocols said (phase, lines, allowed actions, status) and `INetplayCommands` asks for a protocol
  action by name; no message shape, no timing, no right lives there. The dependency test asserts the
  project references `TF.Net` and nothing else, and carries no PackageReference. Builds; suite 214/0.
