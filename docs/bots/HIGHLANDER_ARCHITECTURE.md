# Highlander: architecture brief (issues #1566, #1568)

**Status: decided by Mendon on 2026-12-16 (section 8). Stage 0 is built (`experiments/2026-12-16-highlander-stage0.md`); the later stages are not.** This is step 4 of `HIGHLANDER_BRIEF.md`. It rests on the diagnosis
(`experiments/2026-12-15-highlander-diagnosis.md`) and the three interview rounds (`interviews/2026-12-16-highlander-interview*.md`). Section 8 lists the decisions that are his.

## 1. What today's Hard is

Hard is the Contender's rule chain (`src/L5R.AI/TrainingOpponent.*.cs`, 23 tuned rules) with a sampled lookahead on top (`TrainingOpponent.Lookahead.cs`):

- At a Battle action, at the choice of defenders and at the attack, it takes the Contender's top three candidates and plays each out on four redealt copies of the match, with the Contender
  playing both seats, **to the end of this turn's attack**.
- It scores the end of the playout by material: a Province 12, a unit its Gold Cost plus Force, Honor 1.5 a point, **a card in hand 1.5**.
- Dynasty purchases, discards, attachments and duels are not searched; the Contender's rules decide them.
- A Read of the game (`src/L5R.AI/Read/`: ledger, belief, exchange, threat, posture) exists from the Conan strategy campaign. It runs in shadow; two of its rule families are opt-in, the rest
  were shelved.

## 2. What the evidence asks for, and why Hard cannot give it

| Finding | Evidence | Why today's Hard does it |
| --- | --- | --- |
| Out-recruited | 30 games; Hard would buy a Holding where Mendon bought a Personality 282 times, the reverse 88 | Purchases are a rule, not searched, and the rule prices Gold over static abilities and bodies |
| Hopeless defences, units lost defending | 27 + 10 games; it defended from behind on paper 138 times and won 4 | The playout ends with this attack, so a unit kept for next turn's counter-attack is worth only its Gold Cost plus Force |
| Cards spent for nothing | 57% of its battle cards go into battles with no Province result, Mendon's 25%; its hand at turn 10 is 4.0 against his 5.6 | A card in hand scores 1.5 and a destroyed 2-Force defender scores more; nothing after this attack is seen, so a kept card never pays off |
| It never passes when ahead | Rounds 2 and 3 (Q11, Q18, Q19) | The opponent in its playouts is the Contender, which spends its cards at once. Against that opponent, holding answers has no value |
| The Honor race, the final turn | 10 games; 28 lost to an Honor victory | Honor is linear in the score. There is no clock: nothing says "the opponent wins next turn" |
| Duels | Q9, Q10, Q20 | A fixed habit (focus twice, then strike), which he reads and plays against |
| Discards, Contemplate the Void, stacked attachments | Q13, Q14, Q15, Q5 | Rules written for the general case, with no reference to the opponent's free answers or the cards in hand |

## 3. What earlier campaigns already established

These results bind the choice (`CONAN_STRATEGY_BRIEF.md` section 2, `CONTENDER.md`, `ROADMAP.md`):

1. **More search alone did not help.** Wider candidate sets, a larger budget, searched purchases and a deeper horizon were each rejected or not repeatable against the Contender.
2. **Rules taken from Mendon's decisions at real positions gained** (`spreadwide` +24 games, `conf` +19, `raid` +13). **Rules written from a principle lost or did nothing** (Personalities
   first, unconditionally: -41).
3. **Rules that could only say no lost** (the attack estimate as a veto: -64). Against a bot that defends badly, not attacking loses.
4. **The arena cannot see what Mendon exploits.** Both bots share the same blind spots. A bot that keeps its hand gains nothing against an opponent that never punishes an empty one.

Point 4 is the main design constraint. The interview's largest finding (cards) is exactly the kind of strength Conan cannot reward as an opponent.

## 4. The options

- **A. More rules on the Contender.** Cheap and readable. History says they gain only when taken from real positions and stated with their context; unconditional ones lose.
- **B. More search.** Already tried in width, depth and budget, without result. The search is not short of time; it is looking at the wrong horizon with the wrong score.
- **C. A learned policy or evaluation from Mendon's games.** Excluded for now by the brief: the corpus is one player, 124 readable games, 118 of them his wins.
- **D. A mix.** Recommended, in the specific form below.

## 5. Recommended shape

Keep the search in charge of tactics. Change **what it is asked** and **how it scores the answer**, and put Mendon's rules in as context, candidates and score terms, not as overrides.

**5.1 The situation (extends the existing Read).** Computed at each decision from public information and both decklists:

- the clocks: turns until each side reaches 40 Honor or loses its last Province, and so "the opponent wins next turn";
- the threat Force of each unit as Mendon defined it (Force, plus potential bonuses, plus potential Province Strength penalties);
- the opponent's free answers on the table (repeatable bows, send-homes, destruction) and the answers its list holds;
- both hands as a resource, and the draw sources each side has;
- a posture drawn from these: build, press, hold, Honor sprint, all-in, recuperate.

**5.2 The battle ledger (new).** For the current battle: the result as it stands (Province falls or holds, which units survive), and for a line of actions, the result it reaches. This carries
the interview's central rule: a card is a candidate only if some line containing it changes the result, and "pass" is always a candidate when ahead. When losing, lines that destroy
Personalities or attachments stay candidates.

**5.3 The score at the end of a playout.** Replace the flat material score with terms the interviews named, each with a weight that is fitted, not guessed:

- a card in hand worth more as the hand shrinks, and more against an opponent with cards;
- a Personality worth its abilities and its action in battle, not only Gold Cost plus Force;
- Force concentrated in one unit discounted by the opponent's free answers to a unit;
- Honor as a clock, steep near 40 and near a loss by dishonour;
- the playout run through the opponent's next turn where the decision is to defend or to buy.

The weights are fitted on self-play snapshots, as `ValueModel` is today. Mendon's reference positions are the check, not the training data.

**5.4 The opponent in the playouts.** A second playout opponent that holds its answers and passes when ahead, built from the same rules as Highlander. With it, keeping a card has a
measurable value inside the search. Its faithfulness is checked by how often it picks Mendon's recorded move.

**5.5 Direct rules where search does not reach.** In one numbered registry (H-n), with card rules beside it (CR-n):

- duels: the estimate and thresholds he gave (lost, won outright, strike at about 75% or 50% between);
- the final turn: all-in, split evenly, test against Province Strength, no bowing in the Action phase;
- purchases: his buying rules 1 to 7 as candidates for a searched purchase, not as an order;
- discards of win-condition cards, Contemplate the Void (CR-6), spreading attachments.

**5.6 Where it lives.** A new arm, `BotContext.Highlander()`, with its own rule names. `Hard()` and the Contender are not changed by this work.

## 6. Build order

Each stage is measurable alone and can be kept or dropped alone.

| Stage | What | Evidence it answers |
| --- | --- | --- |
| 0 | Test bed: the interview positions as a decision test set (Q21 and Q23 excluded at his word), the sparring opponent of 5.4, arena arms against Conan, the Contender and the Champion | The arena's blind spot (section 3, point 4) |
| 1 | Battle ledger, pass when ahead, the worth of a card | 57% against 25% of battle cards; patterns 2, 5 and 6 |
| 2 | Defence: decline what cannot hold, one Infantry defender a Province, the playout through the next turn | 27 + 19 games |
| 3 | Purchases and attachments | 30 games; Q5, Q15 |
| 4 | Clocks: the Honor race and the final turn | 10 games; Q4, Q6 |
| 5 | Duels, discards, card registry | Q9, Q10, Q13, Q14, Q20 |
| 6 | "Hard (trial)" in the practice setup | The brief |

## 7. How it is measured

- **Decision tests:** at each interview position Highlander must make Mendon's choice, or avoid the fault he named. These are regression tests, kept few.
- **Arena, paired:** against the most recent Conan (commit recorded), with the test tiers and the sequential stopping rule of `CONAN_CAMPAIGN_BRIEF.md` section 4. Target 80%, not a gate.
- **Guards:** none in the arena. Mendon, 2026-12-17: "Let's not do Contender and champion checks. I think they're going to be a lot of wasted cycles." Each arm is measured against Hard,
  paired game by game with a plain `highlander` run on the same block (the stage 0 baseline already shows Highlander at Hard's level against both).
- **The sparring opponent:** Highlander against the previous Highlander, which does punish an empty hand.
- **Agreement with Mendon:** on the diagnosis set during the work, on the held-out fifth once, at the end.
- **Mendon's games** against the trial entry are the final judge.
- **Time:** about 10 seconds on a hard decision in play; the arena runs a faster setting of the same bot.

## 8. Decisions for Mendon

1. **The shape.** Search kept, with a new score, a battle ledger, a second playout opponent and a numbered rule registry (section 5); or another of the options in section 4.
2. **The first stage.** Cards in battle (stage 1, the largest measured gap), or purchases (the largest count of games).
3. **The playout opponent.** May it be tuned until it picks his recorded moves more often? This uses his games to model the opponent, not to choose Highlander's own moves; the brief's
   rule against imitation is about the latter, but the line is his to draw.
4. **The score.** Fitted on self-play with terms named by the interviews, or weights set by hand from his answers and adjusted by test.
5. **The held-out fifth.** Opened once at the end, or kept for a later comparison between Highlander versions.

### Mendon's decisions, 2026-12-16

Mendon:

> 1. the mix above.
> 2. cards in battle
> 3. yes
> 4. Your recommendation
> 5. once at the end

So: (1) the shape of section 5; (2) stage 1, cards in battle, comes first; (3) the playout opponent may be tuned until it picks his recorded moves more often; (4) the score is fitted on
self-play with the interviews' terms, his positions being the check; (5) the held-out fifth is opened once, at the end. A later session treats these as settled.

## 9. Risks

- Interview rules have lost games when encoded as overrides. Here each enters as a candidate or a score term, is measured alone and is kept only if it gains.
- A score fitted on bot games learns bot habits. The decision tests and Mendon's trial games are the check.
- Longer playouts cost time: a playout is about 45 ms today and a search about half a second, so a horizon twice as long fits inside the limit, but the arena slows.
- The corpus is one player, and all but six games are his wins. What beats Mendon may not be what beats other players.
- The Conan strategy campaign's Read was measured against the Contender, where most of its families were null. Their value against Conan and against Mendon is not known.
