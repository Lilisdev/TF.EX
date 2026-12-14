# NOT part of TF.Net: proposals only, implemented by no client or server

Code moved out of TF.Net's build on 11/12 (TF.Net specifies the protocol as it is spoken today and invents
nothing). It implements the proposals of `docs/proposals.md` (v1 SessionAgreement and its hashes, DLL set,
state schema and light digest, desync state machine, V1/TFN messages, mod declaration API `TF.Net.Api`).
There is **no project file**: nothing here is compiled, shipped or tested. `tests/` holds the checks that
used to run against `proposals/protocol/vectors` (they would need a project referencing these sources to run
again). Kept as a reference implementation of the proposals.
