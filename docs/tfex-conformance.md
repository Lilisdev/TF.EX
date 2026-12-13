# TF.EX and TF.Net: conformance, adapter, code references

TF.Net (`tfnet/`) is the specification of the netplay protocol TF.EX speaks: the wire format (`tfnet/protocol`)
and the client behaviour around it (`tfnet/docs/protocol.md`). TF.Net does not know TF.EX; **TF.EX depends on
TF.Net**, never the reverse. This file is TF.EX's side: where TF.EX implements each part of the specification
(file:line), the adapter between TF.EX's models and TF.Net's records, and TF.EX's conformance tests.

Reference: this fork at 9cd7261 (+ this branch) and upstream TF.EX v0.31.0 (d6ff59f). Line numbers are the
fork's; upstream has the same logic at nearby lines, except the items marked *fork only*.

## 1. Layout and dependency direction

| Part | Where | References |
|---|---|---|
| TF.Net records (BCL only) | `tfnet/src/TF.Net` | BCL only (checked by `tfnet/tests/TF.Net.Tests`) |
| Adapter `TfExV0`: TF.EX's unchanged `Models/WebSocket` classes ⇄ TF.Net's v0 records, value for value | `src/network/TF.EX.Net` | `tfnet/src/TF.Net`, `TF.EX.Domain` |
| Conformance of TF.EX's own models (TF.EX's MessagePack serializer) with every example | `tests/TF.EX.Protocol.Tests` | `TF.EX.Domain`; reads `tfnet/protocol` |
| Round trips TF.EX ⇄ TF.Net through the adapter, both directions | `tests/TF.EX.Net.Tests` | `src/network/TF.EX.Net`; reads `tfnet/protocol` |

TF.EX's other projects are unchanged and its own projects reference neither `TF.EX.Net` nor `TF.Net`. `TF.EX.slnx`
lists the four projects above (folders `/tfnet/` and `/tests/`) so that the fork stays mergeable with upstream
and an IDE builds them; they can also be built by path. Every project that references `TF.EX.Domain` needs
`-p:ModLoaderPath=<dir with TowerFall.Patch.dll, FNA.dll>` (the game's assemblies are never committed);
`tfnet/` builds with no game reference.

## 2. How the TF.EX tests read the manifest

TF.Net's manifest names no implementation (its `parse` key is for servers). What TF.EX does with each example
lives in `tests/TF.EX.Protocol.Tests/TfExExpectations.cs`, shared by both TF.EX test projects:
`ClassByTag` (`(direction, tag)` → class under `TF.EX.Domain.Models.WebSocket`, 48 classes), `Dropped` (members
TF.EX has no member for), `Added` (members TF.EX always writes back) and `TagOnly` (server messages TF.EX
dispatches on by tag only). These were the manifest's `tfex`, `tfex_dropped`, `tfex_added` and `tfex_tag_only`
keys before 11/12.

- `tests/TF.EX.Protocol.Tests/Program.cs`: for each `client`/`server` example whose tag has a class,
  TF.EX reads it (`MessagePackSerializer.ConvertFromJson` + `Deserialize`, as `MatchmakingService.cs:706-1122`)
  and writes it back (`Serialize` + `ConvertToJson`, as `MatchmakingService.cs:271-272` and every `Send*`); the
  JSON must equal the example except `Dropped` and `Added`. `TagOnly` examples must carry a tag `MatchmakingService.HandleMessageContents`
  dispatches on (`IsServerMsg`, `MatchmakingService.cs:689-1135`). Every TF.EX message class must have an
  example, except 3 never used on the wire (`Server.ArcherSelectMessage`, `KeepAliveMessage`,
  `Server.RematchLobbyMessage`, reasons in the test). `TfExExpectations` naming an example or a class that does
  not exist fails the test.
- `tests/TF.EX.Net.Tests/Program.cs` `routes`: `(direction, tag)` → TF.EX message class + TF.Net body record
  (11 classes).
- Where TF.Net's base/extended vocabulary lands: upstream TF.EX is a *base* client, this fork an *extended*
  client (host controls, co-op `MatchEnded{frame}`, input flags: the *fork only* items below).

## 3. Where TF.EX implements TF.Net §2-8

| TF.Net (`tfnet/docs/protocol.md`) | TF.EX |
|---|---|
| §2 `/ws?version=` | `{server}/ws?version={TF.EX version}` (`MatchmakingService.cs:29`) |
| §2 KeepAlive echo | `MatchmakingService.cs:696-700`: the frame is sent back unchanged, so `{}` |
| §2.4 empty messages | field-less DataContract classes serialize as `[]` (MessagePack fixarray 0 → JSON). TF.EX **cannot read `{}`** into those classes ("Unexpected msgpack code 128 (fixmap)"); it never needs to, because it dispatches field-less server messages on their tag only (`IsServerMsg`, `MatchmakingService.cs:689-692`) |
| §3 lobby differences | `JoinCode` written `""`, `EndGameChoice` written `[]`, `MissingVariants` computed client-side and written back, `RankedSeats[].Bot` dropped, `RankedSeats[].FavoriteArcher` written `null` (`TF.EX.Domain/Models/WebSocket/Lobby.cs`) |
| §3 lobby mods | `MainMenu.cs:2204-2212` (WiderSet), `:2215-2236` (variant owners); Hyperfold's entry: Hyperfold `NetplaySettings.cs:97-107` |
| §3 host controls (Extension) | `SetHostEditing`, `SetSeatClosed`, `KickSeat`: *fork only* classes (`Models/WebSocket/Client/HostControlMessages.cs`); `GiveCrown`, `SetVisibility`, `SetJoinCode`, `AddBot`, `RemoveBot`: Hyperfold raw JSON (`LobbyBots.SendRaw`) |
| §4 `EnterQuickPlay.opponents` | TF.EX's class has no `opponents`; Hyperfold sends it as raw JSON (`QuickMatchScreen.cs:220`) |
| §4 `provisional`, `matches` | not members of TF.EX's leaderboard/profile classes: dropped on read |
| §7 `MatchEnded` | `MatchmakingService.cs:505-523`; see T9.5 |
| §8.1 input struct | `TF.EX.Domain/Models/Input.cs` (`Input`, MessagePack keys 0-13) |
| §8.1 timeouts | ggrs-ffi session disconnect timeout 15 s (`neplay.rs:204`); `CONNECTION_TIMEOUT_MS = 30000` (`Constants.cs:15`) bounds the initial synchronization and the wait for peers (`NetplayManager.cs:287`, ggrs-ffi `connection_timeout`) |

## 4. Where TF.EX implements TF.Net §9 (code references)

The sections below are TF.Net §9 with TF.EX's file:line references (T9.n = TF.Net §9.n; TF.Net's
"Extension" items are the *fork only* ones). Each rule is read from
the code. Line numbers are those of the TF.EX fork at 9cd7261; upstream v0.31.0 (d6ff59f) has the same
logic at nearby lines (the fork's 28 commits move code in `MainMenu.cs` and `MatchmakingService.cs` but do
not change these rules), except the two items marked *fork only*. Native side: ggrs-ffi
(`Fcornaire/ggrs-ffi` 2f8a45a) and its GGRS fork (`Fcornaire/ggrs` c510c22). ggrs-ffi has no committed
`Cargo.lock` (its `core/Cargo.toml` asks for branch `develop`); c510c22 is the commit inside the binaries
TF.EX 0.31.0 ships (`Unmanaged/linux-x64/libggrs_ffi.so` and `win-x64/ggrs_ffi.dll` carry the Cargo
checkout path `git/checkouts/ggrs-…/c510c22`), with `matchbox_socket` 0.15.0. Paths are relative to `src/network/` unless they start with `src/state/`, `ggrs-ffi/` or
`ggrs/`.

### T9.1 Lobby mods (`Lobby.Mods`, `CustomMod`)

- **Model.** `Lobby.Mods: ICollection<CustomMod>` (`TF.EX.Domain/Models/WebSocket/Lobby.cs:24`);
  `CustomMod{Name: string, Data: Dictionary<string,string>}` with the one well-known key
  `CustomMod.VersionKey = "Version"` (`Lobby.cs:281-286`). On the wire: `"Mods":[{"Name":…,"Data":{…}}]`
  inside the PascalCase lobby object, sent in `CreateLobby` (whole lobby) and `UpdateLobbySettings{mods}`.
  The server stores and relays it unchanged.
- **What the host writes** (`TF.EX.Patchs/Scene/MainMenu.cs`): when creating the lobby (`:730`, `:744`) and
  when editing it (`:673-674`), in this order:
  1. `CatalogLobbyMods` (`:2215-2237`): the list is cleared, then one entry per **owner of an enabled custom
     variant** (a variant key `Owner/Title` whose title is enabled; owner = text before the first `/`),
     `Data = {"Version": <owner's loaded FortRise version, or "">}` (version from
     `ModCollections.GetVersion`, `TF.EX.Core/Api/ModCollections.cs:33-40`: the loaded mod whose
     `meta.json` name matches, case-insensitive).
  2. `AddWiderSetLobbyMod` (`:2195-2213`): only when Teuria.WiderSet's API resolves, one entry
     `Name = "Teuria.WiderSet"`, `Data = {"IsWide": "True"|"False", "Version": <version or "">}`.
  No other mod is listed by TF.EX. (Hyperfold adds its own `Hyperfold.Netplay` entry, §3.)
- **What a joiner does with it.**
  - Before joining (`EvaluateLobbyCompatibility`, `MainMenu.cs:1530-1564`, called at `:1499`; the lobby
    list does the same at `:2060-2095` to grey out lobbies): for the `Teuria.WiderSet` entry,
    `WiderSetModApiData.CanUseWiderSet` (`TF.EX.Common/Interop/IWiderSetModApi.cs:14-52`) refuses with
    `"WIDERSET MOD MISSING VALUE"`, `"WIDERSET MOD REQUIRED"`, `"WIDERSET MOD ON WIDE REQUIRED"` or
    `"WIDERSET MOD NOT WIDE REQUIRED"`; a lobby without mods refuses a wide joiner with
    `"WIDERSET MOD ON OFF REQUIRED"` (`:1551`). Then every variant title of `GameData.Variants` must exist
    locally, otherwise `"MISSING CUSTOM VARIANTS"` (`:1560`; `Lobby.MissingVariants` holds the missing ones).
    These are the only **refusals** TF.EX derives from mods.
  - After joining (`NotifyOnVersionMismatch`, `MainMenu.cs:2239-2261`, called at `:2341`): every entry with
    a non-empty `Version` whose mod is loaded here with another version is listed as
    `"<short name> <local> (HOST <host>)"`; the first one (+ `" +N MORE"`) is shown as a notification
    `"… - MAY NOT WORK"`. An entry whose mod is not loaded here is skipped. **Nothing is refused.**
- **Not compared:** any mod that is neither a variant owner nor WiderSet, DLLs, game files (see 9.3).

### T9.2 Desync-risk mods (`ModCollections.GetDesyncRiskMods`): local only

`TF.EX.Core/Api/ModCollections.cs:57-99`. Over every loaded FortRise mod (`Interop.LoadedMods`), a mod is
**exempt** when (`:66-71`): it has no DLL (`meta.DLL` empty), or it is netplay-safe by name (`:50-55`:
`FortRise`, `FortRise.*`, or `NetplaySafeMods` `:16-23` = `TF.EX`, `TF.State`, `TF.Replay`,
`TF.InputDisplayer`, `Teuria.WiderSet`), or it registered state events with TF.State
(`ITfStateApi.HasStateEvents(name)`, `src/state/TF.State.Domain/Services/APIManager.cs:38`; a mod registers
with `RegisterStateEvents(modName, key, save, load)`, `:52`). Exemption then spreads to every dependency and
optional dependency of an exempt mod, until stable (`:73-92`). The rest, by name, are the risk mods.

Use: once, on entering the netplay menu, `WarnAboutDesyncRiskMods` (`TF.EX.Patchs/Engine/TFGame.cs:650-673`,
called at `:642`) logs `Mods with desync risk in netplay: …` and shows `"NON-COSMETIC MODS CAN DESYNC
NETPLAY"` + `"DETECTED: …"`. **Nothing is sent on the wire, nothing is compared between peers.**

### T9.3 Game files and platform (`Player.HaveModifiedGameFiles`, `Player.Platform`)

- `Player.HaveModifiedGameFiles` (`Lobby.cs:242`) = `GameFilesIntegrity.IsModified`
  (`TF.EX.Domain/Utils/GameFilesIntegrity.cs:16-18`: a scan of the game folder, **Windows only**; on other
  OSes the list is empty, so `false`). `Player.Platform` (`Lobby.cs:244`) = `"Windows"`, `"Linux"`,
  `"macOS"` or `"Unknown"` (`TF.EX.Domain/Utils/Platform.cs:5-9`). Both are written on every `UpdatePlayer`
  (`TF.EX.Domain/Services/MatchmakingService.cs:468-472`) and on the host's own player at lobby creation
  (`MainMenu.cs:741-742`).
- Use, local warnings only: on the lobby screen, once per other player, `"<NAME> HAS MODIFIED GAME FILES -
  NETPLAY MAY DESYNC"` and `"<NAME> IS PLAYING ON <PLATFORM> - NETPLAY MAY DESYNC"` when it differs from
  ours (`MatchmakingService.cs:1811-1822`); the same two reasons again at match start
  (`ShowMatchStartWarnings`, `:2641-2678`, called from `TF.EX.Patchs/Scene/Level.cs:228`); and our own
  `"YOUR GAME FILES ARE MODIFIED - NETPLAY MAY DESYNC"` in the netplay menu (`TFGame.cs:675-686`).
  **Nothing is refused.**

### T9.4 In-match desync detection: the GGRS checksum

- **What is checksummed.** At each GGRS `SaveGameState` request TF.EX captures the state with TF.State
  (`TFGame.cs:776-783`: `ExFlags.CurrentFrame = netplay_current_frame()`, `captured =
  StateApi.Current.CaptureGameState()`, kept in `ExFlags.LastCapturedState`) and hands the bytes, as they
  are, to ggrs-ffi (`NetplayManager.SaveGameState`, `TF.EX.Domain/Services/NetplayManager.cs:707-720`).
  ggrs-ffi computes the checksum (`ggrs-ffi/core/src/neplay.rs:852-866`): **Fletcher-16** (`:1103-1113`:
  `sum1 = (sum1 + byte) % 255`, `sum2 = (sum2 + sum1) % 255`, result `(sum2 << 8) | sum1`) over
  `bincode::serialize` of the state bytes (bincode 1.3 encodes a `Vec<u8>` as its u64 little-endian length
  followed by the bytes), widened to `u128`.
- **When it is exchanged.** The session is built with `DesyncDetection::On { interval: 120 × fps / 60 }`
  (`neplay.rs:35`, `:209-211`; at TF.EX's `NETPLAY_FPS = 240`, every 480 ticks = 2 s of game). GGRS
  (`ggrs/src/sessions/p2p_session.rs:1405-1446`) sends, once a saved frame at or after the next interval is
  confirmed, a `ChecksumReport{checksum: u128, frame}` (`ggrs/src/network/messages.rs:111-114`) to every
  remote, and compares each received report with its own checksum of that frame once the frame is confirmed
  (`:1370-1400`). A difference raises `GgrsEvent::DesyncDetected{frame, local_checksum, remote_checksum,
  addr}`.
- **What TF.EX does on `DesyncDetected`.** ggrs-ffi turns it into the event string `"DesyncDetected from
  <addr> at frame <F> , local checksum <L> , remote checksum <R>"` (`ggrs-ffi/core/src/session.rs:93-100`,
  `:240-247`). TF.EX logs it as a warning and calls `MatchReport.MarkDesync()`
  (`NetplayManager.cs:478-482`). **The match goes on**: nothing is resynchronized, aborted or sent to the
  server at that moment. When the match's replay is exported, a marked match uploads a report
  `POST /report?group=…&name=…&kind=desync` (`TF.EX.Domain/MatchReport.cs:39-46`, `:90-104`; `kind` is
  `desync` if marked, else `disconnect` when the match has no winner, else nothing; `crash` from
  `OnCrash`; the group = sorted player names, set by `MatchReport.Begin`,
  `TF.EX.Core/RoundLogic/NetplayRoundLogic.cs:119`).
- **Sync test mode** (local test of determinism, not netplay): GGRS's `SyncTestSession` resimulates and
  returns `MismatchedChecksum` ("Detected checksum mismatch during rollback on frame …",
  `ggrs/src/error.rs:72-78`), which ggrs-ffi passes on as `"GGRSError : …"` (`neplay.rs:757-760`).
  TF.EX (`NetplayManager.cs:538-583`) then compares the stored states of that frame field by field
  (`SyncTestUtilsService.Compare`, `TF.State`'s `CompareStates`) and, in test mode, logs `Sync test desync
  detected`, plays `ui_invalid` and returns to the title (`:551-568`). The non-test branch of the same
  code (`Cross-peer desync detected`, back to the netplay menu, notification `"DESYNC DETECTED - match
  ended"`, `:571-583`) is reached only if a P2P session ever returned that error; in a P2P session GGRS
  reports a desync through the event above, not through this error.

### T9.5 End-of-match report: `MatchEnded.checksum` and `frame`

`MatchmakingService.SendMatchEnded` (`MatchmakingService.cs:505-523`, from `NotifyMatchEnded` `:2778-2788`,
once per match): `winner_seat`, `frame = ExFlags.CurrentFrame` (the frame of the last `SaveGameState`
request), `checksum = LastStateChecksum()` (`:546-553`) = **SHA-256 of `ExFlags.LastCapturedState`, as
uppercase hex** (`Convert.ToHexString`, 64 characters), or `null` when no state was captured (lockstep:
TF.State captures nothing), `scores`, `stats`, `tower`. *Fork only:* the co-op end (`NotifyCoopEnded`,
`:2762-2776`) sends `MatchEnded{frame}` only. The server compares the reports as described in §7
(`match_report.rs`): checksums only at equal `frame`, `null` agrees with anything, a difference is logged.
TF.EX itself never compares checksums from `MatchEnded`.

### T9.6 Netplay settings TF.EX really sends and uses

- **Input delay** is the only netplay setting on the wire. `Player.InputDelay: int?` (`Lobby.cs:246`),
  in **GGRS frames at 240/s**, written on every `UpdatePlayer` as `GetEffectiveInputDelay()`
  (`MatchmakingService.cs:472`; `NetplayManager.cs:934`: the session value if one was set, else
  `NetplayPreferences.InputDelayFrames` = `ToFrames(InputDelay ms)` = `ceil(ms × 240 / 1000)`,
  `TF.EX.Domain/Models/NetplayPreferences.cs:28,39,41`; default 20 ms → 5 frames).
  In a series lobby the host's value wins: `Lobby.SeriesInputDelay` (`Lobby.cs:92`) =
  the host player's `InputDelay`; the session uses it when set (`NetplayManager.cs:155`). Otherwise each
  peer uses its own value: input delays are **not** agreed between peers.
- **Local only, never sent:** `MaxInputDelay` (`NetplayManager.cs:156`: `ToFrames(332 ms)` = 80 frames,
  `NetplayPreferences.cs:19`), `Fps = NETPLAY_FPS = 240` (`Models/Constants.cs:8`, `GGRSConfig.cs:7`),
  `MAX_PREDICTION_FRAMES = 15` (`Constants.cs:10`), `ConnectionTimeoutMs = 30000` (`Constants.cs:15`,
  `GGRSConfig.cs:8`). ggrs-ffi fixes the rest when it builds the session (`neplay.rs:193-211`, with
  `scale(n) = n × fps / 60`): prediction window `scale(15)` = 60 ticks, rollback window `scale(45)`,
  disconnect timeout 15 s, max frames behind `scale(50)`, catch-up speed `scale(4)`, desync interval §9.4.
  Every peer runs the same build, so these agree by construction, not by negotiation.
- Hyperfold's `Hyperfold.Netplay {Ticks, Forecast, Delay}` lobby entry (§3) is Hyperfold's, not TF.EX's:
  TF.EX carries it in `Lobby.Mods` like any entry; it has no `Version` key, so `NotifyOnVersionMismatch`
  skips it, and TF.EX reads nothing else from it.

### T9.7 Peer input flags (*fork only*)

The fork sends host UI flags in bits 1-7 of `Input.arrow_pressed` (`TF.EX.Patchs/Engine/TFGame.cs:741-743`,
`HostUi.InputFlags`, `TF.EX.Domain/Context/HostUi.cs:33`) and reads bit 0 only as the arrow button
(`TF.EX.Domain/Models/Input.cs:139`). Upstream v0.31.0 reads `arrow_pressed` as a bool; a fork peer and an
upstream peer must therefore not play together while flags are set. TF.EX has no capability exchange that
would detect this.

## 5. Running TF.EX's conformance tests

```sh
# needs the game's reference assemblies in <refs> (TowerFall.Patch.dll, FNA.dll, ...; never committed)
dotnet build tests/TF.EX.Protocol.Tests -c Release -p:ModLoaderPath=<refs>
dotnet tests/TF.EX.Protocol.Tests/bin/Release/net10.0/TF.EX.Protocol.Tests.dll tfnet/protocol
dotnet build tests/TF.EX.Net.Tests -c Release -p:ModLoaderPath=<refs>
dotnet tests/TF.EX.Net.Tests/bin/Release/net10.0/TF.EX.Net.Tests.dll tfnet/protocol
```

Expected today: `TF.EX.Protocol.Tests` 66 checks, 48/51 TF.EX message classes covered (3 unused), 0 failures;
`TF.EX.Net.Tests` 36 round trips over 11 TF.EX message classes, 0 failures. A change of TF.EX's wire format or
of a mechanism of T9 is a change of TF.Net: update `tfnet/protocol` (then the same copy in the matchmaking
server), `tfnet/docs/protocol.md`, TF.Net's records if they mirror the model, and the line references here.

## 6. The mode id change (upstream `main` `2454001`): proposal, not merged here

Upstream `main` changed a v0 field's type. `2454001` "feat: mods' game modes online" (already in `1909ea0`,
i.e. not part of the FortRise 5.5.0 bump of `ec066f6`) makes `GameData.Mode` a string:

- `src/network/TF.EX.Domain/Models/WebSocket/Lobby.cs:142` — `public string Mode` (an id, default
  `NetplayGameModes.LastManStanding`), where this branch has `public int Mode` (a `TowerFall.Modes` value);
  `:95` `IsTeamMode` reads the registry instead of casting the integer;
- `src/network/TF.EX.Domain/Interop/NetplayGameModes.cs` (new) — the registry, `MaxIdLength = 64`, a mod's
  mode id is `"ModName/GameMode"`, `IdOf(TowerFall.Modes)` is the only value→id mapping;
- `868224f` — a replay records the mode id too.

Consequences for TF.Net, which is why this branch does **not** merge `main`: the wire changes, so v0's 11
examples (`"Mode": 3`), `tfnet/protocol/schema/v0/lobby.json:96-98` and the `GameData` record are stale, and
`TF.EX.Protocol.Tests` / `TF.EX.Net.Tests` read every example through TF.EX's own models — they cannot stay
green while `tfnet/protocol` says integer. `tfnet/protocol` is byte-identical to the published
[Lilisdev/TF.Net](https://github.com/Lilisdev/TF.Net) copy (`aa26df8`) and to the matchmaking server's
(`fa489c9`), whose serde types still hold the integer. The change is written up as a **proposal** (not spec)
in [`tfnet/proposals/v1-mode-string.md`](../tfnet/proposals/v1-mode-string.md): v0 stays integer, a string id
is a v1 feature (`game_mode_ids`, `Hello`/`HelloAck`), and a v0 peer refuses the session rather than
reinterpreting the id.

The merge is also not mechanical on TF.EX's side, which the same proposal's §3 lists as the third move:

- 4 conflicting files: `src/network/TF.EX.Core/meta.json` (FortRise `=5.5.0`, TF.State/TF.Replay 0.34.1),
  `src/network/TF.EX.Domain/CustomComponent/LobbyVersusModeButton.cs`, `.../CustomComponent/Notification.cs`,
  `src/network/TF.EX.Domain/Services/MatchmakingService.cs`;
- taking upstream's side there drops this fork's extension interfaces
  (`IMatchmakingService.SetHostEditing/SetSeatClosed/KickSeat/NotifyCoopEnded`,
  `ITfReplayApi.SetGameMode/GetLoadedReplayGameMode/GetLoadedModData/SetRecordingModProvider`) — 8 build
  errors in a trial merge, so the merge needs a real union;
- this fork's co-op modes (Quest/Dark World, `src/network/TF.EX.Domain/Utils/CoopLobby.cs`) are not in the
  new registry, and 20 `GameData.Mode` uses in 11 files cast it to `TowerFall.Modes`
  (`CoopLobby.cs`, `MatchmakingService.cs`, `Lobby.cs`, the four `LobbyVersus*Button.cs`,
  `LobbyPanel.cs`, `LobbyBuilderContext.cs`, `NetplayRoundLogic.cs`, `ServerSwitch.cs`);
- `src/network/TF.EX.Net/TfExV0.cs:110-128` (the `GameData` mapping, both ways) only changes type once the
  spec does, and the merge must keep the adapter compiling against whichever `main` is merged.

Order of the three moves (TF.Net republished, matchmaking server's `protocol/` + `src/protocol_examples.rs`,
then this adapter and its two test projects) is in the proposal. Until then the branch's base stays
`upstream/v0.31.0` and TF.Net's v0 stays the integer.
