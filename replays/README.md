# Practice replays

Every practice game kept for study (the Conan bot work, issue #1206, and its decision test set) lives here, in one place (issue #1262).

- `games/` holds the raw exports, exactly as the client's **Menu → Export practice replay** writes them. They are binary files (`ReplayFile`, the compact form of the online messages, [decision](../docs/decisions/2026-12-30-compact-online-format.md)); `ReplayFile.Load` reads one. Until 2026-12-30 they were JSON: the same games under the same names, converted and replayed to the same result (#1718); retired games keep their old names. Each export carries everything the game needs: the content version, the seed, both players' full deck lists (`customDecks`) and every command in order. Editing or deleting a deck file never changes a replay, because the engine rebuilds the game from the lists inside the replay. Exports from #1266 on also carry `practice` (the deck names as chosen in the practice setup and the bot level, plain names only, never read by the engine) and `finalDigest` (the end state's digest: a replay must reach it, so a game that drifts under later rules is caught even when every command is still accepted).
- `index.json` lists every game with its SHA-256 and the facts the engine reaches when it replays it (commands, turns, winner, each deck's stronghold, size and a fingerprint of its list). `note` is free text for the player ("experimenting with X", "misplayed turn 8", the bot level); notes are kept when the facts are refreshed. `retired` lists games taken out because the current rules refuse them, with the reason.

## Adding games

Agents follow the repository skill `upload-replays` (`.claude/skills/upload-replays/SKILL.md`). By hand:

1. Copy the exports into `games/`. Names are lower-case letters, digits and hyphens (`practice-20261113-183409.l5r` as exported).
2. From the repository root: `bash -c 'source tools/env.sh && dotnet run -c Release --project tools/ReplayCheck -- --write-index'` adds them to the index and replays them.
3. Optionally add a `note` to each new entry, then commit `games/` and `index.json` together.

`dotnet run -c Release --project tools/ReplayCheck -- --decks` prints the games each remaining Stronghold (every one outside the first set of 16 that has a deck in the local deck folder, `L5R_DECKS_DIR`; all of them when there is no folder) still needs for bot training, grouped by clan, then a clan summary and one line on the first set (5 played by Mendon, 10 played by the bot at Hard; the reasoning and the first set are in `tools/ReplayCheck/DeckTable.cs`).

## What the checks prove (`.github/workflows/replays.yml`)

1. **Plain files** (`tools/ReplayCheck/ReplayShape.cs`), for every file before the engine executes anything: exactly a replay's fields and nothing else, bounded size and counts, every text in a narrow character set (no paths, addresses or links), plain names, and an index entry with a matching SHA-256 for every file.
2. **Legal games** (the engine itself): each game is set up from its seed and both decks, with deck legality checked as practice checks it, and every command is executed; a refused command fails the check with its number and the engine's reason. The facts must match the index.

A game whose every command is still accepted but whose end state is now represented differently (issue #1449: a lasting Event is discarded and a reminder carries its effect) keeps its file: `--write-index --reverify "REASON"` records, in its index entry, the export's digest, the digest the engine now reaches and the reason, and the check accepts exactly that pair. Use it only when a deliberate engine change explains the difference; anything else is still a finding.

Only games the current rules accept are kept. The checks also run when the engine (`src/L5R.Core`) changes: if a rules fix makes a recorded game illegal, the same change retires it (remove the file from `games/`, add it to `retired` with the reason; its last commit keeps it). A change to the replays alone does not run the desktop test matrix.

The repository is public: replays hold card names, choices and seeds only. The first check refuses any text that looks like a path, an e-mail address or a link.
