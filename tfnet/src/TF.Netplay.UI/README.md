# TF.Netplay.UI

The netplay screens' side of the seam. **Uncoupled from `TF.Netplay.Protocols`** by construction:

- it may reference `TF.Net` (the protocol records) and nothing else — checked by the dependency test;
- `INetplayView` gives a screen what the protocols said (`Phase`, `Lines`, `Actions`, `Status`);
- `INetplayCommands` asks for a protocol action by name, and the implementation refuses anything that
  is not currently allowed.

No rule lives here: not a message shape, not a timing, not a right. A screen that looks nothing like ours
must still be able to talk to the same peers.
