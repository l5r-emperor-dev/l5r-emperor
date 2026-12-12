# Card validation sweep: brief for the validating agent

You are validating the L5R Emperor card game at `/Users/mdornbrook/L5R` (GitHub `l5r-emperor-dev/l5r-emperor`). Read `AGENTS.md` first and follow it.

## 1. Goal

For every playable card, prove two things and log the result:

- **A. Rules conformance.** The engine does what the card's printed text and the rules say: when it can be used, what it costs, what it does, and what state the game is left in.
- **B. Click playability.** A player can perform every legal use of the card with mouse clicks alone, is asked for every choice the card gives them, and is never given a choice the engine then refuses.

You find and log problems. **You do not fix them.** Do not change engine or client behaviour, bot play, replay files or repository settings. Test code and the harness you write are the only code you add.

## 2. Why this sweep exists

Recent defects were all found by a human playing, not by a test. Each is a *class* of defect, and the sweep must detect every class on every card:

| Defect found by play | Class | Detector (section 6) |
|---|---|---|
| Consecration never asked which one or two provinces; it used province 1 | The engine offers several options and the client submits the first without asking | C2 |
| A Reaction in the Engage window cost the Defender their first action | A window opened during resolution replaced the window underneath | E4, E5 |
| Pass all battles was offered, then refused | The client offers something the engine refuses; a stale record stays open | E4, C8 |
| Two copies of a granted ability shared one use per turn | Limits counted per ability, not per copy | E6 |
| Ring of Water: a Personality at home could not be chosen | A legal engine option has no click path | C1 |

The existing audits (`docs/audits/choosing-flow-audit.md`, `cancel-action-audit.md`, `decision-audit.md`, `multi-window-inventory.md`) check the client **by panel shape**, not by playing each card. That gap is what you are closing. Read them so you reuse their routing and do not repeat their work.

## 3. Sources of truth, in order

1. `docs/rules/RULINGS.md` and `docs/decisions/` (the rules owner's rulings; these override everything below).
2. The card's printed text for its pinned printing: `CardCatalog.Get(id).Text`, and the scan under `src/L5R.Client/Content/`.
3. `docs/rules/COMPREHENSIVE_RULES.md`, then `docs/rules/EMPEROR_EDITION_CORE_RULES.md`.

The engine's own code and ability labels are **not** a source of truth. Write down what you expect from sources 1 to 3 *before* you run a card, and never derive the expectation from what the engine does.

Where the text is ambiguous and no ruling exists, do not guess: log `RULING_NEEDED` with both readings and move on.

## 4. Scope

- **Cards:** `CardCatalog.PlayableFromDecks` (not `ScenarioOnly`, not `CreatedOnly`). The reference library lists about 2,150 cards: roughly 810 Personalities, 600 Strategies, 150 Holdings, 133 Spells, 127 Items, 122 Followers, 82 Events, 53 Strongholds, 37 Celestials, 26 Regions and 10 Rings. Take the true list from the catalogue at run time and record its count.
- **Per card:** every ability id in its `Abilities` (about 2,400 in `AbilityCatalog.All`: Battle, Reaction, Limited, Open, Battle/Open, Focus Effect and trait timings), its static `Effect`, its keywords that carry rules (Cavalry, Reserve, Unique, Tireless and so on), and its entry into play (recruit, equip, attach, play from hand).
- **Rulebook actions**, tested once each, then per card where a card modifies them: Equip, Equip (Battle), Tactical Advantage, Lobby, Favor actions, Proclaim, Order Seppuku, Pass, Pass all battles.
- **Order:** first every card in `src/L5R.Client/Content/preloaded-decks.json` (these are the decks actually played), then the rest by type.

A card the catalogue marks unsupported is logged `SKIPPED_UNSUPPORTED`, never as a pass.

## 5. Harness

Build on what exists; do not invent a second engine path.

- **Engine (headless):** `MatchEngine.FromTestState(state)`, `QueryActions(player)`, `Execute(command)`, `State`, `GetView(player)`. Fixture helpers are in `tests/L5R.Core.Tests/Batch336Support.cs` (`Table`, `Add`, `Enabled`, `Offer`, `Accept`, `Reject`, `Edit`). Suites are classes whose name ends in `Tests` with `Run(TestRunner)`; run one with `--filter`. `ChoosingFlowAuditTests.cs` already routes every ability to its client panel: reuse that routing to pick the click script for a card.
- **Client (native, mouse only):** capture modes in `src/L5R.Client/Main.*Capture.cs`, run by `tools/check-*.sh` with `--capture-mode`. Use `ReactionCaptureTable`, `SupportFixtureCard`, `LoadSupportFixture`, `SupportClick` (real mouse events; `reachable: true` for a covered card), `StabilizationButtons`, `OtherSeatDeclinesUntil`. Recent examples to copy: `Main.ProvinceSetCapture.cs`, `Main.EquipBoxCapture.cs`, `Main.BattleSelectCapture.cs`, `Main.PassAllCapture.cs`.
- **Mouse only means:** every step the player would take is a `SupportClick` on a card tile, a province or a sidebar button. Calling `Choose`, `ChooseTarget`, `_session.Submit` or any other internal method for the acting seat is not allowed and invalidates the card's result. The *other* seat may be driven by commands.
- **One generic driver, not 2,000 hand-written scripts.** Write a data-driven driver that, for a card and an ability, builds the smallest legal position (section 7), runs the engine checks, then plays the same use by clicks. Hand-write a fixture only when the driver cannot build a legal position, and log that it was hand-written.
- **Toolchain:** `export PATH=/Users/mdornbrook/L5R/.tools/dotnet:$PATH`. A new worktree needs `ln -s /Users/mdornbrook/L5R/.tools .tools`. Run only one Godot check at a time.
- **Work in a worktree** on a `claude/<issue>-card-validation` branch. The repository is public: commit the harness and the report, never screenshots, logs, caches or binaries. Run output goes under `artifacts/` (ignored by Git).

## 6. What to check for every ability

Record the expectation (section 3) first, then run. Each check has a code used in the log.

### Engine checks (headless)

- **E1 Offered when legal.** With every printed condition met, the ability is offered *enabled* to the right player at each printed timing (Limited on your Action phase, Open in either player's, Battle only with a unit at the current battlefield unless the text says otherwise, a Reaction only in its trigger's window, Engage only in the Engage window).
- **E2 Refused when not.** At every other timing, and with each printed condition removed in turn (wrong keyword, bowed performer, no legal target, unpaid cost, not opposed, wrong phase), it is not offered or is listed disabled with a reason that names the true cause.
- **E3 Cost and effect.** Every enabled option validates and is accepted on a fresh engine. Costs are paid exactly (Gold, bowing, discards, Honor, destroyed cards). The effect matches the text for every legal target kind. Compare the full state before and after: anything changed that the text does not account for is a finding.
- **E4 Window integrity.** After the action and every window it opens are answered or declined, nothing is left open: `PendingChoice`, `PendingEngage`, `PendingAttack`, the pending-action records and `SuspendedWindows` are all clear, and `HasOpenDecisionState()` is false. If a window was open *before* the action (Engage, before-resolution, an announce window), that same window is open again afterwards and can still be closed normally. Repeat with a Reaction in hand that answers the action (Advanced Intelligence for a Recon Strategy; a negating Reaction for anything negatable).
- **E5 Priority and opportunities.** A Reaction never spends a battle action: after it, priority, `FirstActionPlayerId` and `ConsecutivePasses` are what they were, and no `passed` event was recorded for a player who did not pass. After a Battle, Open or Limited action, the opportunity passes as the rules say (including a granted additional action). Run every Engage-window ability as the Attacker **and** as the Defender.
- **E6 Usage limits.** Once per turn unless printed otherwise: a second use is refused, and it is available again next turn. Two copies of a granted ability (two granting cards) give two uses. A card returned to the hand or a deck forgets its use and may grant again. Once-per-battle and once-per-game limits hold across the boundary they name.
- **E7 Negated and interrupted.** When the action is negated, its costs stay paid, none of its effects happen, and E4 still holds. When its target leaves play or becomes illegal before it resolves, the result follows the rules, with no exception thrown and no stuck state.
- **E8 Durations.** "Until the turn ends", "until this battle ends" and "permanently" each end (or persist) at exactly that point, including through a second battle and into the next turn.
- **E9 Hidden information.** The other seat's `GetView` and its events never reveal a hidden card's identity (hand, face-down province, deck) that the rules do not reveal.
- **E10 Determinism.** Re-executing the recorded commands from the starting state gives the same final state digest.
- **E11 Afterwards.** Pass and Pass all battles are still accepted when they are offered, and the battle can resolve to its end.

### Click checks (native client)

- **C1 Reachable.** Starting from clicking the card (in the hand, on the table, or its entry in the sidebar), every enabled engine option for the ability can be submitted by clicks alone. Enumerate the distinct values the engine's enabled options take for the card and try to reach **each** one.
- **C2 Nothing chosen for the player.** For each of these command fields, if the engine's enabled options for this use differ in it, the player must be asked and must click an answer before Confirm is enabled: `PerformerId`, `TargetId`, `TargetPlayerId`, `Province`, `Provinces`, `Choice`, `CostOption`, `CardIds`, `Selections`, `DeckPosition`, `CreatedCard`, and the Gold `SourceIds` when more than one payment is possible. A value that is submitted without a click for it is a finding even when the result happens to be legal. The only exceptions are the documented defaults in `docs/decisions/` (a single legal answer is taken without asking).
- **C3 A clear prompt.** While a choice is pending the sidebar says what to choose in words a player would use, and names how many when it is a count ("choose one or two of your provinces"). Every legal answer is highlighted on the table, and nothing illegal is. Record the prompt text verbatim.
- **C4 Table and list agree.** Clicking a legal card or province on the table chooses it exactly as its row in the sidebar does. Clicking an illegal one changes nothing and says why.
- **C5 Confirm and Cancel.** Confirm is disabled until every choice is made. Cancel action is present below Confirm at every step. Cancel leaves the engine version unchanged and returns the sidebar to where the player began. Back undoes one choice.
- **C6 Visible.** The prompt, the answers and Confirm are in view without scrolling at 1280x800 and at 1920x1080.
- **C7 Both seats.** The same use works when the player is seat 0 and seat 1.
- **C8 Client and engine agree.** No button the client shows enabled is refused by the engine (watch the notice line for a refusal after any click). After the action, the sidebar heading and tracker match the engine's phase and open window (no stale "ENGAGE"), and the card's use counter matches E6.
- **C9 No errors.** No `ERROR:`, `SCRIPT ERROR:` or unhandled exception in the native log, and no crash report written.

## 7. Positions to build for each ability

At least these, each as its own logged case:

1. **Baseline:** the smallest legal position. One legal performer, one legal target, exactly enough Gold.
2. **Choices:** two or more legal performers, two or more legal targets, and (where the text allows) targets on both sides, at home and at the battle, in a discard pile and under a Stronghold.
3. **Each condition removed**, one at a time (for E2).
4. **Role and timing:** as Attacker and as Defender; on your turn and the opponent's; in the Engage window, the Combat Segment and before resolution, as the timing allows.
5. **Answered:** the opponent holds a Reaction that answers or negates it (for E4, E7).
6. **Edges the text creates:** the last province, one card in hand, an empty deck or discard pile, a Unique already in play, a bowed or dishonorable target, zero and maximum for any "X" or "one or two".
7. **Twice:** a second use the same turn, a use next turn, and a second copy of the card.

## 8. Log output

Write everything under `artifacts/card-validation/<run-id>/` where `<run-id>` is `YYYYMMDD-HHMM-<short commit>`. The run must be resumable: on restart, skip cases whose record already exists for the same commit.

**`results.jsonl`**, one line per case (card x ability x position x seat):

```json
{"run":"20261213-0900-14d16b77","card_id":"oracle-l5r-1458","card":"Consecration","type":"Spell","ability":"consecration-watch","timing":"Open",
 "position":"choices","seat":0,"layer":"client",
 "expected":"Bow this card; the player chooses one or two of their provinces; a watch is set on exactly those provinces. Source: printed text.",
 "checks":{"E1":"PASS","E3":"PASS","E4":"PASS","C1":"FAIL","C2":"FAIL","C3":"FAIL","C5":"PASS"},
 "status":"FAIL","findings":["F-000123","F-000124"],"fixture":"generic","duration_ms":8421,
 "evidence":{"native_log":"logs/oracle-l5r-1458.consecration-watch.choices.s0.log","screenshot":"shots/oracle-l5r-1458.choices.s0.png","commands":"cmds/oracle-l5r-1458.choices.s0.json"}}
```

`status` is one of `PASS`, `FAIL`, `BLOCKED` (no legal position could be built; say why), `RULING_NEEDED`, `SKIPPED_UNSUPPORTED`, `NOT_RUN`. Each check is `PASS`, `FAIL` or `N/A` with a reason. A check you did not actually execute is `NOT_RUN`, never `PASS`.

**`findings.jsonl`**, one line per defect:

```json
{"id":"F-000123","code":"C2","severity":"S2","card_id":"oracle-l5r-1458","card":"Consecration","ability":"consecration-watch",
 "title":"Provinces are not asked for; province 1 is submitted",
 "expected":"The player is asked to choose one or two provinces (printed text).",
 "actual":"Clicking the card then Use Consecration submitted Provinces=[0] with no province click. The engine offers 10 sets.",
 "rule_ref":"Printed text; Comprehensive Rules, Targeting",
 "repro":["Fixture: Action phase, seat 0, Consecration on a Shugenja at home, 4 provinces","Click Consecration","Click Use Consecration"],
 "evidence":{"native_log":"...","screenshot":"...","commands":"..."},
 "class_key":"client:province-set-without-target-player","also_affects":["oracle-l5r-...","..."],"confidence":"high"}
```

- `code` is the failed check (E1 to E11, C1 to C9), or `CRASH`, `HANG` (no progress in 60 s), `TEXT_MISMATCH` (catalogue text differs from the printing) or `RULING_NEEDED`.
- `severity`: **S1** wrong game result, stuck game, crash or hidden information leaked. **S2** a legal play cannot be made, or a choice is made for the player. **S3** misleading or missing prompt, wrong highlight, stale display. **S4** cosmetic.
- `class_key` groups findings with one cause. Give the same key to every card that fails the same way and list them in `also_affects`, so one fix can be made per class.
- `confidence` is `high` only when you reproduced it twice. A case that fails once and passes on re-run is logged with code `FLAKY`, not dropped.

**`summary.md`**, written at the end and after every 100 cards:

- Commit, date, count of cards in scope, cases run, and counts per status.
- A table per check code: pass, fail, N/A, not run.
- Findings by severity, then by `class_key` with the number of cards each affects, most cards first.
- Every `BLOCKED`, `RULING_NEEDED` and `NOT_RUN` card listed by name with its reason.
- A plain statement of what was not covered.

**`coverage.csv`**: one row per card with its abilities, the positions run, both-seat coverage, and overall status, so a missing card is visible at a glance. Every card in scope must have a row.

## 9. Rules for the run

- **Prove the harness first.** Before the sweep, run it against the commits just before these fixes and confirm it reports each defect: #1512 (Engage window), #1516 (stacked copies), #1523 (Consecration), #1529 (Ring of Water). A detector that misses its known defect is fixed before you go on. Report this self-test in the summary.
- **Never report a pass you did not observe.** No sampling presented as full coverage; say exactly which cards and positions ran.
- **Do not re-report known issues** as new: check open GitHub issues first and cite the issue number instead (for example #1528, the intermittent Sheltered Port tooltip).
- **A failure that stops a card does not stop the run.** Log it, capture evidence, reset the fixture, continue.
- **Check your own fixture before blaming the card.** If the position is illegal under the rules, that is a harness fault: fix the fixture and re-run.
- **Do not open one GitHub issue per finding.** Deliver the logs and the summary; the rules owner (Mendon) decides what to file. Ask him before anything that changes bot defaults, player data folders or the replay format.
- **Not covered by this sweep, say so in the summary:** Windows, online play, bot behaviour, art, and the feel of animations.

## 10. Deliverables

1. The harness (driver, fixtures, capture mode, one script to run it and one to resume it) on a branch with a handoff, per `AGENTS.md`.
2. `results.jsonl`, `findings.jsonl`, `coverage.csv` and `summary.md` under `artifacts/card-validation/<run-id>/`.
3. A short written report: how many cards passed cleanly, the defect classes ranked by cards affected and severity, the rulings needed, and what remains unrun.
