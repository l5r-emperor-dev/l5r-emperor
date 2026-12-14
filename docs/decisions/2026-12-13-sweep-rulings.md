# Rulings from the card validation sweep

Issue #1533. The card validation sweep (#1530, run `20261212-1818-14d16b77`) raised the following questions, and Mendon answered them on 2026-12-12.

## Rulings

1. **Elite Sentry.** "The card text does not match Oracle text and has no errata note. Use the scan text, which does not include the tireless element. The action straightening its unit even if bowed is once per turn." And: "other ability is limited to battle."
   - Scan text (Second City): "Battle: Target an enemy card without attachments: Destroy it. Battle/Open: Even if this card is bowed: Straighten this card's unit."
2. **Traits.** "Akodo Shihiro's text is a trait is not optional. It occurs automatically." And: "If a trait doesn't say 'may' it is not optional."
3. **Tempest of Flame.** "May attach to any shugenja. If it is attaching to a Fire or Void Shugenja, it's cost is 3. The refusal is wrong."
4. **Face-down province targets.** The engine offered the real id of a face-down province card, which no view holds (Merchant Outpost, Shosuro Hawado). Mendon: "The engine shouldn't offer it." The cards themselves target face-down province cards, so the decision is narrower: the engine names such a target by its place, the id every view already gives it, and never by the card's id.

## What changed

- **Elite Sentry.** `elite-sentry-straighten` is `Tireless` (usable while the Follower is bowed) and once per turn. It is no longer unlimited. Its label follows the scan, and it has a box on the scan (`ability-regions.json`, `overrides.json`).
- **Traits applied by the engine** (`MandatoryTraits.cs`). These are applied when their trigger happens and are never offered. A command to use one is refused.
  - The entry Honor changes: Akodo Nojima, Ikoma Ayumi, Akodo Tsudoken (exp 2), the seven Celestial Swords' "Gain 2 Honor", and The Ancestral Sword of Hantei. They go through `ApplyMandatoryEntryEffects`, after any Proclaim window, per the earlier ruling.
  - Akodo Shihiro's +1F: just before another player's action resolves (`RunAbilityEffects`).
  - Matsu Rika's +1F: after her controller's Bushido Virtue action resolves, three times per turn.
- **Tempest of Flame.** Equip no longer requires a Fire or Void Shugenja. The 1 Gold discount for one is unchanged.
- **Face-down province targets.** Every offered target that is a face-down province card is `hidden-p<owner>-province<n>`, and a command naming that place is the card there. A real id is still accepted, so recorded replays keep their meaning (issue #586 set the same convention for Border Keep).

## Not yet done

These are mandatory traits that need a choice: Celestial Sword of the Scorpion (choose a player), Thick Marsh (choose an enemy card), Bayushi Makubesu (where his Followers go) and The Spider's Web (which Weapon). They are still offered as Reactions, because the engine has no prompt yet that the player cannot decline. (Done in #1538, below; The Spider's Web says "may".)

These traits were not reviewed, and stay as they were:
- the Invest traits (paying is the controller's choice);
- the traits that say "may";
- the other traits whose text has not been reviewed against this ruling: Band of Brothers, Goju Kaxt, Hantei XVI, Iuchi Shaocheng, Kakita Kae, Sengmai, Shard of the Great Death's Bones, Shinjo Hayan, The Governor's Estate, The Ivory Sword, The Tachikaze, Words of Consecration and Goju Asuka.

## Follow-up: target pickers (issue #1536)

Mendon, on the sweep's "an answer is pre-selected" finding: "The pre-selection is fine. If there are multiple legal performers, I should always be able to choose a different one." Three defects were confirmed by hand and fixed:

- **Dependent second targets** (Sudden Movement, Iuchi Karasu, Shinjo Kinto - exp2, the Ninja switch, Suiteiru no Oni). A slot whose legal cards depend on the card chosen for an earlier slot declares it (`TargetSlot.NarrowedBy`). Its offer now carries `TargetSlotOption.NarrowedBy` and `NarrowedCandidates`: for each candidate of the earlier slot, the cards legal beside it. Once that card is chosen, the client offers only those, drops a later choice that no longer fits, and does not enable Confirm on a pair the engine refuses. `CardIds` is unchanged (every card legal beside some choice).
- **A Reaction's performer in a multi-target draft** (Seeking the Truth). In a Reaction window the performer step is not asked first, and the multi-target picker drew no performer list. It now draws the Reaction performer list (and takes a click on another legal performer on the table) whenever there are several.
- **A province target on a Region or Celestial** (The Second City). The support-card draft now draws the province list and keeps Confirm disabled until a province is chosen.

## Follow-up: mandatory traits with a choice, the unreviewed traits (issue #1538)

Mendon, 2026-12-13: "if there are no legal targets an automatic effect does not resolve and should be skipped/negated." On Hantei XVI: when a non-Unique Political Strategy is in the discard pile or Fate deck, the player must take one. On Invest: paying is the controller's choice, so it stays optional.

- **From rules revision 7**, a trait without "may" that needs a choice (`MandatoryTraits.NeedsChoice`) stays in its window with its own picker. While it can be used, its controller's pass of that window ("Pass reaction", "No Reactions" when announcing, or skipping it once announced) is listed disabled with the reason, and refused. With no legal choice it is not offered, so the window is passed and the trait does not resolve. A game recorded under an earlier revision replays as played.
- **The traits:** Celestial Sword of the Scorpion, Thick Marsh, Bayushi Makubesu, Band of Brothers, Shard of the Great Death's Bones, Goju Kaxt, Hantei XVI, Iuchi Shaocheng, Sengmai, The Ivory Sword, Words of Consecration.
- **Reviewed and unchanged:**
  - The Spider's Web, Kakita Kae, Shinjo Hayan's assign, Goju Asuka's give-control, The Governor's Estate and The Tachikaze each say "may", so they stay optional.
  - Shinjo Hayan's Sensei discard and Goju Asuka's straighten negation were already applied by the engine.
  - Invest stays optional.
- **Not done:** Hantei XVI's search lets the player choose which pile to search. If the chosen pile has no qualifying card, the search ends with nothing even when the other pile has one.
- **Face-down targets** in the sidebar's target list read as the province picker does ("Opponent's Province 2 · Face down"), with no Force.

## Follow-up: Two Hands (issue #1540)

Mendon, 2026-12-13, after playing Two Hands on Mirumoto Gobashi: it "needs to grant 2 actions to a player in sequence after it is played before the opponent gets to take an action." His second action was a Strategy from his hand, which the engine treated as an ordinary action: it ended the two actions and passed priority. Asked what may take them, he chose the Kensai's unit plus the Strategies he performs.

- **From rules revision 8**, a Strategy the chosen Kensai performs takes one of Two Hands' actions, as a card in his unit does, and the player keeps priority for the other. A Strategy another Personality performs still ends them. A game recorded earlier replays as played.
- The held-action box reads "any cards in his unit, or a Strategy he performs, may act".

## Follow-up: Ring of Earth after an opposed battle (issue #1546)

Mendon, 2026-12-14: after winning a battle in which he was opposed and lost no Personalities, with Pass all battles taken, he was not offered Ring of Earth. "Ring entering play conditions being met should trigger the enter play condition and disrupt the pass all battles command. Pass all battles ONLY should pass engage reactions and the first battle action of a battle."

- The engine already opened the after-battle recruit window under Pass all battles and waited for the player. Pass all battles declines only the Engage Reactions.
- The fault was the condition: "ever any enemy units at that battlefield" was read from the armies left at the resolution, so an enemy destroyed by a battle action before it withheld the Ring. From rules revision 9 each player's facing of enemy units is recorded before and after every command of the battle (R-110). False Ring of Air's "ever a unit on the opposing side" reads the same record. A game recorded earlier replays as played.
