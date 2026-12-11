# TF.Net

TF.Net is the specification of TowerFall netplay's network protocol **as it is spoken today**: the `/ws`
matchmaking messages, lobbies, Quick Play and ranked, WebRTC signaling, the server relay, the match lifecycle,
peer-to-peer GGRS, and the client behaviour around them (lobby mods, desync checks, end-of-match report,
netplay settings). It invents nothing, computes nothing and sends nothing: it describes, and it checks.

| What | Where |
|---|---|
| Specification (normative: MUST / SHOULD / MAY), conformance (§14) | [`docs/protocol.md`](docs/protocol.md) |
| What TF.Net is, dependency rules | [`docs/tfnet-module.md`](docs/tfnet-module.md) |
| Shared protocol folder: JSON Schemas, one example per message case, manifest, schema check | [`protocol/`](protocol) |
| C# records of the v0 messages (BCL only) | [`src/TF.Net`](src/TF.Net) |
| TF.Net's tests: every v0 example through the records; dependency and naming rules | [`tests/TF.Net.Tests`](tests/TF.Net.Tests) |
| Game state size measurements | [`docs/state-size.md`](docs/state-size.md) |
| Proposals (NOT part of TF.Net, implemented by nothing, read by no test) | [`docs/proposals.md`](docs/proposals.md), [`proposals/`](proposals) (C# reference code; v1 examples, schemas and vectors in `proposals/protocol/`) |

Published on its own as [Lilisdev/TF.Net](https://github.com/Lilisdev/TF.Net) (`protocol/`, `docs/protocol.md`,
`src/`, `tests/`: same content as this folder; proposals, `docs/state-size.md` and `docs/tfnet-module.md` are
kept here only). The matchmaking server ([Lilisdev/tf-ex-matchmaking-server](https://github.com/Lilisdev/tf-ex-matchmaking-server),
branch `tfnet-m1`) keeps a byte-identical copy of `protocol/` and checks every example against its own serde
types (`src/protocol_examples.rs`, manifest key `parse`).

## TF.EX: the first implementation

This README is the only file of TF.Net that names an implementation. Everywhere else TF.Net speaks of
"a client", "a peer", "the matchmaking server", "the relay"; `tests/TF.Net.Tests` fails if any other file
of this folder names TF.EX.

**TF.EX** (DShad's netplay mod for TowerFall, a FortRise mod) is the first client implementation of TF.Net,
and TF.Net was written from it: **TF.EX conforms to TF.Net**, and where they differ TF.Net's description is
the one that is wrong.

- **Dependency direction.** TF.EX depends on TF.Net, never the reverse. TF.Net references only the BCL and
  knows no TF.EX type; the mapping from TF.Net's message tags to TF.EX's classes lives on TF.EX's side.
- **TF.EX's conformance tests** (in this repository, outside `tfnet/`):
  - `tests/TF.EX.Protocol.Tests`: every example of `tfnet/protocol` read and written back by TF.EX's own
    WebSocket models with TF.EX's own serializer (MessagePack ⇄ JSON); every TF.EX message class covered.
  - `tests/TF.EX.Net.Tests`: round trips TF.EX ⇄ TF.Net records through the adapter, both directions.
  - Adapter: `src/network/TF.EX.Net` (`TfExV0`), referencing `tfnet/src/TF.Net` and `TF.EX.Domain`.
  - TF.EX's code references for every rule of `docs/protocol.md` (file:line), and how to run the tests:
    [`docs/tfex-conformance.md`](../docs/tfex-conformance.md).
- **TF.EX's expectations** (which TF.EX class reads each tag, the members TF.EX drops or adds, the server
  messages it reads by tag only) live with TF.EX, in `tests/TF.EX.Protocol.Tests/TfExExpectations.cs`; the
  manifest names no implementation.
- **Base and extended.** Upstream TF.EX is a *base* client and the official server a *base-only* server.
  This fork of TF.EX and Hyperfold are *extended* clients, and the `tfnet-m1` matchmaking server an
  *extended* server (the **Extension** items of `docs/protocol.md`: host controls, bots, Quick Play
  opponents, the co-op `MatchEnded{frame}`, `Hyperfold.Netplay`, the input flags of §9.7).

### Version mapping

| TF.Net | TF.EX | GGRS (native) | Matchmaking server |
|---|---|---|---|
| v0 (this folder) | upstream **v0.31.0** (d6ff59f) and this fork at **9cd7261** | `Fcornaire/ggrs` c510c22 via `Fcornaire/ggrs-ffi` 2f8a45a, `matchbox_socket` 0.15.0 (the binaries TF.EX 0.31.0 ships) | `tf-ex-matchmaking-server` fork, branch `tfnet-m1` |

`protocol/examples` holds v0 only. v1 exists only as a proposal (`docs/proposals.md`).

## Running

From this folder:

```sh
python3 -I protocol/conformance/validate_examples.py protocol
dotnet build tests/TF.Net.Tests -c Release && dotnet tests/TF.Net.Tests/bin/Release/net10.0/TF.Net.Tests.dll protocol .
```

TF.Net's tests need no game reference. TF.EX's tests need the game's reference assemblies
(`-p:ModLoaderPath=…`, see `docs/tfex-conformance.md` at the repository root).
