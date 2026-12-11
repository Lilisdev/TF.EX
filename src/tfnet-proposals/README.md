# NOT part of TF.Net: proposals only, nothing implemented in TF.EX

Code moved out of `src/tfnet/` on 11/12 (user: "TF.Net must invent nothing, it only specifies TF.EX"). It
implements the proposals of `docs/proposals.md` (v1 SessionAgreement and its hashes, DLL set, state schema
and light digest, desync state machine, V1/TFN messages, mod declaration API `TF.Net.Api`). There is **no
project file**: nothing here is compiled, shipped or tested. `tests/` holds the checks that used to run
against `protocol/proposals/vectors` (they would need a project referencing these sources to run again).
Kept as-is (no edit) so the proposals keep a reference implementation.
