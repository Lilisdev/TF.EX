# TF.State snapshot size and LightDigest fields (M0, offline part)

Status: sections 1-3 are estimates from code only, done offline; section 2.1 adds the parent's
browser measurement (M0), which supersedes the size estimate. The paths below are under `src/state/TF.State.Domain` unless stated otherwise.
**Note (11/12):** the LightDigest and the state schema of section 3 are proposals (kept outside this
repository), not part of TF.Net and implemented by no client. What a client checksums today is in `docs/protocol.md` §9.4
(Fletcher-16 of the captured state, inside GGRS). Sections 1-2 are measurements of TF.State as it is.

## 1. What is captured, and how

- Entry point: `TfStateApi.CaptureGameState()` =
  `MessagePackSerializer.Serialize(level.GetState(), StateSerialization.Options)`
  (`src/state/TF.State.Core/Api/TfStateApi.cs:27`).
- Serializer: MessagePack with `MessagePackCompression.Lz4BlockArray`
  (`StateSerialization.cs:7`). Every model is `[MessagePackObject]` with **integer keys**, so each
  object is written as a MessagePack array with one slot per key. Missing keys are written as
  `nil` (one byte each). Field names never reach the wire.
- `Level.GetState()` (`src/state/TF.State.TowerFallExtensions/Level.cs:159-235`) fills
  `GameState` (`Models/GameState.cs`, 11 keys: Entities, Layer, Session, Rng, IsLevelFrozen,
  RoundLogic, MatchStats, ScreenOffset, AdditionnalData, Frame, ScreenShake). About 60 `Add*State`
  calls go into `Entities` (`Models/Entity/Entities.cs`, 40 keys, each an entity collection or
  singleton).
- Mod state: `AdditionnalData` (key 9) = `APIManager.GetStates(variants)`: opaque bytes per
  `mod/key` registered with `RegisterStateEvents` (`Level.cs:232`).

## 2. Size estimate for a Versus round, 2-4 players

Per-object field counts are the `[Key]` attributes in the model. The raw size is uncompressed
MessagePack, taking floats as 5 bytes, ints 1-5, bools 1, Vector2f as a 2-array of floats = 11,
and nested objects as their own arrays.

| Part | Model (keys) | Count in a 4-player round | Raw bytes each | Raw total |
|---|---|---|---|---|
| Player | `Player.cs` (62 keys, nested: ArrowsInventory, State, Scheduler, FireControl, DodgeSlide, Flash, Animations = 4 Sprites (9 keys each) + Shield + Wings, TriggerArrowDepths, RemovedDeathArrow) | 2-4 alive | ~450-600 | 1.2-2.4 KB |
| PlayerCorpse | `PlayerCorpse.cs` (36) | 0-3 | ~250 | 0-0.8 KB |
| Arrow | `Arrow.cs` (28) | 10-50 (stuck + flying; 3-6 per archer at start, more with treasure) | ~150 | 1.5-7.5 KB |
| Pickup / Chest | `Pickup.cs` (15, with a Sprite) / `Chest.cs` (15) | 0-6 | ~120 | 0-0.7 KB |
| Hat | `Hat.cs` (13) | 0-4 | ~90 | 0-0.4 KB |
| Level-specific entities: MovingPlatform (11), Lantern (8), Chain (6), JumpPad, Cracked*/Crumble*, Brambles (15), Icicle (16), SnowClump, Ice, Switch/Shift/Proximity/MoonGlass/Ghost/Loop/Rotate/Sensor blocks, Spikeball, Orbs, Prism, Explosion (10) | various | 0-40, depending on the tower | 30-150 | 0.5-4 KB |
| Background | `Layer.cs`: BG/FG elements (5 keys, FadeLayer Sprite), BGTorch, BGMushroom, `GameplayLayerActualDepthLookup` (int → double, one per gameplay entity) | 5-30 elements + 30-100 depth entries | 10-60 | 1-2.5 KB |
| HUD | VersusStart, VersusRoundResults, TrialsControl | 1 | ~50 | <0.1 KB |
| Session | `Session.cs` (9: scores, old scores, miasma (9)) | 1 | ~120 | 0.1 KB |
| RoundLogic | `RoundLogic.cs` (6: EventLog, RoundLevels, kills, spotlight depths) | 1 | 100-400 | 0.1-0.4 KB |
| MatchStats | `MatchStats.cs` (63 counters) × players | 2-4 | ~200 | 0.4-0.8 KB |
| Rng | `Rng.cs` (seed + 4 × u64) | 1 | ~45 | <0.1 KB |
| AdditionnalData | registered mods | 0-3 | opaque | 0-? |

**Raw MessagePack: about 5-10 KB for 2 players and 8-20 KB for 4 players in a busy round.** The
range is driven by arrows, players and the tower's entities. LZ4 on these arrays (many repeated
`nil`, zero and float patterns, repeated sprite IDs as strings in `Sprite<string>`) usually gives
2-4×, so **about 2-5 KB compressed at 2 players and 4-10 KB at 4 players**. Dark World co-op
(enemies: Slime 18, Bat 25, TechnoMage 22 keys, ...) can double that. This sits at the low end of
the proposal's 10-60 KB guess.

Consequences:
- A **resync transfer** (R1) is 1-3 `StateChunk`s of ≤ 16 KiB: transfer time is negligible next to
  the capture and restore themselves, measured in the browser in 2.1 (interpreted WASM; AOT not measured).
- **Per-frame capture is not needed** in lockstep, where no state is saved. At 60 captures/s it
  would be 0.3-0.6 MB/s of allocation, which is why the LightDigest must avoid serializing.

### 2.1 Browser measurement (M0, parent)

Setup: beta page (Hyperfold commit 1f8e41c, `?preview=statesize`), local 2-player Versus against a
bot, desktop Chromium on cloudphone, interpreted .NET WASM engine (no AOT), server load about 9, so
the timings are pessimistic. Calls: `TfStateApi.GetGameStateBytes` / `LoadGameStateBytes`, 4 windows
of 600 frames each.

| Measure | Result |
|---|---|
| Captured size (MessagePack + LZ4) | min 818, median 837-851, max 869 bytes |
| Capture time (every frame) | median 2.3-2.8 ms, p95 5.7-7.7 ms (warm windows; the first window had a 3.8 s JIT/first-call outlier) |
| Restore time (every 30th frame, bytes of the same frame) | median 5.1-7.8 ms, p95 8-21 ms |

Reading:
- The state is **about 0.85 KB**, far below the 2-10 KB estimate above: a resync transfer (R1) is a
  single `StateChunk`.
- Capturing every frame costs about **15 % of a 16.7 ms frame**, and restore plus resimulation is
  heavy. This supports **lockstep by default in the browser** (no per-frame capture, no rollback),
  and a **LightDigest that reads live fields without serializing** (section 3).
- Not measured: 4 players, phone, AOT build.

## 3. What the LightDigest should hash

The proposed definition (a proposal kept outside this repository): xxHash64 over the `gameplay`-role fields, in schema
order, values in little-endian, with `-0.0` normalized. These fields are read **from the live
objects TF.State already reads in `GetState`**, without building `GameState` and without
serializing.

### 3.1 Included (gameplay)

| Group | Fields (model file) |
|---|---|
| Frame & RNG | `GameState.Frame` (key 10); `Rng.Seed, S0..S3` (`Rng.cs`, all 5 keys): the strongest single divergence signal |
| Session | `Session.RoundIndex, Scores[], OldScores[], RoundStarted, IsEnding, IsDone, RoundEndCounter, GhostWaitCounter`; `Miasma.Counter, Mode, Ticks, Dir, IsDissipating, DissipateTicks` (`Session.cs`, `Miasma.cs`) |
| RoundLogic | `RoundLogic.Kills[], WasFinalKill, Time`; `EventLog` counts (`RoundLogic.cs`) |
| Each Player (`Player.cs`) | `Index, IsDead, IsCollidable, Position, PositionCounter, Speed, Facing, State.CurrentState, ArrowsInventory.Arrows, HatState, CanHyper, DodgeCooldown, IsOnGround, Aiming, AimDirection, HasSpeedBoots, IsShieldVisible (shield up = gameplay), IsWingsVisible, IsInvisible, CanDoubleJump`, plus the gameplay counters `JumpBufferCounter, DodgeEndCounter, DodgeStallCounter, JumpGraceCounter, DodgeCatchCounter, DyingCounter, FlapBounceCounter, DuckSlipCounter, ArrowRegenCounter, ShieldRegenCounter, SpamShotCounter, Scheduler` |
| Each PlayerCorpse (`PlayerCorpse.cs`) | `PlayerIndex, KillerIndex, Position, Speed, Pinned, Reviving, Revived, Arrows` |
| Arrows (`Arrow.cs`) | count; for each: `ArrowType, State, Position, PositionCounter, Speed, Direction, PlayerIndex, IsCollidable, IsActive, IsFrozen, StuckDirection, CannotPickupCounter, CannotCatchCounter, FromHyper` |
| Pickups / Chests / Hats | count; `Type/State, Position, TargetPosition, PlayerIndex, CollidableTimer, FinishedUnpack, TimeoutCounter` (`Pickup.cs`); `Hat.Position, Speed, PlayerIndex, HatState` |
| Level entities | count per type; position + state fields of moving platforms, cracked/crumble blocks, switch blocks, spikeball, icicles, brambles (timers that decide collisions), lava, orbs (`OrbLogic` time/space/dark counters) |
| Entity count | total gameplay entities in the level (cheap and catches spawn/despawn drift) |
| Mod extensions | each declared extension's `gameplay` fields, or the whole opaque blob if it declares no fields |

### 3.2 Excluded (cosmetic or bookkeeping)

These are excluded because they do not change the simulation, or because they caused false
desync warnings before:
- `Sprite<T>` of every entity (`CurrentAnimID, CurrentFrame, AnimationFrame, Timer, Playing,
  Scale, Rate, Rotation`, `Sprite.cs`), the `PlayerAnimations` body/head/bow sprites and
  `PlayerShield.SineCounter`, `PlayerWings`. CHANGELOG: "Fixed a desync warning tied with archer
  render" (`Changelog/CHANGELOG.md:227`).
- `Flash` (`IsFlashing, FlashCounter, FlashInterval`), `InvisOpacity`, `ShouldDrawSelf`,
  `Hat.Spin/SineCounter/SineRate/SineValue/Rotation`, `Pickup.SineCounter/TweenTimer`,
  `GameState.ScreenShake`, `GameState.ScreenOffset`.
- `Layer` (background/foreground elements, `WavyLayer_Counter`, `FadeLayer_*`), `BGTorch`,
  `BGMushroom`.
- `ActualDepth`, `DeathArrowDepth`, `LastPlatformDepth`, `GameplayLayerActualDepthLookup`,
  `SpotlightDephts`: draw order. They are rebuilt on restore (`Level.cs:340,1320`), and their
  values come from entity creation order, which already enters the digest through counts.
- `MatchStats` (statistics, 63 counters) and the HUD (`VersusStart`, `VersusRoundResults`,
  `TrialsControl`): bookkeeping. They are covered by the *full* digest at the end of the match.
- SFX (`sfxService.SaveSnapshot`): not part of `GameState` (key 7 is commented out). CHANGELOG:
  "brambles disappear ... sound" (`:202`), "Return as Ghosts should no longer raise a false desync
  warning" (`:57`). Ghost entities themselves stay included.

### 3.3 Cost

About 30 fields × players + about 15 × arrows + a few per entity: roughly 1-2 K values per call,
one xxHash64 pass over ≤ 16 KB of stack-buffered bytes, and no allocation. That is a few µs on
desktop, and well under the proposal's 0.1 ms target in AOT. It needs measuring (parent / M0
browser part).

### 3.4 Schema v0 and the digest

- Schema v0 = the `[MessagePackObject]` models listed above, unchanged (keys, names, types). Each
  field gets a `role` annotation following 3.1/3.2. The annotation lives in the schema, not in
  TF.State's code.
- The encoding and XXH64 were pinned by proposal vectors (not in this repository) over a small sample schema
  (M2). Still open: the real `TF.State/0` field list as a schema file, and a vector over a
  hand-built `GameState` (2 players, 3 arrows) computed by TF.State.
