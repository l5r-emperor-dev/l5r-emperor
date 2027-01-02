# The game updates itself from signed friends packs

Decided by Mendon, 1 January 2027 (issue #1858). How it works and how to publish: [UPDATES.md](../UPDATES.md).

- Players get a new friends pack without being told about it. The game looks when it starts, downloads only what changed while they play, and installs at the next start, never during a match. Decks, replays and settings are not touched.
- Nothing about the player is sent, and our server takes no part: the releases page is the source, at an address fixed in the game.
- Only a pack signed with a key that Mendon holds is installed. He makes the key, keeps it off GitHub and signs each pack himself, so each update is a deliberate act of his.
- Players are asked nothing. A short line says which version they now have. When an online match needs a newer version, the game offers to restart and update.
- If the new version does not start, the old one comes back.
- No new friends pack until this exists. The first pack that has it is downloaded by hand.

Chosen while building it:

- **A spare key**, trusted from the first pack on, so that losing one key does not cut every player off.
- **Older signed packs are refused** by the time of their commit, so an old pack cannot be offered again as if it were new.
- **The Mac does not update itself yet.** macOS may forbid an app to replace itself; it is switched on after a trial on a real Mac, and offers the download until then.
