# Weekly card games

`replays/cards` holds saved games between random legal decks. Together they use the abilities of every playable card, except those listed as not yet played (issue #1786). They are ordinary replays, one file for each game, and hold only card names, moves and seeds.

- `games/` has the saved games.
- `coverage.json` has one line for each ability of each card (and one for each card without an ability): the game and the move that use it, what the match log then said (`log`), and what was different on the table (`changed`: Honor, hands, provinces, and each card's place, control, bowing, dishonor, bonuses and keywords). `"game":null` means that no saved game uses it yet.

**A recorded result is what the engine did when it was recorded. It is not proof that the card is right.** A card that is wrong today is recorded wrong. What the set proves is that a card can be played, and that it still does what it did.

## The weekly run

`.github/workflows/card-games.yml` runs every Sunday, by hand from the Actions page, and on a pull request that changes the set or its tool. It plays every game twice:

1. In the rules engine: every move is accepted, the game ends as recorded, and every listed ability is still used at its move with the same log and the same changes.
2. Through a real server, each move sent by its player over a connection: after every move both players are sent exactly the table and the choices the engine gives. The server's saves are kept in memory here; the server tests cover saving to disk.

A difference on `main` opens or updates one issue labelled `card-games`. It does not pause merges. A new card or ability that is not listed yet is also a finding.

## Running it here

From the repository root, after `source tools/env.sh`. `DOTNET_gcServer=1` makes it more than twice as fast and uses more memory.

```sh
dotnet build -c Release tests/L5R.Server.Tests
export DOTNET_gcServer=1
run="dotnet tests/L5R.Server.Tests/bin/Release/net10.0/L5R.Server.Tests.dll --card-games"
$run check                                   # the rules engine only, under two minutes
$run check --server                          # and the server; --part 1/4 plays a quarter
$run build 300 --output artifacts/card-games # look for what is missing or broken for 300 seconds
```

## After a rules fix or new cards

1. Run `check`. Decide for each finding whether the change behind it was meant. If it was not, the finding is a bug: fix the rule, not the record.
2. Run `build`. A game that still plays as recorded is not touched. A game with a refused move keeps its moves up to there, and new games are played for what was lost and for new cards.
3. Read the difference of `coverage.json`, or "Results that changed" in `artifacts/card-games/build.md`. **Each changed line needs a reason.** Accepting one without reading it can record a new bug as correct.
4. Commit `replays/cards` with the change, or as its own pull request.

`build` also looks again for an ability that was recorded without doing anything (a straight card straightened, an Attack too weak to destroy its target): it tries the targets on a copy of the match and replaces the record once a use does something. The old game stays until then.

`build` also lists the moves that made the engine fail and those it offered and then refused, each with an example game whose last move is that one.

## What it does not cover

- Whether a result agrees with the printed text. On 2026-12-31 the text of all 2180 abilities was compared with the printed card text by a script (numbers, and words such as enemy, bowed, home), and each difference read; the two it raised are settled (R-134). Whether the result then follows the text was compared by script for amounts, bowing, straightening, moving and destroying, not read for every ability.
- The abilities still listed as not yet played (20 on 2027-01-01). Each needs a rare situation; each has its own engine test.
- Traits that are not abilities in the engine's list. Such a card is in play somewhere in the set, and that is all that is known.
- Every target, cost or combination of an ability. One use of each is recorded.
- The game client.
