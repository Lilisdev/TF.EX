# TF.Net, the module

Status: design note for M1 (user decision D1 confirmed on 10/12: **TF.Net is a separate FortRise
mod**; TF.EX and Hyperfold depend on it; Hyperfold does not load TF.EX's UI). No code has moved
yet. The wire protocol is in `docs/protocol.md`, the shared definitions in `protocol/`.

## 1. What TF.Net is, and what it is not

TF.Net **contains definitions only**:
- the message types of every protocol (server `/ws`, signaling, relay, TFN peer control) and the
  versioning/capability rules;
- the `SessionAgreement` (NetConfig, state schema hash, mods, DLLs, content, RNG, platform) and
  its hashing rules;
- the **state schema** (v0 = TF.State's current model), the **extension mechanism** by which mods
  add their own state, and the **digest definition** (algorithm + test vectors);
- the contracts (interfaces, events, records) that a peer implementation and the UIs use.

TF.Net **does not** compute, capture, restore or simulate game states, run rollbacks, own a GGRS
session, draw anything or read devices. Those are the **peer implementation**'s job: TF.State
(capture, restore, digest computation over the schema), TF.EX's game binding (frame loop, GGRS,
inputs, transports), and the UIs (TF.EX's screens, Hyperfold.Inner).

## 2. Mod layout (FortRise)

```
Mods/TF.Net/                       FortRise mod id "Lili.TF.Net" (name to confirm), version 1.0.0
  meta.json
  TF.Net.Api.dll                   contracts: INetClient, NetEvent records, IGameStateHost contract,
                                   NetMods.Declare / [assembly: NetplayMod], IStateSchemaExtension
  TF.Net.dll                       definitions: messages v0/v1 (System.Text.Json source-generated),
                                   SessionAgreement + canonical hash, state schema v0 + extension
                                   registry, digest algorithm (xxHash64 over a field list), TFN
                                   envelope codec, caps rules
  protocol/                        copy of tfnet-protocol (schemas, examples) for runtime self-checks
```

`TF.Net.TowerFall` from the proposal (frame loop, Harmony patches, IGameStateHost implementation)
is **not** part of TF.Net under the 10/12 correction "TF.Net does not compute states": it stays in
the peer implementation (TF.EX's game binding, later possibly its own mod `TF.Net.Game`, still a
consumer of TF.Net).

`meta.json`:

```json
{
  "name": "Lili.TF.Net",
  "version": "1.0.0",
  "author": "Lilisdev",
  "description": "TowerFall netplay protocol definitions: messages, session agreement, state schema, mod declarations",
  "dll": "TF.Net.Api.dll",
  "priority": "High",
  "tags": ["Library", "API"],
  "dependencies": [{ "name": "FortRise", "version": "5.5.0-beta.4" }]
}
```

Consumers:

| Mod | meta.json dependency on TF.Net | Notes |
|---|---|---|
| TF.EX (fork) | `dependencies: [{ "name": "Lili.TF.Net", "version": "1.0.0" }]` + TF.State as today | implements the peer side; its UI is a client of TF.Net.Api |
| TF.State | `optionalDependencies: Lili.TF.Net` | registers schema v0 and the digest computation (implements a TF.Net contract) |
| Hyperfold.Inner | `dependencies: Lili.TF.Net`; TF.EX stays optional (until M7: the peer implementation is still TF.EX's) | never loads TF.EX's UI once the peer side is split out |
| any gameplay mod | `optionalDependencies: Lili.TF.Net` | declares itself (section 5) |

**Load order under FortRise.** FortRise loads each mod into its own `ModAssemblyLoadContext` and
resolves a mod's dependencies from the dependency's context, so every consumer shares the single
`TF.Net.Api.dll` loaded by `Lili.TF.Net` (one type identity for `NetMods`, `NetEvent`, ...).
Ordering: `priority: High` plus being a declared dependency makes TF.Net load before TF.State,
TF.EX and Hyperfold. Declarations made from a mod's `Load()` are therefore always accepted; the
agreement (DLL list, mod list) is frozen only when the first lobby is created/joined, after every
mod's `Initialize`. Risk to verify early (proposal §5): two dependents of one library mod in
separate load contexts, and the browser's baked Harmony list (TF.Net has no patches, so nothing to
bake).

## 3. Dependency rules (checkable)

1. `TF.Net.Api` and `TF.Net` reference **only the BCL** (`System.*`). No `TowerFall`, `Monocle`,
   `FNA`, `FortRise` UI, `0Harmony`, `MonoMod`, `TF.EX.*`, `TF.State.*`, `MessagePack` (the TFN
   envelope is a short fixed array: a small hand-written MessagePack writer/reader is enough).
   Exception to decide at M2: `FortRise` itself only if the declaration attribute must be read by
   FortRise; default is no.
2. TF.EX, TF.State, Hyperfold.Inner, the servers depend on TF.Net (C#) or on `tfnet-protocol`
   (Rust, JS). **Never the reverse.**
3. Check (done in M2: `tests/TF.Net.Tests/DependencyTests.cs`, which also checks the csproj
   files and that the rule catches a real forbidden reference): a test that loads `TF.Net.Api.dll` and `TF.Net.dll` with
   `System.Reflection.Metadata` and fails on any `AssemblyReference` whose name is not in
   `{System.*, netstandard, mscorlib, TF.Net.Api}`:

   ```csharp
   using var pe = new PEReader(File.OpenRead(path));
   var md = pe.GetMetadataReader();
   var bad = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name))
       .Where(n => !(n.StartsWith("System") || n is "netstandard" or "mscorlib" or "TF.Net.Api")).ToList();
   if (bad.Count > 0) fail($"TF.Net references {string.Join(", ", bad)}");
   ```

   plus the project-level rule: `TF.Net*.csproj` have no `ProjectReference` other than
   `TF.Net.Api` and no `FortRise.Configuration` package (it injects TowerFall/FNA references,
   see its `.targets`).

## 4. What moves out of TF.EX first (no behaviour change)

State after M2 (branch `tfnet-m1`): `src/tfnet/TF.Net.Api` (declarations: `NetModKind`,
`NetModDeclaration`, `StateExtension`/`StateField`/`StateRole`, `NetMods`, `[assembly: NetplayMod]`,
`IGameStateHost`), `src/tfnet/TF.Net` (v0 lobby/match records, v1 and TFN messages, `SessionAgreement`
+ `AgreementHash`/`DllSet`/`AgreementMods`, `StateSchema`/`StateSchemaHash`, `DigestWriter` + `XxHash64`,
`DesyncStateMachine`), both net10.0 like TF.EX and BCL only; `src/tfnet/TF.Net.TfEx` (adapter
`TfExV0`: TF.EX's Lobby/Player/GameData/CustomMod/Series/RankedSeat/MatchEnded and the message bodies
that carry them ⇄ TF.Net v0 records). TF.EX's sources and solution are unchanged; the new projects
are built by path. Tests: `tests/TF.Net.Tests` (no game reference) and `tests/TF.Net.TfEx.Tests`
(needs the game's reference assemblies, as `tests/ProtocolTests`).

Order follows the compatibility rule of `docs/protocol.md` §14: **TF.Net first, as definitions +
an adapter over unmodified TF.EX; TF.EX refactor only afterwards.**

| Step | Moves / is added | TF.EX change |
|---|---|---|
| T1 (= this M1) | `protocol/` (schemas, examples, conformance) in the fork and in the server | none (tests only) |
| T2 | `TF.Net.Api` + `TF.Net` projects: v0 message records *equivalent* to `Models/WebSocket/*` (checked by the same examples), SessionAgreement, schema v0 description, declarations API | none |
| T3 | adapter: `INetClient` implemented over `IMatchmakingService` / `INetplayManager` (the proposal's M2), shipped inside TF.EX's folder first | TF.EX registers the adapter at load; no wire change |
| T4 | `ModCollections.GetDesyncRiskMods` and the "NON-COSMETIC MODS" warning read TF.Net declarations first, falling back to today's rules (no DLL / hard-coded list / `HasStateEvents`) | additive |
| T5 | TF.Net becomes its own FortRise mod (`Lili.TF.Net`); TF.EX's meta.json depends on it | packaging only |
| later | TF.EX's services emit `NetEvent`s, Hyperfold switches to TF.Net.Api, v1 (Hello, agreement, digests) behind caps | the refactor proper (proposal M4-M10) |

## 5. Mod declaration API (TF.Net.Api)

### 5.1 Why

Today the only signal is `ModCollections.GetDesyncRiskMods`
(`src/network/TF.EX.Core/Api/ModCollections.cs:57-99`): every loaded mod with a DLL is a risk
unless it has no DLL (`:67`), is in a hard-coded list (`NetplaySafeMods`: TF.EX, TF.State,
TF.Replay, TF.InputDisplayer, Teuria.WiderSet, `FortRise*`, `:16-23,50-55`), or registered state
events with TF.State (`HasStateEvents`, `:69`; exemption propagates to dependencies, `:73-92`).
The outcome is a local warning only ("NON-COSMETIC MODS CAN DESYNC NETPLAY" + "DETECTED: ...",
`src/network/TF.EX.Patchs/Engine/TFGame.cs:650-673`; "YOUR GAME FILES ARE MODIFIED - NETPLAY MAY
DESYNC" from `GameFilesIntegrity`, `:675-686`, `src/network/TF.EX.Domain/Utils/GameFilesIntegrity.cs`,
Windows-only scan). On the wire, only `Lobby.Mods: [CustomMod{Name, Data{Version}}]`
(`src/network/TF.EX.Domain/Models/WebSocket/Lobby.cs:281-286`) carries WiderSet and the owners of
custom variants in use (`TF.EX.Patchs/Scene/MainMenu.cs:2198-2236`); only WiderSet and missing
variants are enforced on join (`MainMenu.cs:1530-1564`). Mods without state that want to avoid the
warning must register a fake empty state (Hyperfold: `Hyperfold.Inner/Touch/NetplayDeclaration.cs`).

### 5.2 API

```csharp
namespace TF.Net.Api;

public enum NetModKind
{
    Cosmetic,    // drawing only (skins, effects, HUD). Never listed, never compared.
    LocalOnly,   // UI, page, input remap, menus, tools: changes nothing simulated. Never listed.
    Gameplay,    // changes state or logic: listed and must match on every peer.
}

public sealed record NetModDeclaration
{
    public required string Id { get; init; }                 // FortRise mod name, e.g. "Lili.ExampleBot"
    public required string Version { get; init; }            // exact version compared for Gameplay
    public required NetModKind Kind { get; init; }
    public IReadOnlyList<string> Assemblies { get; init; } = []; // DLLs this declaration covers (default: the mod's own)
    public IReadOnlyList<StateExtension> StateExtensions { get; init; } = [];
    public IReadOnlyList<string> RngStreams { get; init; } = [];  // named streams it draws from, e.g. "gameplay"
    public Func<IReadOnlyDictionary<string, string>>? MatchSettings { get; init; } // values that must match; hashed
    public bool RequiresOnEveryPeer { get; init; } = true;   // false: optional content (e.g. a variant pack)
}

public sealed record StateExtension(string Key, int Version, IReadOnlyList<StateField>? Fields);
public sealed record StateField(string Name, StateFieldType Type, StateRole Role);
public enum StateRole { Gameplay, Cosmetic, Bookkeeping }

public static class NetMods
{
    public static void Declare(NetModDeclaration declaration);   // call from the mod's Load()
    public static IReadOnlyList<NetModDeclaration> Declared { get; }
}

// For mods that cannot run code early (or should not reference TF.Net at run time):
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class NetplayModAttribute(NetModKind kind) : Attribute
{
    public NetModKind Kind { get; } = kind;
    public string? Id { get; init; }
}
```

Rules:
- **Undeclared DLL mods** (and any undeclared DLL, see protocol §10.4) = Gameplay-unknown: listed
  and compared by id + version (+ DLL hash). Safe default; the lobby policy may relax it to a
  warning for casual lobbies, never for ranked.
- **Cosmetic / LocalOnly** declarations remove the mod (and its DLLs) from the agreement entirely:
  not listed, not compared, not sent.
- **Gameplay** declarations enter `SessionAgreement.mods` as `{id, version, schema_ext, settings}`
  where `schema_ext` = hash of the `StateExtensions` and `settings` = hash of `MatchSettings()`.
- State storage stays TF.State's (`RegisterStateEvents(mod, key, save, load)` → `GameState.
  AdditionnalData`); the declaration only *describes* it so the schema hash and the digest can
  cover it. TF.State reads `NetMods.Declared` and refuses to capture an undeclared extension key in
  a v1 session (it would not be in the agreement).

### 5.3 How the known mods declare themselves (from their code)

| Mod | Declaration | Why (code) |
|---|---|---|
| **TF.EX** | `Gameplay`, Id `TF.EX` (meta.json name), version, no state extension; `MatchSettings` = the session options that change simulation (to list at T4; candidates: its custom variants such as the right-stick shot, `TF.EX.Patchs/PlayerInput/RightStickShot.cs`) | its Harmony patches change the game's update (input, levels, TFGame loop); peers must run the same TF.EX |
| **TF.State** | `Gameplay`, Id `TF.State`, schema base `TF.State/0` (it *defines* schema v0), RNG stream `gameplay` | it replaces math (`DeterministicMath.cs`) and RNG handling; any difference changes the simulation |
| **Hyperfold.Inner** | split by assembly role, declared from `HyperfoldMod.Load()`: **`LocalOnly`** for Touch (touch pad → the same `Input`), Favchar, Wireframe (drawing), Lobbies/Matchmaking UI, most Fixes that only log or draw (`Breadcrumbs`, `SlowFrames`, `DashReadout`: "display only", `UpdateRate`, `ScreenShot`, `NoAutoFullscreen`, `ResetOptions`, `GreyedOptions`); **`Gameplay`** for: the Bot (its inputs are computed on the host and sent as guest inputs, so the bot itself needs no match on peers, but `LocalLaunch.NoControlsCard` changes `VersusLevelSystem.ShowControls` before round 1, i.e. the round start timing, and `Fixes/LevelOrder.cs` sorts tower level files "the same on every page" and `Fixes/LevelPaths.cs` rewrites level paths: these change which level loads) | one FortRise mod ⇒ one `Id`; since some of its patches are Gameplay, the whole mod is `Gameplay` with its version compared. Replaces the empty-state workaround `Touch/NetplayDeclaration.cs` |
| **Example bot mod** (`Lili.ExampleBot`) | If the bot only produces inputs on its host (like Hyperfold's): `LocalOnly` — peers receive its inputs through GGRS. If it adds simulated entities or state: `Gameplay` + `StateExtensions = [new("brain", 1, [new("Target", Int32, Gameplay), new("Mood", Float, Cosmetic)])]` + `RngStreams = ["bot"]` | see `protocol/examples/v1/*agreement*` |

Hyperfold today, for reference:

```csharp
// HyperfoldMod.Load()
NetMods.Declare(new NetModDeclaration { Id = "Hyperfold.Inner", Version = Meta.Version.ToString(), Kind = NetModKind.Gameplay });
```

```csharp
// a pure skin pack, without code running early:
[assembly: TF.Net.Api.NetplayMod(TF.Net.Api.NetModKind.Cosmetic)]
```

## 6. Migration order (compatibility first)

1. **Definitions + tests** (this branch): `protocol/`, `docs/protocol.md`, conformance tests in the
   fork and the server. TF.EX and the server unchanged.
2. **TF.Net projects** (BCL only, rule §3) reproducing v0 exactly; the same examples must
   round-trip through TF.Net's types *and* TF.EX's classes.
3. **Adapter over unmodified TF.EX** (TF.EX registers it), then **mod declarations** read by TF.EX's
   existing check as a first source.
4. **TF.Net as its own mod**, dependencies in meta.json.
5. Only then: TF.EX refactor (events, state machines, transports) and v1 behind capabilities.
