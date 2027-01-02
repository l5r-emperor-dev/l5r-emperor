# How the game updates itself (issue #1858)

Players with a friends pack made after this was added get later packs by themselves. The game looks when it starts, fetches what changed in the background, and installs it at the next start. Nobody has to be told.

## What the game does

1. **Looks** at this repository's releases on GitHub. The address is fixed in `UpdateFeed`; no server of ours is asked. The requests carry nothing about the player, the computer or the installed version.
2. **Accepts** only a pack whose list of files is signed with one of the keys in `UpdateTrust`, for the same system, from a newer commit. Everything else is treated as if it did not exist, and older signed packs are refused.
3. **Fetches** only the pieces it does not have, from any earlier version. Each piece and each finished file is checked against the signed list. The installed game is not touched.
4. **Installs** at the next start, before anything is loaded: a short script waits for the game to close, swaps the two folders and starts the new version. It is never done during a match.
5. **Goes back** if the new version closes before its main menu was reached. That update is not tried again on that computer.

Decks, replays and settings are in the player's own data folder and are not part of this. The updater keeps its files in `.l5r-update` beside the game. A developer's checkout never updates itself, and for now neither does a Mac (the last part of issue #1858): it offers the download.

## The keys

Mendon has two private keys, one in use and a spare, each in a file behind a password. **They never go on GitHub, on a server or to an assistant.** Only the public halves are in the code. Losing both means every player has to download one pack by hand again. If one may have been copied, sign a pack with the other that no longer trusts it.

Make them once, in a window of your own: `dotnet run --project tools/UpdateTool -- keys "<a folder outside the repository>"`

## Publishing an update

The `friends-pack` skill has the steps. In short: both packs are built and uploaded to a draft, `UpdateTool make` turns each pack into `….update` (the list) and `….update.pieces`, **Mendon signs the two lists** with `UpdateTool sign <key file> <list> <list>`, the three files for each system are uploaded, and the draft is published. A pack without them is an ordinary download that no game takes by itself.

## Trying it out

A trial build trusts a throwaway key and looks for updates on this computer only:

    key=$(dotnet run --project tools/UpdateTool -- trial-key <folder>)
    L5RTrialUpdateKey="$key" L5RTrialUpdateFeed=http://127.0.0.1:8123/ bash tools/export.sh windows
    python tools/package-share-build.py --trial
    dotnet run --project tools/UpdateTool -- trial-serve <folder> 8123

`package-share-build.py` refuses to pack a trial build without `--trial`.
