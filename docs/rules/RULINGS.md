# Rulings register

This is the durable, greppable record of Mendon's (`mdornbrook`) rules rulings. Its purpose is
so agents implementing or reviewing cards do not have to re-derive an interpretation from a
decision doc's prose, and do not contradict a ruling that was already given.

**A ruling only becomes an entry here once Mendon has actually stated it.** An agent's own
"reading" of a card, offered for Mendon to confirm or correct, is not a ruling — it stays in the
originating decision doc under a "Readings" (or "Readings for Mendon to confirm or correct")
heading until he answers it. Do not add an entry from a reading alone, even a plausible one.

## Adding an entry

1. Confirm the text you want to add is attributed to Mendon as a ruling (not a reading awaiting
   confirmation) in a `docs/decisions/*.md` file.
2. Add it under the closest existing heading, or a new one if none fits, as the next `R-NNN`.
3. Keep the ruling text to one to three sentences, faithful to what the decision doc records —
   do not paraphrase it into something stronger or broader than what was actually ruled.
4. List the cards or engine primitives it touches (names, and oracle ids when the decision doc
   gives them), the date, and a link to the decision doc.
5. If a later ruling narrows, extends or overrides an earlier entry, add the new entry and note
   the relationship in both; do not silently edit the old one's meaning.

## Durations and modifiers

### R-001 — Durations default to until end of turn, not permanent
An effect is permanent only if its printed text says so; otherwise a duration (including a
province-strength change) lasts until end of turn, and a Region's effect on a province is passive
"while attached" rather than a one-time permanent change.

- **Cards/primitives:** Only Willing Spirits, Boastful Proclamation and Debt to the Kaiu are
  permanent. Changed to until end of turn: Ring of Earth, Tamori Kusugi, Burn the Towers,
  Besieged, Yoritomo's Guidance, Improved Defenses, Expensive Achievement, Siege Volley, Genji's
  Students, Indomitable Home, Stone-Hewed Shrine, Scavenging Party, Yogo Adi, The Second City,
  Courtesy of the Crane.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R3)

## Battles and provinces

### R-002 — A battle can be fought at a battlefield with no province
A battlefield may have no province, either because it was declared without one or because its
province was destroyed before engagement (e.g. two fronts). Such a battle resolves normally,
destroys no province, triggers no "destroys a province" effect, and has no adjacent battlefields.
The declarer of the Attack Phase is the Attacker unless a card says otherwise.

- **Cards/primitives:** Additional battlefields numbered from 100
  (`MatchEngine.FirstAdditionalBattlefield`), `MatchView.Battlefields`. Wired for Surprise Attack,
  Chikushudo's Trickery, Shinobi Assault, Two Fronts, The Perfect Moment.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R1)

### R-023 — Plains of Otosan Uchi: reveal order, Honor timing and province-card targeting
The 10-Honor loss fires whenever the province is destroyed (the printed "before" ordering is
immaterial). Provinces still reveal left to right; reaching Otosan Uchi with both slots face down
asks the controller which to reveal first (Left/Right), then each resolves in that order. The
second slot is created empty, refilled face down, and never revealed the turn the Region enters
play. Both cards share the underlying province's one battlefield and its adjacency. An effect
that targets "a card in a province" (Shosuro Toson's Reaction) may hit only one of the two: a
Left/Right choice, replaced by the card's own title once it is face up.

- **Cards/primitives:** Plains of Otosan Uchi (oracle-l5r-5979); `ProvinceState.CardId2`,
  `HandleOtosanUchiProvinceReveal`, `DestroyProvince`, `BeginProvinceCardChoice` (Toson wired as
  the worked example).
- **Date:** 2026-09-30
- **Source:** [Plains of Otosan Uchi province rules](../decisions/2026-09-30-otosan-uchi-province-rules.md)

### R-091 — Conquest is used once per turn, across every battlefield
The rulebook Conquest ability is not Repeatable, so a player uses it once per turn. The limit covers every battlefield that turn: once a Conqueror is chosen and kept unbowed, no other Conqueror may be straightened and kept unbowed by Conquest that turn, at that battle or a later one. The Plain of Glass's "twice per turn during the same battle" gives two uses, both at one battle, which spend the turn's Conquest. Conquest is offered only when the attacker wins the battle (the engine's existing behaviour, kept: no change).

- **Cards/primitives:** `PlayerState.ConquestTurn`; `ContinueAfterResolution` and `FinishBattleResolution` (MatchEngine.cs); The Plain of Glass.
- **Date:** 2026-10-29
- **Source:** Mendon, issue #1147.

## Delays and negation

### R-003 — The shared delay mechanism
An effect a delaying card holds back is recorded per card, in application order, and applied at
its trigger point (end of battle, end of phase, end of turn, the next Dynasty Phase, or the End
Phase). Each delayed effect is re-validated when its turn comes: one that can no longer be applied
(e.g. move home from home) is negated; destroy, dishonor and bow apply from any location; an
effect on a card that has left play is negated.

- **Cards/primitives:** `MatchState.DelayedEffects`. Spirit of the Berserker, In the Heart of
  Battle, Deadly Orders, Halls of the Forgotten, The Honor of the Lion, The Loyalty of the
  Scorpion, The Compassion of the Unicorn, The Courage of the Mantis, The Honesty of the Phoenix,
  The Strength of the Spider's Focus Effect. Journey's End Keep's printed "will not be negated or
  delayed" is honoured against this store.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R2)

### R-004 — Wholly vs. partially negated actions, for records
A partially negated action counts towards a record of what an action did; a wholly negated action
does not.

- **Cards/primitives:** Records built in the mechanics batch (group D), e.g. the per-player Recon
  counter and the attach log.
- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

## Additional actions and passing

### R-005 — Using a Reaction is always optional; a player may always pass
No Reaction is ever mandatory to use, and a player retains the right to pass at any decision point
where passing is otherwise available.

- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

### R-006 — Aramasu's Legacy follows its scan
The additional Attack Phase bows the controller's army until after the next Straighten Phase ends;
Mantis Clan Magistrates and attachments are not bowed by it.

- **Cards/primitives:** Aramasu's Legacy (stronghold-wave-23).
- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

### R-007 — Beyond the Line's performer
Beyond the Line may be played by either player, but only its player takes the granted action.
Hidden Falls Dojo is the one Recon Limited/Open ability that targets a province.

- **Cards/primitives:** Beyond the Line (strategy-wave-69), Hidden Falls Dojo.
- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

### R-109 — Two Hands' actions include Strategies the Kensai performs
Two Hands' "two additional Battle actions from cards in his unit" may also be taken with Strategies from the hand that the chosen Kensai performs. The player takes both before the opponent acts. A Strategy another Personality performs is an ordinary action and ends them.

- **Cards/primitives:** Two Hands (oracle-l5r-10175); `AdditionalActionGrant.StrategyPerformerId`, `StrategyPerformerGrantMatches` (TwoHandsStrategies.cs), from rules revision 8. Tests: `two-hands`.
- **Date:** 2026-12-13
- **Source:** Mendon, issue #1540: "Two hands needs to grant 2 actions to a player in sequence after it is played before the opponent gets to take an action." Asked what may take them: his unit plus his Strategies.

## Costs and payment

### R-008 — Equip (Limited) attaches Spells, Followers and Items
The Equip (Limited) designator is not restricted to Followers; it attaches any of Spells,
Followers or Items.

- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

### R-009 — Luxurious Silk's Gold Cost reduction is scoped to a Personality-Cost recruit
Luxurious Silk does not reduce the Dynasty recruit, or a recruit that pays all its costs
normally, but does reduce an action whose cost is a Personality's Gold Cost and whose effect
recruits that Personality.

- **Cards/primitives:** Luxurious Silk.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-010 — Deception Revealed only counts action-caused Ring bows
Only Rings bowed by an action (Limited, Open, Battle or Reaction), as a declared cost or as an
effect, qualify for Deception Revealed. A Ring bowed as the cost of a Focus Effect does not count.

- **Cards/primitives:** Deception Revealed.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-087 — "Discard this Celestial." after the colon is an effect, not a cost
Jizo's Mercy and Chagatai's Wrath print "Discard this Celestial." after the colon, so it is part of the effect, as for The Inevitable Grasp of Conquest and The Ways of Sensei Wu: if the action is negated, the Celestial stays in play.

- **Cards/primitives:** Jizo's Mercy (oracle-l5r-10563), Chagatai's Wrath (oracle-l5r-10816); `w829-jizo-mercy`, `w738-chagatai-end-phase`.
- **Date:** 2026-10-25
- **Source:** Mendon — [decision](../decisions/2026-10-25-celestial-audit.md). Issue #1114.

### R-088 — Lady Matsu's Rage sets no delayed destruction when its bow is negated
If Stalwart (or another negation) stops the bow, the "After the next time (this turn) it straightens, destroy it" half does not apply.

- **Cards/primitives:** Lady Matsu's Rage (oracle-l5r-4658); `lady-matsus-rage-bow-destroy`.
- **Date:** 2026-10-25
- **Source:** Mendon — [decision](../decisions/2026-10-25-celestial-audit.md). Issue #1114.

### R-108 — Tempest of Flame attaches to any Shugenja; Fire or Void pays 1 less
"Attaches to a Fire or Void Shugenja paying 1 less Gold" is a discount, not a restriction: it may attach to any Shugenja, and costs 3 on a Fire or Void one.

- **Cards/primitives:** Tempest of Flame (oracle-l5r-7866); `MatchEngine.Equip` (the Fire/Void requirement removed), `GoldQuotes.EquipGoldCost` (discount unchanged). Tests: `card-wave-566` (TempestOfFlameScenario).
- **Date:** 2026-12-12
- **Source:** Mendon — [decision](../decisions/2026-12-13-sweep-rulings.md). Issue #1533.

## Search and look

### R-011 — Ordered searches take from the first named location only
A search naming an ordered list of locations (e.g. "discard pile, then Fate deck") requires the
searcher to take a qualifying card from the first named location if one exists there; the searcher
chooses among that location's qualifying cards and never sees later locations. Only if the first
location has none may the searcher search the next. A searched deck is always reshuffled
afterward.

- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-012 — Ring search is an ordinary ordered search keyed on card type
Searching for a Ring uses the same ordered-search primitive as any other named-location search,
keyed on the Ring card type; an "after this card enters play: search" trait waits until the entry
windows close.

- **Cards/primitives:** Enslaved Djinn (oracle-l5r-10680), Celestial Sword of the Dragon - exp
  (oracle-l5r-10112), Asako Chukage (oracle-l5r-533); `PendingEntrySearches`.
- **Date:** 2026-09-25
- **Source:** [Rend the Soul, No Hiding Place, the Ring searches](../decisions/2026-09-25-rend-no-hiding-place-ring-search.md)

### R-110 — "Ever any enemy units" counts units gone before the resolution
Ring of Earth's "if there were ever any enemy units at that battlefield" and False Ring of Air's "ever a unit on the opposing side" count an enemy unit that was at the battlefield at any point of the battle, including one destroyed or moved away by a battle action before the resolution. A met Ring condition opens its after-battle window even when its player has taken Pass all battles, which passes only Engage Reactions and battle actions.

- **Cards/primitives:** Ring of Earth (oracle-l5r-6334), False Ring of Air; `PlayerState.EnemyUnitsEverAtBattle`, `NoteBattleOpposition`, `EverOpposed` (BattleOpposition.cs), from rules revision 9. Tests: `ring-of-earth-opposed`.
- **Date:** 2026-12-14
- **Source:** Mendon, issue #1546: "Ring entering play conditions being met should trigger the enter play condition and disrupt the pass all battles command. Pass all battles ONLY should pass engage reactions and the first battle action of a battle."

## Duels and focus

### R-013 — A Focus Effect is not an action
Bad Kharma and Footsteps of Madness may be played at any time, on top of other modifiers. A Focus
Effect is not an action.

- **Cards/primitives:** Bad Kharma, Footsteps of Madness.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-014 — He's Mine! and Bayushi Irezu act only in an accepted or mandatory duel
He's Mine! and Bayushi Irezu (same shape) act only in an accepted or mandatory duel.

- **Cards/primitives:** He's Mine!, Bayushi Irezu.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R5)

## Clans and keywords

### R-015 — There is no Ninja Clan; Ninja is only a keyword
Sixteen published cards that had incorrectly carried a "Ninja" clan alignment were corrected to
their actual clan.

- **Cards/primitives:** Goju Oyoto, Ninube Onchi (all versions), Ninube Shiho and four other Goju
  cards corrected to Spider; Shosuro Konishi, Tsuji, Chikata, Hawado - exp2, Bayushi Hurunayi,
  Mitsuo, Nitoshi, Amorie and Shosuro Nobu corrected to Scorpion.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R5)

### R-016 — "Ninja Personality" means a Personality with the Ninja keyword
Where a card's text refers to a "Ninja Personality", that means any Personality carrying the
Ninja keyword, not a member of a Ninja clan (there is none — see R-015).

- **Date:** 2026-09-25
- **Source:** [Mechanics batch](../decisions/2026-09-25-mechanics-batch.md)

## Units and Terrain

### R-017 — Whole-unit bow/straighten affects every card of the unit individually
An effect that bows or straightens a whole unit bows or straightens every card of that unit
individually, honouring any per-card prevention effect that would otherwise stop one of those
cards from being bowed or straightened.

- **Cards/primitives:** Fortitude, Barred Passage, Hard Pressed, Block Supply Lines, The
  Conqueror.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R5)

### R-018 — A Terrain can never be bowed or straightened
Terrain cards are exempt from every bow and straighten effect, regardless of source.

- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R5)

## Honor

### R-019 — Rhetoric and Solid Defense apply to any Honor gain or loss from an action's effects
Rhetoric and Solid Defense are offered whenever an action's effects cause an Honor gain or loss
(`GainHonor` opens an Honor-change Reaction window), not only on a loss. No published card prints
Honor as a cost before the colon (audited).

- **Cards/primitives:** Rhetoric, Solid Defense, `honorChangeReaction`.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-097 — Only holding the Imperial Favor bars Lobby; Favor tokens never do
"The only time they will be barred from lobbying for the favor is if they are currently holding the imperial favor "card" instead of the imperial favor tokens on Kyuden Otomo." A player who controls the Imperial Favor may not Lobby; Favor tokens on Kyuden Otomo - exp are not the Favor and never stop Lobby.

- **Cards/primitives:** Lobby (`lobby`, `dainagon-lobby`), Kyuden Otomo - exp (oracle-l5r-4646); `ValidateAbility`'s Lobby conditions.
- **Date:** 2026-11-16
- **Source:** Mendon, issue #1272 — [decision](../decisions/2026-11-16-otomo-favor-tokens-and-lobby.md).

### R-098 — Doji Dainagon's Open Lobby is the player's one Lobby, once per turn
"Dainagon may Lobby as an Open action" lets the player take their Lobby ability at another time; it is not a second Lobby ability. The two share Lobby's once-per-turn use: after either, neither is available again that turn. A new turn (the opponent's included) resets it.

- **Cards/primitives:** Lobby (`lobby`), Doji Dainagon (oracle-l5r-2070, `dainagon-lobby`); `ValidateAbility` and `RunAbilityEffects`.
- **Date:** 2026-11-18
- **Source:** Mendon, issue #1086 (the Imperial Favor tutorial) — [decision](../decisions/2026-11-18-dainagon-lobby-once-per-turn.md).

## Reaction scope and triggers

### R-020 — Cherry Blossom Festival bars Reactions, Proclaim included, not every trait-modelled ability
Cherry Blossom Festival bars Reactions, including Proclaim, but not Overconfident and not the 24
abilities the engine models as traits rather than Reactions.

- **Cards/primitives:** Cherry Blossom Festival, Proclaim, Overconfident; `TraitReactions`
  (audited against all 248 Reaction-timed abilities).
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-021 — The Killing Grounds fires once per player
The Killing Grounds fires once per player.

- **Cards/primitives:** The Killing Grounds.
- **Date:** 2026-09-25
- **Source:** [Emperor Edition rulings pass](../decisions/2026-09-25-emperor-edition-rulings-pass.md) (R4)

### R-022 — Personality-destruction Reactions fire on a qualifying play-to-dead transition
A Reaction to "your Personality is destroyed" is eligible when that Personality leaves play dead,
including from any action type or battle resolution; marking an already-discarded Personality dead
does not trigger it. Wording that requires destruction by or as an effect of an action excludes
battle-resolution deaths, and wording such as "another player's action destroyed" also requires
that source player.

- **Cards/primitives:** Crippled Sensei (oracle-l5r-9899); play-to-dead destruction Reaction window and action-source filters.
- **Date:** 2026-09-29
- **Source:** [Personality-destruction Reaction triggers](../decisions/2026-09-29-personality-destruction-reactions.md) (Mendon's clarifications in this task)

### R-024 — Inexorable negates the whole announced Reaction, not only a negation
Inexorable's printed text ("Its effects will not negate other effects") reads narrower than its
actual ruling: it negates the entire announced Reaction, whatever that Reaction would have done,
not only one that would itself have negated or modified something. It applies to any Reaction an
opponent announces during the Combat Segment (Phase.Battle), whether or not that Reaction targets a
card, reusing the existing whole-action negation primitive (`NegateDeferredAction`, ActionNegation.cs,
Yoritomo Sakuma's original card).

- **Cards/primitives:** Inexorable (oracle-l5r-3739); `NegateDeferredAction`; `CardWave566BeforeActionApplies`.
- **Date:** 2026-09-30
- **Source:** Mendon's ruling in issue #566's card-wave pass, correcting the fork's initial narrower reading of the printed text.

### R-025 — Wanted for Questioning's "custody" is flavor text, not a mechanic
"Your Magistrate takes him into custody" on Wanted for Questioning is flavor text with no mechanical
effect; the card is built from its remaining printed clauses alone (destroy the target's attachments
if he is dishonorable, then move him home).

- **Cards/primitives:** Wanted for Questioning (oracle-l5r-9208).
- **Date:** 2026-09-30
- **Source:** Mendon's ruling in issue #566's card-wave pass, resolving the rules-lane question tools/content/ee_p6_blockers.json had recorded for it.

### R-107 — A trait that does not say "may" is not optional
A triggered trait (no "Reaction:" designator) whose text has no "may" happens by itself when its trigger occurs; it is not offered to its controller to take or decline. Akodo Shihiro's "Before (each time)…" bonus is one.

- **Cards/primitives:** `MandatoryTraits.cs`: Akodo Nojima, Ikoma Ayumi, Akodo Tsudoken (exp 2), the Celestial Swords' and The Ancestral Sword of Hantei's entry Honor, Akodo Shihiro, Matsu Rika. A trait that needs a choice stays in its window with its picker, but its controller may not pass the window while it can be used (`MandatoryTraits.NeedsChoice`, rules revision 7): Celestial Sword of the Scorpion, Thick Marsh, Bayushi Makubesu, Band of Brothers, Shard of the Great Death's Bones, Goju Kaxt, Hantei XVI, Iuchi Shaocheng, Sengmai, The Ivory Sword, Words of Consecration. With no legal choice the trait does not resolve and is skipped. Hantei XVI's search must take a qualifying card. The Spider's Web says "may" and stays optional, as does Invest. Extends R4 (TraitReactions: a trait is not a Reaction). Tests: `mandatory-choice-traits`.
- **Date:** 2026-12-12; choices 2026-12-13
- **Source:** Mendon — [decision](../decisions/2026-12-13-sweep-rulings.md). Issues #1533, #1538.

## Regret, Embracing Virtue and attaching several cards from a discard pile

### R-026 — Embracing Virtue is checked before the End Phase's draw and hand-size discard
Embracing Virtue's "before an End Phase begins, if this card is in your discard pile: you may put it in your hand" is checked in the
End Phase, before the hand-size check. A player who takes it back on their own turn may therefore draw above their hand size and be forced to discard.

- **Cards/primitives:** Embracing Virtue (oracle-l5r-2313); `BeginEmbracingVirtue` (RegretEmbracingVirtue.cs).
- **Date:** 2026-10-03
- **Source:** Mendon's instruction when wiring Regret and Embracing Virtue (issue #619). Confirmed by Mendon on 2026-10-04: "an End Phase" is any End Phase, so each player's copy is asked at every End Phase (the active player first, once per copy per turn).

### R-027 — Regret counts the cards the winner's side focused; a stat bonus instead of focusing is not a focus
Regret's Focus Effect counts the cards focused by each player and makes the duel winner's controller lose Honor equal to the number of cards his side focused.
Abilities that add a bonus to a stat instead of focusing (Kakita Gonji) are not a focus and are not counted. Confirmed 2026-10-04: this holds for any "in place of focusing" ability, not only Gonji's.

- **Cards/primitives:** Regret (oracle-l5r-9923); Kakita Gonji (oracle-l5r-4167); `ApplyRegretFocusEffect`.
- **Date:** 2026-10-03
- **Source:** Mendon's instruction when wiring Regret (issue #619).

### R-028 — Regret's Open action attaches many cards at once, and is not Equip (Battle)
Regret's Open action behaves like the Dragon stronghold's equipping from a discard pile, except that the player may select several targets, pay for each of them, and then attach them to
Personalities; the legality of each attachment still applies. It is not the Equip (Battle) action (nor is Bayushi Nitoshi's), so a Personality attaching a Spell this way does not get Equip (Battle)'s
second, subsequent action to cast the Spell. Actions printed on cards attached this way are available at the player's next subsequent action in the phase (Action Phase or battle): a player who
attaches Blades of the Black Dragon can use it on their next turn to make an attack.

- **Cards/primitives:** Regret (oracle-l5r-9923); Bayushi Nitoshi - inexperienced (the "not Equip (Battle)" half); `GoldCostBasis.AttachSlotsCost`; `RunRegret`; `RegretEntryQueue`.
- **Date:** 2026-10-03
- **Source:** Mendon's instruction when wiring Regret (issue #619). The first implementation (PR #621) priced all the cards as one payment; Mendon's ruling of 2026-10-04 (R-029) replaces that.

### R-029 — Each card Regret attaches is its own Equip (Limited)-like action, resolved in full before the next
Regret's Open action treats each attachment as a standalone equip (Limited) action taken as part of the Open action. Each card is paid for independently, as an attachment (or its sub-type: Weapon, Armor,
Follower), so a Gold source that pays more for an attachment does so every time; each can be reacted to on its own; and each attaches and resolves its "after this enters play" effects before the next begins.
This refines R-028 (which left the payment as the implementation's reading).

- **Cards/primitives:** Regret (oracle-l5r-9923); Platinum Mine (oracle-l5r-9798); `AdvanceRegret`, `RegretStepSpec`, `EitherOrPayingFor` (RegretEmbracingVirtue.cs).
- **Date:** 2026-10-04
- **Source:** Mendon's ruling on the PR #621 readings (issue #619). The reaction opportunity of each card is the window of its entering play; a separate before-action window per card is not modelled.

### R-030 — An Open action is an Action Phase action unless an effect grants it in a battle
Regret has no Battle designator, so it is usable only during the Action Phase. Open actions are not normally usable in the battle segment and stay that way; if an effect grants the ability to play an
Open action during the Battle Phase, it may be played then.

- **Cards/primitives:** Regret (oracle-l5r-9923); the engine's Open timing (`AbilityActions`, `ValidateAbility`).
- **Date:** 2026-10-04
- **Source:** Mendon's ruling on the PR #621 readings (issue #619).

### R-031 — "Bow it ... Destroy it if it is an attachment": bow first, then destroy, as separate effects
Togashi Hiroto and Moshi Rukia - exp bow a target card without attachments and destroy it if it is an attachment. The card is bowed first, then destroyed. The two are separate effects: a Stalwart-style negation of the bow does not save the attachment from destruction, and a negation of the destruction does not undo the bow.

- **Cards/primitives:** Togashi Hiroto, Moshi Rukia - exp; `hiroto-bow` (CardAbilities.cs).
- **Date:** 2026-10-07
- **Source:** Mendon's ruling on the PR #676 readings (GC-2), issue #748.

### R-032 — A printed "If" before an effect is a conditional cost: unmet, the action cannot be taken
A condition written as "If ..." before an effect (Daidoji Ichigiku's Family Honor test, Moto Ming-Gwok's "If there is a dead Personality in any discard pile") must be met to take the action at all. Costs must be paid to take an action; an unmet condition bars it, so the action is not offered.

- **Cards/primitives:** Ichigiku, Moto Ming-Gwok - exp (personality-wave-135); `WlPersCoils.cs` requirement checks.
- **Date:** 2026-10-07
- **Source:** Mendon's ruling on the PR #676 readings (CM-1), issue #757.

### R-033 — "Then discard a card" after a search or look: the card just found may be discarded (Daisuke, Tselu, Shizuka)
For Kitsuki Daisuke - exp2, Shinjo Tselu - exp and Ikoma Shizuka (Terrain search) the card just taken into the hand may be the card discarded, and when it is the only card in hand it is discarded. This reverses the issue #368 answer for Shizuka (the found Terrain could not be discarded); Asahina Kitiaru - exp (#679) already followed this rule.

- **Cards/primitives:** Daisuke (oracle-l5r-10452), Tselu (oracle-l5r-10511), Ikoma Shizuka (oracle-l5r-10292); `SearchSpec.DiscardMayBeFound`.
- **Date:** 2026-10-07
- **Source:** Mendon's ruling on the PR #676 readings (CM-8, CM-9) and his follow-up on Shizuka (2026-10-08), issue #757.

### R-034 — A card without a unit that needs a performer is performed by the Personality in that unit (Daidoji Adachi)
Adachi's "opposing" counts a card with no unit of its own that requires a performer (a Strategy, a Holding): the performing Personality's unit stands for it, and the Personality's Madness tokens are compared to his printed Personal Honor. Pillowbook bars the discard.

- **Cards/primitives:** Daidoji Adachi (oracle-l5r-10449); `ApplyWlPersCoilsAfterAction`.
- **Date:** 2026-10-07
- **Source:** Mendon's ruling on the PR #676 readings (CM-13), issue #757.

### R-035 — A performer may be bowed unless the card says "unbowed"
A card that names a performing Personality without the word "unbowed" may be performed by a bowed Personality (Strength in Terror, Surety of Purpose). Only a printed "unbowed" requires it to be straightened.

- **Cards/primitives:** Strength in Terror (oracle-l5r-7538); Performer categories without "unbowed".
- **Date:** 2026-10-08
- **Source:** Mendon, during playtest (QoL batch).

### R-036 — A Spell may be equipped by a Shugenja that does not share its element; a Focus Effect's wielder limit applies to that Focus Effect only
Equip (Battle), and any other ordinary equip of a Spell, is not bound by matching element keywords: a Fire Shugenja may equip a Water Spell. A restriction printed inside a Focus Effect (The Swell of Strength: "As a Focus Effect: ...attach this card to one of your Water Shugenja, ignoring Gold cost") limits that Focus Effect's free attach only and does not affect the card's ordinary equip in any other phase or segment. Library of Rebirth's Reaction is likewise not element-bound.

- **Cards/primitives:** The Swell of Strength (oracle-l5r-8366), which no longer carries a whole-card `AttachRequiresKeyword`; `FocusEffectChoice.AttachWielderCandidates`; Library of Rebirth (oracle-l5r-4724).
- **Date:** 2026-10-09
- **Source:** Mendon, during playtest (issue #794).

### R-037 — Library of Rebirth pays only in the Combat Segment (as printed), not in the Action phase
"When paying for a Spell during the Combat Segment" means the combat part of a battle. Equipping a Spell in the Action phase is not helped by the Library's 4 Gold, bowed or not.

- **Cards/primitives:** Library of Rebirth (oracle-l5r-4724); `ReactivePaymentConditionMet` (`spell-in-combat`).
- **Date:** 2026-10-09
- **Source:** Mendon, during playtest (issue #794).

### R-038 — A less experienced version in play does not stop a more experienced one being recruited
An Experienced Personality may be bought for Gold (or brought in by any other recruit) while a lower-Experience version of the same title is in play; the two are independent cards. Overlaying is optional, never required. Only a copy of the same Experience Level is a duplicate for the Unique/Singular rule.

- **Cards/primitives:** Tsuruchi Tomaru - experienced (oracle-l5r-8894) over Tsuruchi Tomaru (oracle-l5r-8893); `ControlsCopyOf(..., experienceLevel)`.
- **Date:** 2026-10-09
- **Source:** Mendon, during playtest (issue #803).

### R-039 — Reaction windows both players can react in: announce, order, resolve
When both players hold a Reaction in an alternating Reaction window (Engage, entry, duel result, after-resolution, after-action, after-Battle-action), the turn player and then the other player announce every Reaction they intend to play, then say they are done. If the announced Reactions are not all the turn player's and there is more than one, the turn player chooses the order they resolve in; otherwise they resolve in the order announced. Each is then played by its owner (targets and Gold chosen at that time; one no longer legal fizzles) and the window closes after the last. A window only one player can react in is unchanged: Reactions are played one after another in the order played. A player who took Pass all battles is treated as holding no Reaction in the Engage window only; in every other window they are asked as usual (amended 2026-12-09, issue #1489).

- **Cards/primitives:** `PendingReactionOrder` (ReactionOrdering.cs); the bot orders its own Reactions first, then the other player's in the order announced.
- **Date:** 2026-10-09
- **Source:** Mendon's gameplay QoL list, items 3 and 4 (issue #803).

### R-040 — The seven Emperor Edition cards Oracle lists as banned are playable
Kalani's Landing, One Koku, Caught Unawares, Cross-Clan Wedding, The Duty of the Crab and Well-Tended Farm (which Oracle records as banned from Emperor Edition tournaments, December 2012 or September 2013) and The Governor's Estate (Legacy-only) are playable like any other Emperor Edition card once wired. The tournament ban is kept only as a data note on each card (`source_ban_notes` in `content/oracle/emperor-supplemental-catalogue.json`, and the inventory's blocker notes); the game does not display it, restrict deck building because of it, or treat it as a rule.

- **Cards/primitives:** content/oracle/emperor-supplemental-catalogue.json; the library carries no ban field.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #812).

### R-041 — Kalani's Landing: targeting a card in play and reducing its Gold Cost
Kalani's Landing's Reaction ("After an action is announced, target a card (in play): Give it -2 Gold Cost") targets a card in play with a non-zero Gold Cost. A card is in play when it is in a player's home (holdings, Personalities, Rings and other permanent-effect cards) and not explicitly out of play, or at a battlefield; a card with no printed Gold Cost has a Gold Cost of 0 and cannot be targeted. The Reaction can happen after any action; once it has been used, its window is not opened for that player again until the next turn. The target's current Gold Cost is reduced by 2 until the end of the turn.

- **Cards/primitives:** Kalani's Landing (oracle-l5r-4252); the Gold Cost modifier (`ApplyModifier` with "GoldCost", read by `CardGoldCost`), the announce window for either player's action (`Wave816AnnounceWatcher`) and `EngineHooks.PhaseBegins`; docs/decisions/2026-10-10-kalanis-landing.md.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #816).

### R-042 — The Governor's Estate creates a Holding instead of putting a face-down card into play
Where the Governor's Estate says to turn a card in your province face-down and put it into play bowed, read it as *creating* a card that is a Holding: the card in the province is removed from the game (shown in the removed-from-the-game pile only if it had been revealed before; a face-down card stays hidden) and a bowed Holding is created in the player's home. The Holding is the supplied "Imperial Estate" scan: Gold Cost 0, "Bow this card: Produce 2 Gold." The Reaction is used after the owner's Dynasty Phase begins, twice a turn, for 2 Gold each.

- **Cards/primitives:** The Governor's Estate (oracle-l5r-8106), the Imperial Estate (user-scan-imperial-estate); `Wave821GovernorCreate`, the `dynastyBeginReaction` window; docs/decisions/2026-10-10-six-ruled-cards.md.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-043 — Hida Kaiji is never assigned into an army that holds another Personality of his side
He cannot be assigned so that he joins a battlefield with other units on his side, and other units cannot be assigned into his army; the opposing army is never considered. Other units may still be moved there during the engage or battle action segment. The rule is a count of the units of his side at a battlefield (`SideUnitCount`).

- **Cards/primitives:** Hida Kaiji - exp (oracle-l5r-10831); `RestrictionKind.SoleUnit`, `SideUnitsAt` (ArmyRestrictions.cs).
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-044 — Chuda Kaito's +3GC while the effects of his Spell action resolve
Kaito's +3GC adds 3 to his Gold Cost while the effects of a Spell action he performed are resolving. A Spell or Reaction that checks a Shugenja's Gold Cost reads it: for Damning Ceremony he is considered to have a Gold Cost of 5.

- **Cards/primitives:** Chuda Kaito (oracle-l5r-10320), Damning Ceremony; `Wave821BeginKaito`, the +3 term of `CardGoldCost`.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-045 — The gift step: Ikoma Satoru and Naoharu's Gift use one mechanism
Showing a hand card to another player, who may put it in his hand, is one mechanism; only the outcome differs. Naoharu's Gift: Honor equal to the card's Focus Value, or discard it and draw cards. Ikoma Satoru: draw two cards, or discard it and Melee Attack with strength equal to its Focus Value targeting a Follower or a Personality without Followers in his home. (Sadahako's Artistry is wired on the same step: reading 9 of the decision, to be confirmed.)

- **Cards/primitives:** Ikoma Satoru (oracle-l5r-10291), Naoharu's Gift, Sadahako's Artistry (oracle-l5r-10186); `BeginGift`, `TransferGift` (GiftOffer.cs), `AttackTargetScope.EnemyHome`.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-046 — Isawa Ryuzo's pairs will not attack or defend in the same army, and stack
The two targeted Personalities (each with more Madness tokens than printed Personal Honor) are never assigned into one army. Ryuzo is not Unique, so there can be three pairs; a Personality can be a member of up to three pairs and so be unable to assign with three others, and a pair touches no other pair.

- **Cards/primitives:** Isawa Ryuzo (oracle-l5r-10476); `RestrictionKind.NoSameArmy`, `AddSameArmyPair`.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-047 — Home Reactions and Home Engage behave like Home Battle
A Reaction with Home, and an Engage action with Home, behave as Home does on a Battle action: its unit may be at home as well as at the current battlefield. They are taken at their own timing: the Reaction's trigger, or the Engage window.

- **Cards/primitives:** Isawa Tsumaro (oracle-l5r-10863); `Wave821Validate` (the Home flag on a Reaction), `HomeWaivesSourceLocation`.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-048 — Tsumaro's Illusion lends Home to the target's Spell actions only while it stands at that battlefield
While the Illusion is at the battlefield, the original Shugenja's Spell actions have Home. Destroyed, sent home or moved to a different battle, the Spells lose it; returned to the battlefield they regain it. When the battle resolves they lose it, so moving the Illusion to a new battlefield does not carry Home there.

- **Cards/primitives:** Isawa Tsumaro (oracle-l5r-10863), Tsumaro's Illusion (oracle-l5r-11346); `IllusionLink`, `Wave821GrantsHome`.
- **Date:** 2026-10-10
- **Source:** Mendon (issue #821).

### R-049 — Kokujin: when he wins his duel, his controller is asked whether to destroy a Personality to take control of the loser
Kokujin's Battle duel destroys the loser. When Kokujin wins, a question opens before the outcome applies: "Destroy a personality to take control of the loser?" It lists every Personality his controller controls (bowed or unbowed, at any location, Kokujin himself included). Choosing one destroys it and takes control of the loser, who joins Kokujin's army; declining destroys the loser. The question is the engine's own step, not a Reaction window: it cannot be negated or reacted to. It is presented as a list of the legal cards, each selectable by clicking the card on the table or the entry in the list, and hovering one highlights the other.

- **Cards/primitives:** Kokujin - inexperienced (oracle-l5r-10486); `w827KokujinChoice` pending decision (Wave827.cs), asked from `ResolveDuel` once per duel like Awed Witness's question.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #827).

### R-050 — P'an Ku may remain bowed whenever he would straighten, and the Personality he takes stays controlled until he does
"P'an Ku may remain bowed" makes every straightening of him, the Straighten Phase's or another card's effect, the controller's choice (straighten him or leave him bowed), unless that straightening may not be negated. The Personality he takes control of stays under his controller's control until P'an Ku straightens (or leaves play) or that Personality is destroyed, and its controller cannot give it the Order Seppuku action meanwhile.

- **Cards/primitives:** P'an Ku - exp (oracle-l5r-10497); `ControlReturn.RemainBowed` and `ControlReturn.NoSeppuku` (EmperorMechB.cs), the `declineStraighten` choice, `w827PanKuStraighten`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #827).

### R-051 — Zansho - exp bows his own attached Follower
Zansho's Battle action bows an unbowed Follower attached to Zansho himself, as its cost; the Ranged Attack's strength is that Follower's Force, plus 2 if the Attack targets Daigotsu Arakan.

- **Cards/primitives:** Zansho - exp (oracle-l5r-10505); `w827-zansho-ranged`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #827).

### R-052 — Chiyurei's Axe: Melee Attacks compare the lower of the target's current and printed Force, automatically
There is no choice. A Melee Attack Hida Chiyurei performs (printed on him, or from an attached Item, Spell or action that names him as performer) is compared against the lower of the target's current Force and its printed (base) Force.

- **Cards/primitives:** Chiyurei's Axe (oracle-l5r-10340); `AttackComparedValue` (Wave827AxeComparedValue).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #827).

### R-053 — Koan cards: the Spell limit, the bow cost and the Robes
A Shugenja may normally have any number of Spells attached; Koan's Jingasa limits him to as many as the number of attached cards with the Koan keyword. When he has more, his controller discards Spells down to that count. A Spell attached to him that requires him to bow is paid by the Jingasa: he does not bow to perform it. Koan's Robes add a Force bonus equal to the number of Koan cards in his unit, counting the Robes themselves and every other Koan-keyword card of the unit, and the first destruction each turn of any card in his unit by another player's card is negated: the Personality and everything attached, Spells, Followers and Items, created cards included, tokens not.

- **Cards/primitives:** Koan's Jingasa (oracle-l5r-10524), Koan's Robes (oracle-l5r-10525); `WatchScope.Unit`, `Wave827KoanExcess`, the P24 `SpellFocusParityWaives` cost waiver.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #827). Ningen's 'Treatise on the Nezumi' is not wired: allies are out of scope.

### R-054 — Cross-Clan Wedding is two separate resolvable effects
The Event's first effect: the Event's owner targets a Personality he controls and gives it to the opponent. Its second effect: if the opponent now controls that Personality, the opponent targets a Personality he controls that is not the one he just received and gives control of it to the Event's owner.

- **Cards/primitives:** Cross-Clan Wedding (oracle-l5r-1576); a P5 province-reveal Event, `w829WeddingGive` (Wave829.cs).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-055 — Caught Unawares: five primitives
Open: a "you control no Personalities" condition; one or two target Personalities; a straightening negation that lasts THIS TURN (not the "next straightening" of Bow Before My Will and Quagmire); a draw when it is not your turn. Battle: a target filter "an enemy card with no unbowed attachments" (the existing filter is "no attachments at all").

- **Cards/primitives:** Caught Unawares (oracle-l5r-1239); `LockStraightening` (the per-turn lock), a 1-to-2 slot, `Wave829TargetAllows`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-056 — Stone of Remembrance counts as zero cards, reacts to any action that destroys one of its controller's cards, and is torn in half
It counts as zero cards when counted toward the minimum deck size. It may react to any action that would destroy a card of its controller. When it is played, an animation shows it torn in half before it is removed from the game.

- **Cards/primitives:** Stone of Remembrance (oracle-l5r-7501); `DeckWorkshop.CountsTowardMinimumOf`, the `cardTorn` event, the client's `CardTear`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-057 — Shrine to the Heavens: each Shrine protects one Celestial per Celestial revealed, and the check is made only at the reveal
When a Celestial is revealed in a player's Province, the trait lets the player select a Celestial in play and stop it from being discarded. It is a trait, so it repeats: each Shrine a player has in play protects one Celestial for each Celestial revealed in a Province (three Shrines protect up to three). Celestials not so protected are discarded when another Celestial enters play. The check is made only when a Celestial is revealed, so a Shrine that is destroyed does not cause a Celestial to be discarded.

- **Cards/primitives:** Shrine to the Heavens (oracle-l5r-7229); the P6 `CelestialEntryRegistry` hooks `Wave829Shrine1..3`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-058 — Minor Blackmail: an untimed watch on performing and on assignment
The watch is not timed. It triggers when the chosen Personality is the performer of an action (an ability on his own card, a Spell, an Item, or named as the performer by another card); it does not trigger when he is a target. It also triggers when he is assigned to a battlefield, on either side.

- **Cards/primitives:** Minor Blackmail (oracle-l5r-5061); `BlackmailWatch`, fired from the after-action traits and the two assignment sites.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-059 — The Onyx Championship: the granted ability is a usual recruit action, from the discard pile
The ability the Event grants lets its controller perform a recruit action on an Oni from the discard pile, dead Oni included. It is an ordinary recruit action; the only difference is that the Personality comes from the discard pile.

- **Cards/primitives:** The Onyx Championship (oracle-l5r-8242); `w829-onyx-maho` (recruit cost through `GoldCostRule.TargetRecruit`, an Oni in any of the player's discard piles).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-060 — Benten's Blessing: a multi-pick over Personalities in or out of play, and the +1 PH persists and counts in a Proclaim
Create a multi-pick choice. "Out of play" Personalities include those in the discard pile (the dead included) and those revealed in Provinces, but not those in a deck or face down in a Province. As usual, cards are selected by clicking them or from a pick list, with highlighting both ways. The +1 PH persists as long as Benten's Blessing is in play; if the Personality is proclaimed, the player gains the +1 PH as well.

- **Cards/primitives:** Benten's Blessing (oracle-l5r-959); `w829BentenChoice` (Sleep's multi-select actions), `Wave829PersonalHonor`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-061 — Jizo's Mercy: the second Battle is the attacker's, and 4 Honor replace the Province's destruction
After the second Battle action is used, only an attacking player may play it. Instead of destroying the Province in the resolution, the player gains 4 Honor. Every other effect of the resolution still happens as normal (losers destroyed, Honor gained or lost, resolution effects, the attacker's bow); only the Province is not destroyed.

- **Cards/primitives:** Jizo's Mercy (oracle-l5r-10563); `JizoMark`, `Wave829JizoReplacesDestruction` (called from `ContinueResolveBattle`).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829).

### R-062 — The Duty of the Crab: recruit at a battlefield from a province or the discard pile
The Battle half is a recruit at a battlefield: its source is a province or the discard pile. Whether one action can offer both sources was to be checked; it can, with the Crab Clan Personality as the action's target. Nothing remains unwired.

- **Cards/primitives:** The Duty of the Crab (oracle-l5r-8036); `w829-duty-battle` (`BringProvincePersonalityIntoPlay` / `BringDeadPersonalityIntoPlay`), `w829-duty-focus` (a delay Focus Effect).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #829). Well-Tended Farm and One Koku needed no ruling.

### R-063 — Mastering the Elements loses what it copied when it leaves play; it may then copy a different Spell
Mastering the Elements' permanent copy lasts only while the card stays in play. If it is discarded, destroyed, or returned to a hand or deck it loses the copied keywords, trait and abilities; entering play again it may copy a different Spell (the copies do not accumulate). "Once per game" means once per time in play. (Supersedes the 2026-09-21 reading that the copy persisted and added to itself.)

- **Cards/primitives:** Mastering the Elements (oracle-l5r-4874); `CardInstance.CopiedSpellRules`, `SweepSpellCopies` (PermanentCopy.cs).
- **Date:** 2026-10-11
- **Source:** Mendon, answering the #833 audit's rules questions (issue #838).

### R-064 — Engage is a battlefield-specific reaction, for every card
An Engage is not a home action. A Personality, Follower or Item taking an Engage must itself be at the battlefield being engaged, and an Engage reaches only cards present at that battlefield. Exempt: a Home Engage, an Absent Engage, and an Engage Reaction whose text names another location it may be performed from (listed by ability id in `EngageRules.cs`: Isawa Tsumaro, Recovering What Was Lost, Shinjo Hayan, The Wave Persists, Rokku, Winter Sled, False Ring of the Void). A Strategy or Item played from a hand, and a Stronghold, Holding or Region, are not unit cards in play: their own text names the battlefield they act on. First applied to The Bestial Ones (#838), then to all cards (#840).

- **Cards/primitives:** every `after-engaging` / `after-engaging-at-own-battlefield` Reaction; `EngageSourceMustBeAtBattlefield` / `EngageTargetMustBeAtBattlefield` (EngageRules.cs). Changed for Khalimpeh-jiak, Iuchi Takaki, Shosuro Takazaki, The Yari of the Shabura, The Bestial Ones and the Engage fixtures; Takaki's and New Cavalry Tactics' targets.
- **Date:** 2026-10-11
- **Source:** Mendon, issues #838 and #840.

### R-065 — A Region is present at a battlefield when its province has one; that never gives its controller presence
Regions with Battle actions, or Reactions that respond to Battle actions, may only be used while the Region is present at the battlefield. A Region is present when the province it is attached to has a battlefield created for it. A Region's presence does not satisfy the presence requirement of its controller: only a Personality can. Fallow Lands (own province under attack, its controller the Defender with presence there) is confirmed as implemented.

- **Cards/primitives:** Fallow Lands (oracle-l5r-9865); `fallow-lands-reaction`.
- **Date:** 2026-10-11
- **Source:** Mendon, answering the #833 audit's rules questions (issue #838).

### R-066 — Soul's Sacrifice gives Shadowlands and Undead to the performing Samurai; Rata's corpse line is flavor text
"Permanently give your Samurai Shadowlands and Undead" means the performer. Rata's "sacrifices his victim's corpse" is flavor text with no rules effect: only "Draw a card" is wired.

- **Cards/primitives:** Soul's Sacrifice (oracle-l5r-7385), Rata (oracle-l5r-6165).
- **Date:** 2026-10-11
- **Source:** Mendon, answering the #833 audit's rules questions (issue #838).

### R-067 — The Egg of P'an Ku: the Egg's controller controls the copy, and the copied Personality is held back whoever's it is
The player who controls the Egg of P'an Ku controls the copy. The copy enters play in the Egg's controller's home and may perform its printed abilities, attack, be assigned, and so on. The target that was copied (the second target) is subject to the bowing, attacking and defending constraints regardless of who it belongs to. Costs and restrictions such as Unique are ignored. A copied Personality with the Sensei trait still discards the controller's other Sensei Personalities: that is an effect of entering play, not an entrance restriction.

- **Cards/primitives:** The Egg of P'an Ku - exp (oracle-l5r-10522); `w835-egg`, `CreatedCardSpec.CopyOfTarget` with `CreatedRemoval.NextTurnBegins`, a straighten hold (`StraightenPhaseEnds`, as Aramasu's Legacy), `RestrictionUntil.OwnersNextTurnBegins`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-068 — Blood of Isawa's Tribe: two choices, a confirmation for the same keyword, no Reaction window and no pass
The Spell first queries the element keywords on the Shugenja it attached to and the player chooses one of them. The player then chooses which of the five elements replaces it. Choosing the same element asks whether they are sure they want to replace the keyword with the same keyword; they may cancel and go back to the second choice. The selection opens no Reaction window and offers no "pass reaction": the player always travels through the confirm path, even if replacing a keyword with itself changes nothing.

- **Cards/primitives:** Blood of Isawa's Tribe (oracle-l5r-10347); `w835-blood` (a mandatory entry trait), `w835Blood` (the pending decision), `ReplaceElementKeyword`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-069 — A Cleansing Breath: "He centers himself." is flavor text
The sentence has no rules effect and is ignored. The rest of the card is as printed: other players' cards' effects that prevent him assigning, moving, or performing actions are negated, and a Kensai's unit straightens.

- **Cards/primitives:** A Cleansing Breath (oracle-l5r-10358); `w835-cleansing-breath` (a Prevention immunity for the turn, which also frees a stored "may not attack/defend" another player's action made).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-070 — Duty Over All Things: the Yojimbo is discarded (not dead), enters at the battlefield, and an enemy Personality must be there
The performer must be discarded (in the discard pile, not dead). The performer enters play at the battlefield where Duty Over All Things is played, and the card may not be played unless an opposing (enemy) Personality is present at the battle when it is played.

- **Cards/primitives:** Duty Over All Things (oracle-l5r-10370); `w835-duty-discount` / `w835-duty-full` (the printed "paying 3 less Gold if you control a Courtier or Shugenja" as two prices of one action), `BringDeadPersonalityIntoPlay`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-071 — Imperial Deployment: assigning only, and a mandatory straightening when an attack is declared
It negates only the effects that block the Personality from assigning; he may still be barred from moving (assigning is not moving). It also carries a mandatory trigger that straightens his unit if an attack is declared in the turn it is played. That straightening can be stopped only by an effect that prevents the next straightening or says the Personality will not straighten.

- **Cards/primitives:** Imperial Deployment (oracle-l5r-10378); `ImmunityKind.AssignPrevention` (movement locks of kind Assign and a stored NoAttack/NoDefend), `DeploymentWatch` fired by the attack declaration.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-072 — Too Close to Home bars movement, not assignment; The Perfect Moment does not touch Imperial Deployment's target
Too Close to Home does not bar assignment to battlefields. It bars movement between battlefields, from a player's home to a battle, and from a battle to a player's home. It does not affect Imperial Deployment's negation. The Perfect Moment restricts only the Personalities of the player who played it, so it is not "another player's cards' effect" on the target of Imperial Deployment.

- **Cards/primitives:** Too Close to Home (the global movement lock `P4GlobalMovementLock`: Home and ToBattlefield kinds only), The Perfect Moment (`PerfectMomentLocks`: its own player's Personalities only). The existing behaviour already followed this reading; Wave835Tests proves it.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-073 — Merchant Patronage: a Reaction in the Honor-change window
After a player performs an action of a Holding that causes an Honor gain or loss, Merchant Patronage may be played to redirect the gain or loss to another player. If the player who played it controls one or more Courtiers, they may bow one to increase the gain or loss by 1 in addition to the redirect. The window may sit anywhere in the existing flow as long as it occurs before the gain or loss is realized.

- **Cards/primitives:** Merchant Patronage (oracle-l5r-10720); `w835-patronage` / `w835-patronage-bow` in the existing before-Honor-change window (`HonorChangeReactions.Trigger`, EmperorRulingR4Honor.cs), `PatronageMark` applied by an `EngineHooks.HonorChange` registrant.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-074 — Pierce the Tapestry: the name is Tapestry, up to seven copies, a per-battle count and an additional action
Oracle of the Void misspells the card "Pierce the Tapestery". Spell it correctly locally and add a note reconciling it with Oracle's spelling. A deck may hold up to seven copies. A counter of the Pierce the Tapestry played at a battlefield is kept so the destruction applies. Its additional actions may be negated by cards that negate additional actions.

- **Cards/primitives:** Pierce the Tapestry (oracle-l5r-10388); `w835-pierce`, `DeckCopyLimit` 7, `AddPeriodCount` (Period.Battle, per player), `GrantAdditionalAction` scoped to the ability; `content/oracle/name-aliases.json` maps Oracle's spelling to this card.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-075 — The Heavens' Blessing: each card an own Strategy draws costs 2 Gold on its own
It looks only at card draw arising from the effects of the player's own Strategy during an Action Phase and adds a 2 Gold cost to it. Draws by other cards (Traveling Peddler) are not affected. The Courtesy of the Crane costs 2 Gold to draw each card it grants to the player who plays it. Each card is its own instance, so several cards are several payments, each satisfied individually: a Gold source that produces 4 cannot be split to pay two costs.

- **Cards/primitives:** The Heavens' Blessing (oracle-l5r-10558); `w835-heavens-draw`, `w835-heavens-honor` (P14 no-gain modifier, Action Phases, this turn), the `w835HeavensPay` window and `w835-heavens-pay` (a player ability).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-076 — Unbearable Weight: a card drawn into a hand is controlled by the player who holds it
A Strategy that goes into a player's hand is controlled by them and may be played as though they owned it; when it leaves play and is discarded it goes to its owner's discard pile as usual. Discarding the top card of a Fate deck reuses the existing top-card discard (`DiscardTopOfFateDeck`) rather than a new primitive.

- **Cards/primitives:** Unbearable Weight (oracle-l5r-10550); `w835-unbearable` (a Fate-deck slot and an optional target), `WeightReturn`, `OriginalOwnerId`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-077 — Warded Premises negates only the bonuses actions give
Permanent bonuses, bonuses from attachments, and bonuses from tokens are not negated. Only bonuses from actions are negated. Bonuses from cards or tokens attached by actions are not negated.

- **Cards/primitives:** Warded Premises (oracle-l5r-10404); `w835-warded-negate` (a before-resolution trait removing positive, non-permanent Force Modifiers of action abilities from cards at its battlefield), `w835-warded-play`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-078 — Revelations: the owner shows, the other player discards, the owner arranges, the Province refills face up
Revelations shows the top five cards of the owner's Dynasty deck. After a discard of the opponent's choice, the owner decides the order of the remaining four, and then the Event's final step replaces its empty Province face up. A viewing pane lets the opponent select the card to discard; the owner then reorders the rest.

- **Cards/primitives:** Revelations (oracle-l5r-10262); a P5 reveal Event, `w835-revelations-shown` (the shown-choice panel), `w835-revelations-order` (the look panel), `FaceUpRefill`.
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

### R-079 — The Empire's Foe Exposed: a duel opened while the Events Phase resolves
The Event opens a duel during the event resolution stage of the Events Phase. It does not resolve if both players do not have a Unique Personality in play; it is discarded without effect. A player with exactly one Unique Personality is not asked. If both have exactly one, they are placed into the duel at once. Otherwise each player who has a choice gets a selection panel listing only the Unique Personalities in play they control, selectable by clicking a card or from the list, with the matching cards highlighted.

- **Cards/primitives:** The Empire's Foe Exposed (oracle-l5r-10423); `w835-foe` (an Event), `w835Foe` (the selection), `w835-foe-duel` (`IssueChallenge`; the loser is destroyed).
- **Date:** 2026-10-11
- **Source:** Mendon, card wiring list (issue #835).

## Bowing and performers

### R-080 — A bowed Personality may use the abilities of his unbowed attachments
"Abilities on a bowed card can not be used" refers to the card carrying the ability. An Item or Spell's ability is blocked only when that attachment is bowed; the host Personality, who performs it, may be bowed (unless the text says "unbowed", R-035). "Even if this card is bowed" lets a bowed attachment use the ability.

- **Cards/primitives:** every Item and Spell action; Nightingale Blade (oracle-l5r-5556) with a bowed Bayushi Utoro (oracle-l5r-10249) is the case that raised it; Celestial Sword of the Crab - exp, Fubatsu Plate, Mantle of the Jade Champion - exp2 and Strength of the Tsunami print the attachment-bowed permission. The engine behaved this way in the Utoro case; no change.
- **Date:** 2026-10-12
- **Source:** Mendon, from the Comprehensive Rules clarification (Bowed and unbowed, 2013-06-05) — [decision](../decisions/2026-10-12-bowed-host-attachment-abilities.md); text in [COMPREHENSIVE_RULES.md](COMPREHENSIVE_RULES.md).

### R-081 — Battlefield adjacency: battlefields sharing a province form a line between the flanking provinces
Battlefields at adjacent provinces are adjacent (destroyed provinces slide together; "left" and "right" follow the Defender's province line). A battlefield with no province is adjacent to nothing. When several battlefields are associated with one province (Two Fronts and the like) they are arranged in a line between the flanking provinces: the leftmost is adjacent to the province on the left, the rightmost to the province on the right, and each is adjacent to its neighbour(s) within that province, so siblings are adjacent to each other and a flanking province touches only the nearer end of the line. Order within a province: the province's primary battlefield is leftmost, and additional battlefields follow in creation order (the last created is rightmost).

- **Cards/primitives:** Sea Troll Predator (oracle-l5r-6522), Moto Gunso (oracle-l5r-5320), `personality-at-adjacent-battlefield`, every "adjacent unresolved battlefield" move; `AdjacentBattlefields` (EmperorRulingR1.cs); supersedes the "every battlefield of each neighbouring province" reading of [R1 and the predator pass](../decisions/2026-09-19-hotako-yoshitada-predator-liuxeung.md).
- **Date:** 2026-10-13
- **Source:** Mendon, validation report EE-Areas-of-the-game-047 — [decision](../decisions/2026-10-13-validation-report-reading.md); Comprehensive Rules, Battlefields (text in [COMPREHENSIVE_RULES.md](COMPREHENSIVE_RULES.md)). Issue #920.

### R-082 — A face-up dishonorable Personality stays dishonorable outside play and on re-entry
A Personality who is dishonorable and face up keeps the Dishonorable status when he leaves play (the dead pile, a discard pile, removed from the game, a face-up province) and when he enters play again, unless an effect rehonors him. A hand or a deck is hidden and a face-down card has no public status, so a Personality sent there loses it. Dishonorable death's Honor loss, "dishonorably dead" checks (`IsDishonorablyDead`, Ivory Political) and Seppuku read the same flag and are unchanged. Supersedes the At Any Cost line of the 2026-09-20 gold-payment rulings (he used to return honorable).

- **Cards/primitives:** `MatchEngine.ResetCardState` / `KeepsDishonorOutsidePlay`; At Any Cost (oracle-l5r-639), Akodo Kobi, Essence of Undeath, I Give You My Name, Shinjo's Guidance and other dead-pile recruits; Your Clan Needs You!; Step Through the Void; Sensei discarded from play.
- **Date:** 2026-10-13
- **Source:** Mendon, validation report EE-STATE-008 (item 13) — [decision](../decisions/2026-10-13-validation-report-reading.md); supersedes [2026-09-20](../decisions/2026-09-20-gold-payment-rulings.md).

### R-083 — Stronghold Honor-loss immunity does not prevent a dishonorable death's Honor loss
"You do not lose Honor from ... cards you own" (Foothold of the Mad, Keep of the Dead, Steel Soul Dojo, The Plain of Glass, The Castle of Order, The Otoro Estate, The Shadow's Lair, The False Path) does not prevent the Honor loss from the death of a dishonorable Personality. That loss is a rulebook effect and comes from the rulebook, not from the dying Personality or any card (Comprehensive Rules, "From"; the Honor loss after a dishonorable death). The Forgotten Temple already treats it this way (reduced to 1, not negated).

- **Cards/primitives:** the eight strongholds above; `MatchEngine.GainHonorCore` (the immunity check is skipped while `_rulebookHonorChange`); `HonorLossImmunity`, `FootholdNegatesLoss`, `HonorLossNegatedByKeyword`.
- **Date:** 2026-10-13
- **Source:** Mendon, validation work follow-up — [decision](../decisions/2026-10-13-validation-report-reading.md); the official rulings on Fields of the Dead, The Fingers of Bone and The Shadowed Dojo in [COMPREHENSIVE_RULES.md](COMPREHENSIVE_RULES.md) ("Does not prevent honor loss from death of dishonored Personalities").

### R-084 — Great Sacrifice compares the enemy unit's total Force
Great Sacrifice's target is an enemy unit whose total Force (the Personality and all his Followers, bowed or not) is equal to or lower than the performer's Force, plus Personal Honor, plus one if he is defending. It is the same unit total Fortitude uses, not the unit's current battle contribution. Supersedes item 11 of the [2026-09-21 second-city pass](../decisions/2026-09-21-second-city-pass.md) for the unit total.

- **Cards/primitives:** Great Sacrifice (oracle-l5r-2900); `enemy-unit-within-performer-sacrifice`, `UnitTotalForce`, `SacrificeReach`.
- **Date:** 2026-10-13
- **Source:** Mendon, following the validation report — [decision](../decisions/2026-10-13-spell-static-subject.md). Issue #936.

### R-085 — A Spell's static effect follows its printed subject
A Spell attached to a Personality who is not currently a Shugenja provides no actions (#928) and, when its printed static text names the Shugenja host as the subject ("This Shugenja has +3F", "While this Shugenja is Water, he ...", his destruction or bowing), no static effect either. When the text says "This Personality" the effect works on any host. The Spell stays attached and the effect returns when the host is a Shugenja again, by printing or a granted keyword. A static whose subject is not the host is unchanged and listed for a later ruling (Incite the Phantoms, Channel the Moon, Erosion, Drawing on the Mountain, The Tapestry Perceived, Conflagration, the unit and battle-order sentences of Thunder's Stamina, Hitomi's Devotion and Warded Paths).

- **Cards/primitives:** the 26 Spells in `ShugenjaSubjectStaticSpells` (CardCopy.cs); Scouring Flood, Tempest of Flame and The Thunderer's Protection are "This Personality" and unchanged; full audit table in the [decision](../decisions/2026-10-13-spell-static-subject.md).
- **Date:** 2026-10-13
- **Source:** Mendon, following the validation report. Issue #936.

### R-087 — Fallow Lands reacts to an Attack that targets its province
Fallow Lands' Reaction ("after a Melee or Ranged Attack is targeted: -2 strength") applies to an Attack that targets the province as well as to one that targets a card. An Attack on a province opens the Attack reaction window when Fallow Lands can react (its controller the Defender with presence at the attacked province); the other Attack reactions are covered by R-088. Without any reactor such an Attack opens no window.

- **Cards/primitives:** Fallow Lands (oracle-l5r-9865); `fallow-lands-reaction`; `ResolveOrDeferAttack`, `ProvinceAttackReactionAvailableTo`.
- **Date:** 2026-10-27
- **Source:** Mendon, issue #1124.

### R-088 — Attack reactions: a province is a target, and presence at the attacked battlefield is required (generalised by R-089; the presence part is narrowed by R-092)
An Attack on a province is targeted (as is any card the Attack affects), so every "after an Attack is targeted" Reaction triggers on it. Unless its text lets it be used from another location, a Reaction to an Attack, whether it targets a province or a card, needs presence at the battlefield of the Attack: an in-play card must be at that battlefield (a Follower, Item or Spell through its wielder) and a Strategy played from a hand needs its player to have a Personality there. Isawa Kaname, Moshi Umiko and Kaiu Fumiko must stand at the battlefield. Archery Range may react from home. A Reaction that needs a card to be targeted (A Close Call, Akodo Kakihara, Flesh Cutter Arrows) cannot react to an Attack that targets no card. An Attack that names neither a card nor a province cannot be reacted to.

- **Cards/primitives:** `before-attack-resolves` Reactions (Khol Regulars, Archery Range, Isawa Kaname, Moshi Umiko, Kaiu Fumiko, Strong Defenses, Trusting Instinct, Precision, Sniping, Unholy Strike, Steal the Candle's Flame, Fallow Lands); `AttackReactionOffered`. The `training-attack-boost` / `training-attack-negate` fixture has no location rule.
- **Date:** 2026-10-27
- **Source:** Mendon, issues #1129 and #1131 (2026-10-27: the presence rule applies to Attacks on a card too; Archery Range acts from home; a Strategy needs no one at the battlefield only if its text says so).

### R-089 — A single copy of a Reaction is taken once per trigger; identical copies each react
Core rules (Abilities, 31 Jan 2013): a single copy of a Reaction (one source) may not be taken more than once to the same trigger, even if an effect lets it be used more than once per turn. The rule is per source: two identical cards are two sources and each may react once to the same trigger (two Chrysanthemum Blossoms on one Personality, several Stormless Furies, issues #898 and #900). The engine records the Reaction each source takes in the open reaction window and refuses a second use of that source to that window; a window opened later is a new trigger, and so is any new action. A Reaction whose own text allows several uses a turn (Mochitoko, Matsu Rika, The Governor's Estate) is outside the rule: it answers the effect that gives a once-per-turn Reaction another use.

- **Cards/primitives:** `MatchState.ReactionsTakenThisTrigger`, `ReactionTriggerKey`, `NoteReactionTaken`; applies to every Reaction limited to one use a turn; in practice it bites when an effect gives a use back (Itoku-style).
- **Date:** 2026-10-27
- **Source:** Mendon, issue #1131 (reading of Comprehensive Rules, Abilities: "single copy ... from a single given source").

### R-090 — A Reaction taken in a battle follows the Rules of Presence and Location (reversed by R-092)
A Reaction taken during a battle is an Interrupt action, so it follows the Rule of Presence and the Rule of Location (Comprehensive Rules, Combat Segment); this overrides the sentence "Reactions are not subject to rules of Presence and Location". A Reaction taken outside a battle has no presence rule. In a battle:
- The player needs a unit at the current battlefield. Absent Reactions and those that move a unit to the battle are exempt (the CR exception).
- A Reaction printed on a Personality needs that Personality at the battlefield, and one on an attachment needs its wielder there, unless the ability may be used away or from home (Home). Engage Reactions are the same. The ones already listed in `EngageSourceElsewhere` (Rokku, Hayan, the Sled), Tsukimi's, Rokku's and The Wave Persists' moves of their own unit to the battlefield, and Mitsuo (who reacts to being moved away) are exempt from the location half.
- A Holding never gives presence and a Strategy played from a hand is not in a unit: each needs the player to have presence by another unit. A Region is present only at a battle on its own province, and its controller needs a Personality there too; a Personality is what gives a Region presence, never the reverse.
- A player does not lose presence by the destruction of a Personality until the action (or battle resolution) that destroyed their last unit is fully resolved, including closing the Reaction window that destruction opens. So a Reaction to a Personality's destruction (Crippled Sensei, Feign Death, Hero's Memorial) can always be played. The Empress' Address does not need its performing Personality at a battlefield.
Fallow Lands already worked this way; the older notes that it acts on its own are withdrawn.

- **Cards/primitives:** `BattleReactionPresenceRefusal`, `PresenceHeldUntilWindowCloses` (CardAbilities.cs); applies to every `Reaction` timing ability, in `ValidateAbility` and in reaction-window availability (`AnyInPlayReactionAvailable`, `OutOfPlayReactions`). `training-*` fixtures and Archery Range are exempt.
- **Date:** 2026-10-27
- **Source:** Mendon, issue #1133 (extends R-088; supersedes the Fallow Lands notes in R-065 and R-087). Open: Quagmire's own text names an adjacent province but a Region is now present only at its own battle province.

### R-099 — Meeting the Keepers answers a Ring's printed action, not the Ring entering play
"Meeting the Keepers should not be able to react to a Ring entering play. Only the use of its ability that is printed on it." "After the resolution of an action from one of your Rings" counts only the Ring's own printed actions (Ring of the Void's draw, Ring of Air's straighten, a False Ring's action...); putting the Ring into play from your hand is not one of them.

- **Cards/primitives:** Meeting the Keepers (oracle-l5r-5018, `keepers-search`); `RingActionResolved`.
- **Date:** 2026-11-19
- **Source:** Mendon, issue #1290.

## Printings and card text

### R-086 — Ring of Fire reads as the Promotional–Emperor text on the Emperor Edition scan
Oracle of the Void's current text for Ring of Fire is the Twenty Festivals reading, which does not match the Emperor Edition scan. The card uses printing 18's text ("After the resolution of a battle at a province, if you destroyed one or more provinces or enemy cards in that resolution: You may put this card into play from your hand. Battle: Bow this card or discard it from your hand, destroy your performing Personality, and target an enemy Personality with equal or lower Chi: Destroy him.") with printing 1's scan, everywhere.

- **Cards/primitives:** Ring of Fire (oracle-l5r-6335); `ring-of-fire-recruit`, `ring-of-fire-destroy`; `content/oracle/printing-readings.json`, `tools/content/apply_printing_readings.py`.
- **Date:** 2026-10-18
- **Source:** Mendon — [decision](../decisions/2026-10-18-tutorial-lion-crane-rulings.md). Issue #935.

### R-092 — A Reaction needs presence only if its text says so; an Interrupt is a Reaction that does
A Reaction may be taken from anywhere unless its own text requires the card to be at the battlefield (Utaku Ryoko, Khol Regulars). An Interrupt is a Reaction taken in the window its text names, and the Comprehensive Rules' tie between Interrupts and presence counts as text on the card. Engage abilities are Reactions taken at engagement (R-064 unchanged).

- **Cards/primitives:** `BattleReactionPresenceRefusal`, `PrintedInterrupt` (CardAbilities.cs); Unholy Strike and Steal the Candle's Flame (Interrupts) still need presence; Kaname, Umiko, Fumiko, Tamoko and Strategy Reactions no longer do. Reverses R-090 and narrows R-088.
- **Date:** 2026-10-31
- **Source:** Mendon, issue #1152 — [decision](../decisions/2026-10-31-reactions-not-tied-to-presence.md).

### R-093 — Ring of the Void reads as the Emperor Edition scan, not the Twenty Festivals text
Oracle of the Void's current text for Ring of the Void is the Twenty Festivals reading ("Limited: Play if you have two or fewer Rings in play. Discard your hand."), which does not match the Emperor Edition scan or the Comprehensive Rules. The card uses the scan's text everywhere: "After you resolve your fourth or later non-Kiho action from Strategies in one phase: You may put this card into play from your hand. Open: Bow this card or discard it from your hand: If any player has more cards in his hand than you do, or if this card is in play, draw a card." Nothing discards a hand. Like the other Rings, the recruit is a granted Additional Battle Action for the next battle (or the battle in progress), not a mid-resolution interrupt; the count restarts each phase.

- **Cards/primitives:** Ring of the Void (oracle-l5r-6338); `ring-of-void-recruit` (granted from `CompleteAbilityResolution` through `StrategyActionsThisPhase`), `ring-of-void-draw`; `content/published/ring-wave-1.json`.
- **Date:** 2026-11-02
- **Source:** Mendon, issue #1157.

### R-094 — Rings of Air, Water and Earth read as the Emperor Edition scans
The engine had wired Air and Water from the Twenty Festivals reprint and left Earth without one of its conditions. Each now reads as its scan. **Air:** "After you resolve your third or later Spell or Kiho action in one turn from cards with different titles: You may put this card into play from your hand. Battle/Open: Bow this card or discard it from your hand, and choose your performing Personality: Straighten his unit." Spell actions are actions of Spell cards; Kiho is a keyword and any card carrying it produces Kiho actions. **Water:** "After you resolve your fourth or later Battle action in one battle from cards with different titles: You may put this card into play from your hand. Battle: Bow this card or discard it from your hand, and choose your performing Personality: Move him home or to a battlefield with one or more enemy units. If he moved, straighten his unit." **Earth:** the recruit also needs that none of the winner's Personalities were destroyed during the battle. READING TO CONFIRM: "from cards with different titles" is read as counting each card title once (a second action from a title already counted is not another action of a different title); the recruit is granted by the action that brings the count to the printed number. Water's move to the current battlefield is an Absent Battle action (the Exception to the Rules of Presence and Location), any other battlefield needs the performer at the current battlefield, like Back to the Front.

- **Cards/primitives:** Ring of Air, Ring of Water, Ring of Earth (oracle-l5r-6333, -6339, -6334); `NoteRingActionCounts`, `ring-of-air-straighten`, `ring-of-water-move-home`, `ring-of-water-move-battlefield`, `MoveSpec.EnemyBattlefield`, `PersonalityDestroyedThisBattle`; `content/published/ring-wave-1.json`.
- **Date:** 2026-11-03
- **Source:** Mendon, this task's request (issue #1160).

### R-095 — Two-Fold Virtue creates its Personality at the targeted Paragon's battlefield
"Two fold virtue should create the personality at the battlefield where the targeted paragon is located." As a Battle action its target is at the current battlefield, so the Personality joins that battle.

- **Cards/primitives:** Two-Fold Virtue (oracle-l5r-9939); `p5-two-fold-virtue`, `CreateTwoFoldVirtue` → `CreatePersonality(battlefield)`.
- **Date:** 2026-11-13
- **Source:** Mendon, issue #1224 — [decision](../decisions/2026-11-13-two-fold-virtue-at-paragon.md).

### R-096 — Every recruit offers Clan discount and allegiance; Proclaim in any phase on your own turn
"Recruit should always behave the same unless otherwise specified." Every ability that recruits a Personality offers Clan discount, Clan allegiance, both or neither. Proclaim follows its text in any phase: a Personality in your province, of your Clan, without Clan discount, on your own turn, once per turn; taking it spends that turn's Proclaim.

- **Cards/primitives:** Your Clan Needs You!, Shinden Shorai, Requesting Reinforcements, Masaya, Rise of the Dark Naga, the dead-pile recruits; `RecruitOffersClanModes`, `QuotePurchase` (`ProclaimEligible`), `ProclaimAllowed`.
- **Date:** 2026-11-13
- **Source:** Mendon, issue #1232 — [decision](../decisions/2026-11-13-recruit-clan-options-and-proclaim.md).

### R-100 — Battle resolution rehonors only in place of an Honor gain from destroying opposing cards
When battle resolution would give a player Honor for destroying opposing cards, and that player's army holds dishonorable Personalities, the Honor gain is negated and all of them are rehonored instead (core rules, Honorable and dishonorable). With no such gain there is nothing to replace and nobody is rehonored: a winner who destroys only an undefended province, or whose gain is withheld, stays dishonorable. Plains of the Maiden's gain counts: with no defending cards, destroying the province with an attacking Battle Maiden gains Honor, so that gain is the one replaced. In a tie both armies' dishonorable Personalities are rehonored before destruction, as before.

- **Cards/primitives:** Plains of the Maiden (oracle-l5r-5982); `GainResolutionHonor`, `RehonorWinners`, `AttackerDestructionBonus` (MatchEngine.cs). The Earth Flows' bonus follows only an Honor gain actually made.
- **Date:** 2026-11-24
- **Source:** Mendon, issue #1325: "when the battle resolution generates an honor gain (from destroying an opposing card) negate the honor gain and, instead, rehonor all dishonored personalities in the army belonging to the player who would have gained honor (in a tie, dishonored personalities on both side are rehonored)."

### R-101 — Dying does not refresh a used ability
A card's printed ability is used once per turn, and death does not reset that. A Personality brought back from the dead pile, or a Strategy played from a discard pile, has still used its ability that turn. A Strategy must go back to the hand, and a Personality back to a province, before its printed ability can be used again the same turn. This matches the core rules' Tracking rule: a card forgets whether an ability was used only when it enters a deck or a hand, or is otherwise face down and out of play.

- **Cards/primitives:** Daigotsu Yutaka (oracle-l5r-10086), every card that returns itself from the dead or a discard pile; `ForgetAbilityUses` in `ResetCardState` (MatchEngine.cs) keeps the stamps of a card's own printed abilities in a face-up pile or in play, and a hand, a deck, a province or a face-down card forgets them.
- **Date:** 2026-11-29
- **Source:** Mendon, issue #1366: "death does not reset a card's single use per turn restriction. This is true for Strategy cards. They must be returned to the hand before they can be played again in the same turn. A personality would have to be returned to a province to be able to use their printed ability more than once per turn."

### R-102 — Home and "even if [this card] is home" waive location, never presence
A **Home** ability, and a Battle ability that may be used "even if [this card] is home" or "even if [this card] is not at the current battlefield", may be taken while its card is away from the battle, but its player still needs a unit at the current battlefield. This follows the Comprehensive Rules' Rules of Presence and Location: a Home ability ignores "the second part of the Rule of Location, but not necessarily the first part, nor the Rule of Presence", and those "even if" phrases "ignore only the second part of the Rule of Location". Only an **Absent** action, one printed "even if you control no units at the current battlefield", or a Battle action whose costs or effects move, create or bring into play the player's own units at the current battlefield is free of the Rule of Presence. So Yasuki Makoto needs presence, while Kitsu Miro (creates a Personality there), Lao-she (moves himself there if opposed) and Yasuki Palaces (no units needed) do not.

- **Cards/primitives:** Yasuki Makoto, Moto Isul, Shinjo Junpei, Asahina Munefusa, Incite the Phantoms and Sudden Guardian now carry `Home` or `SourceUnitMayBeAway` instead of `Absent` (CardAbilities.cs); the presence check is the `reinforcesFromElsewhere` rule in `ValidateAbility`. Test: `home-presence`.
- **Date:** 2026-11-30
- **Source:** Mendon, issue #1382: "Makoto's ability doesn't exempt her from requiring presence, so she should not be able to act without presence. However, if the home action moves a personality to a battlefield where they'll be opposed, then it may be taken without explicitly being exempted from presence requirements."
### R-103 — A dishonorable Personality's action gain rehonors him instead
Before a player gains Honor from an action that targeted, came from, or was performed by one or more of his dishonorable Personalities, those Personalities are rehonored instead and the Honor is not gained, unless rehonoring them is one of the action's own effects. This is the Comprehensive Rules' substitution (Honor, rehonoring), applied to every Honor gain an action makes: its named performer, its source Personality (or the wielder of an attachment), its targets, and a duel's challenger and challenged Personality. A performer destroyed as a cost is out of play and is not rehonored; the Honor is gained (Kitsu Fukui). This reverses the part of issue #349 that kept a dishonorable Fukui Ancestor from being rehonored. The rule's "targeted" half applies too (issue #1386): a gain from an action that targeted the gaining player's own dishonorable Personality rehonors him instead. When a player's performer and target are in common, either or both, if dishonorable, are rehonored and the gain does not occur. Doji Yoshitada choosing the other player to gain 2 Honor rehonors that player's dishonorable target instead, so the bots never choose it; The Aerie's dishonorable target who wins the duel is rehonored instead of his controller's 1 Honor. An action whose own effect rehonors its target (A Gentle Word, Kitsune Den) keeps its gain for that target. Only the gaining player's own Personalities count, and only those already dishonorable when the action was announced. If the rehonoring fails, the Honor is still not gained. Example: Doji Yoshitada, dishonorable, wins The Aerie's duel; he is rehonored and the Crane player gains no Honor.

- **Cards/primitives:** `RehonorReplacesGain` and `ActionHonorSubjects` (ActionRehonor.cs), called first in `GainHonorCore`; `DishonoredDuringAction` notes a Personality the action itself dishonored. Test: `action-rehonor` (The Aerie both ways, Pure Intent, Sheathing the Sword, Kitsu Akai, A Gentle Word, a performer and target in common), `alternative-costs` (Kitsu Fukui), `multi-target` (Doji Yoshitada), AI `yoshitada-choice`.
- **Date:** 2026-11-30
- **Source:** Mendon, issue #1384: "Doji Yoshitada just won the Aerie duel while dishonored. The crane player gained 1 honor instead of Yoshitada being rehonored ... Yoshitada should have been rehonored instead."

### R-104 — "A card without attachments" includes attached Followers, Items and Spells
"A card without attachments" (and "an enemy card without attachments") is any card of a unit that has no attachments: a Personality without attachments, or an attached Follower, Item or Spell, since an attachment never carries attachments of its own. A Personality with attachments is not one. This replaces the reading recorded for Reckless Rush in `docs/decisions/2026-09-19-delayed-move-home-and-wave.md`, which kept Items and Spells out. A card whose own text names the kinds it may target, such as Tactical Sacrifice ("a Follower, or Personality without attachments"), keeps them. A Force comparison on such a target (Rage of the Spirits, Headbutt, Wyrmbone, the Berserker "lower Force" ability) uses the attachment's own Force as the engine reads it.

- **Cards/primitives:** `IsUnitCardWithoutAttachments` (EmperorFollowups.cs), now used by Pillar Tattoo, Elite Sentry, Thunderous Legion, Rage of the Spirits, Headbutt, Kaiu House Guard, Wyrmbone, Toritaka Chokichi, Kuni Renyu, Ikoma Tsukasa, Fires of Turmoil and the Berserker `enemy-card-force-lt-performer-without-attachments` target. The shared `enemy-card-without-attachments` target already read it this way. Tests: `bare-card-targets` (Pillar Tattoo, Elite Sentry, Fires of Turmoil, a source scan for the narrower reading), `emperor-p4/PillarTattooBoost`.
- **Date:** 2026-12-02
- **Source:** Mendon, issue #1426: "Pillar Tattoo only presents enemy personalities without attachments for bowing. However, I would like to bow an attachment with no attachments ... in addition to personalities without attachments, they also may target followers, items, and spells."

### R-105 — Dislodge the Foe moves the targeted Personality with the Tacticians
Dislodge the Foe's "Move them all to the current battlefield" moves every chosen Tactician and the targeted Personality opposing them.

- **Cards/primitives:** Dislodge the Foe (oracle-l5r-2024); `MoveSpec.PerformingSlotAndTarget` (MoveDestinations.cs), also listed by `ActionMovers` (TargetWindows.cs) and validated together by `ValidatePerformersTogether`. Tests: `second-city-rulings` (DislodgeTheFoe), the native `check-variant-steps-ui` Dislodge steps.
- **Date:** 2026-12-04
- **Source:** Mendon, issue #1462: "They should all move, the selected tacticians AND the targeted enemy personality."

### R-106 — Elite Sentry reads as its scan: no Tireless, once per turn
The Oracle text's "Tireless" is not on the Second City scan and there is no erratum. Its "Battle/Open: Even if this card is bowed: Straighten this card's unit." is usable while the Follower is bowed and once per turn; its destroy ability is limited to battle.

- **Cards/primitives:** Elite Sentry (oracle-l5r-2304); `elite-sentry-straighten` (`Tireless`, default once per turn). Tests: core Program.cs (Elite Sentry scan block).
- **Date:** 2026-12-12
- **Source:** Mendon — [decision](../decisions/2026-12-13-sweep-rulings.md). Issue #1533.

### R-107 — Kharmic: each Kharmic card is discarded at most once for each time it is in a province
The Kharmic action is an unlimited player ability: any face-up Kharmic card in one's provinces may be discarded with it, as long as its cost is paid. A discarded card cannot be discarded again from the discard pile, so in effect it is once per turn per Kharmic card. The "Limited" printed on Traveling Market and Fudoist Advisor does not make it once a turn.

- **Cards/primitives:** `kharmic-discard` (CardAbilities.cs); Traveling Market (oracle-l5r-10571), Fudoist Advisor, Productive Mine. Test: `traveling-market` (KharmicOncePerCard).
- **Date:** 2026-12-19
- **Source:** Mendon — [decision](../decisions/2026-12-19-holding-audit-rulings.md). Issue #1591.

### R-108 — Incense Mill negates only effects that last the turn
"(this turn)" names the effects it negates: those lasting only the turn. A Personality's printed "may not perform ... actions" (Akodo Hotaka, Yutaka) is not lifted.

- **Cards/primitives:** Incense Mill (oracle-l5r-10035); `CleanseForcePenaltiesAndLocks` (SeedsOfDecayBatch4.cs) clears `ActionLock`s only.
- **Date:** 2026-12-19
- **Source:** Mendon — [decision](../decisions/2026-12-19-holding-audit-rulings.md). Issue #1591.

### R-109 — Temple Fortress counts a bow its controller pays as a cost
Only a bow originating from its controller counts: bowing it to produce Gold, or bowing it to pay a cost of his own action (Tamori Shosei, Asahina Keigo, Carpenter Castle, Re-fortification). Its Honor is still gained only the first time each turn.

- **Cards/primitives:** Temple Fortress (oracle-l5r-7869); `TfAfterProducersBowed`, `TfAfterCostsPaid` (TfHoldings.cs). Test: `tf-holdings` (TempleFortressCostBow).
- **Date:** 2026-12-19
- **Source:** Mendon — [decision](../decisions/2026-12-19-holding-audit-rulings.md). Issue #1591.

### R-110 — Colonial Dojo makes the Samurai's cost 0, even when it was raised
"He enters play for 0 Gold" covers the whole price being paid, surcharges included.

- **Cards/primitives:** Colonial Dojo (oracle-l5r-10432); `PaymentSubject.Price`, `Wave732ConditionalProduction`. Test: `wave-732` (DojoProduction).
- **Date:** 2026-12-19
- **Source:** Mendon — [decision](../decisions/2026-12-19-holding-audit-rulings.md). Issue #1591.

### R-111 — The Pre-Game Experienced Holdings start in play
Bamboo Harvesters - exp and Border Keep - exp start in play like the other setup versions, and print Gold Cost 0.

- **Cards/primitives:** oracle-l5r-680, oracle-l5r-1107; `DeckCardInfo.SetupSlot`, `CreateCustomMatch`. Test: `custom-practice`.
- **Date:** 2026-12-19
- **Source:** Mendon — [decision](../decisions/2026-12-19-holding-audit-rulings.md). Issue #1591.

### R-112 — A dishonorable Personality's Personal Honor is 0, not "at most 0"
While dishonorable, a Personality's current Personal Honor is exactly 0, even if effects would put it below 0; the rulebook's "maximum Personal Honor of 0" is read as setting it to 0. Followers' Honor Requirements are checked against that 0. Utaku Chikako (Battle Maidens) and Utaku Ji-Yun - exp (Paragons) lift the rule for their Personalities, which keep their ordinary Personal Honor.

- **Cards/primitives:** `CardPersonalHonorUncapped`, `DishonorablePersonalHonorOverridden`, `AttachmentLegalTarget`; Utaku Chikako (oracle-l5r-10102). Test: `core` (FollowerHonorRequirementAudit, DishonorRehonorMechanics).
- **Date:** 2026-12-20
- **Source:** Mendon, in session ("Yes, keep it at 0."). Issue #1606.

### R-113 — Tamori Ruya bows a Personality at the bowed Personality's location
Tamori Ruya: "After the resolution of your action that bowed a Personality, target a Personality at the same location: bow him." "The same location" is the location of a Personality the action bowed, not Ruya's own. Any Personality there is a legal target, the acting player's own included (an unlikely choice, but legal). Home is a location (Comprehensive Rules, Location), so after a Watchful Eye Dojo duel bows its loser at another player's home, she may bow another Personality at that home.

- **Cards/primitives:** `ruya-bow` (oracle-l5r-7789), target category `personality-at-bowed-location`, `OpenBowReactionWindow`. Rules revision 14; a game recorded before replays with her own location. Test: `emperor-stronghold-batch3` (WatchfulEye).
- **Date:** 2026-12-21
- **Source:** Mendon, in session ("Ruya may target a personality at the bowed personality's location, not Ruya's."). Issue #1627.

### R-114 — A Focus Effect's "you" is the player who focused the card
When a player focuses a card they do not own (one given into their hand), that card's Focus Effect resolves for them: its "you" and "your" mean the player who focused it, not the card's owner. The focused card already stands on the focusing player's side of the duel (#1637).

- **Cards/primitives:** `FocuserOf` (Dueling.cs), used by every Focus Effect's application and choice. Rules revision 15; a game recorded before replays with the owner. Test: `core` (GiftedFocusEffectIsTheFocusers).
- **Date:** 2026-12-21
- **Source:** Mendon, in session ("Yes, 100%."), to "should a Focus Effect go to the player who focused the card, rather than the card's owner?". Issue #1642.

### R-115 — A Game of Dice costs 0 Gold, as its Forgotten Legacy printing shows
The Emperor-era printing (Forgotten Legacy) prints Gold Cost 0 and "Limited: Draw two additional cards during your next End Phase." The "Limited, 3 Gold: ... before your turn ends" text is the later Ivory Edition reprint, not errata of this printing; no Emperor-era errata was found. Supersedes the 2026-11-02 reading that the cost inside its Limited action is its Gold Cost.

- **Cards/primitives:** oracle-l5r-25, `content/published/strategy-wave-54.json`, `content/oracle/stat-corrections.json`. Rules revision 16 (`GameOfDiceLegacyCost`); a game recorded before replays paying 3. Test: `forgotten-legacy-batch-3` (GameOfDiceDraws, GameOfDiceLegacyCost, the wave's Gold Cost 0 check).
- **Date:** 2026-12-22
- **Source:** Mendon, in session ("A game of dice is trying to charge me 3 gold but has 0 gold on the center of its card. Is there errata for it? If not, fix its cost to 0."). Issue #1653.

### R-116 — Ninube Shiho costs 6 Gold, as his Forgotten Legacy printing shows
The Emperor-era printing (Forgotten Legacy 39) prints Gold Cost 6, Force 3, Chi 3, Personal Honor 0. Oracle of the Void's Gold Cost 4 is the later Ivory Edition reprint's. Ruling R5 set only his Clan; his cost was never ruled. With the Clan discount he costs 4.

- **Cards/primitives:** oracle-l5r-5591, `content/published/personality-wave-66.json`, `content/oracle/stat-corrections.json`. Rules revision 17 (`PrintingCorrections.cs`); a game recorded before pays 4. Test: `forgotten-legacy-batch-2` (ShihoCost, PublishedShape).
- **Date:** 2026-12-22
- **Source:** Mendon, in session ("Ninube Shiho still only costs me 2 gold when not proclaimed. His scan says 6 gold. This is too big of a discount. Please fix this."). Issue #1659.

### R-117 — A redirect offers only targets the action can legally take
"The action targets it instead, if legal": a new target the action cannot legally take leaves the action on its original target, so the Reaction would do nothing. Only legal new targets are offered, and with none the Reaction is not offered. Shosuro Aroru - exp2 offered any of his player's cards in play (a Holding for the Imperial Favor's "move an enemy attacker home"); every other redirect already offered only legal targets.

- **Cards/primitives:** Shosuro Aroru - exp2 (oracle-l5r-7089, `aroru-exp2-redirect`), `EmperorP3Priority.cs` AroruCanRedirectTo; the redirect filters in `TargetedActionReactions.cs`, `CardAbilities.cs`, `EmperorRemainingF.cs`, `Wave829.cs`. Rules revision 18; a game recorded before keeps Aroru's old offer. Tests: `emperor-p3` (AroruRedirectEdges, AroruFavorLegalTargets).
- **Date:** 2026-12-22
- **Source:** Mendon, in session ("Since selecting a new target that is not legal has no value to a player, do not offer any card. only legal targets."). Issue #1662.

### R-118 — Cards reprinted in Ivory Edition keep their Emperor-era printed costs and Follower Honor Requirements
Oracle of the Void records a card's latest printing. Where that is an Ivory Edition reprint, its numbers can differ from the Emperor-era printing the game shows. All 88 published cards that share a name with an Ivory printing were checked against their Emperor-era scans. Four costs and two Follower Honor Requirements differed; the scans win: Kitsu Miro (EoW) costs 7, Yasuki Tono (EE) 4, Togashi Korimi (EE) 7, Ninube Shiho (FL) 6 (R-116), Bounty Hunter (TDoW) has Honor Requirement 1 and Oriole Imperial Vanguard (TA) 2.

- **Cards/primitives:** oracle-l5r-4386, oracle-l5r-9467, oracle-l5r-8545, oracle-l5r-1119, oracle-l5r-10337; their published waves, `content/oracle/stat-corrections.json` (an empty Oracle value adds a stat Oracle does not record). Rules revision 19 (`PrintingCorrections.cs`); a game recorded before keeps the old numbers. Test: `printing-corrections`.
- **Date:** 2026-12-22
- **Source:** Mendon, in session ("audit the ivory edition prints costs against the emperor edition scan costs and correct them to match the emperor edition wherever there is a discrepancy"; "do this for followers printed in both editions except make sure that their honor requirements accurately reflect Emperor edition"; "in addition to their costs"). Issue #1664.

### R-119 — A Yojimbo Follower may be "your performing Yojimbo"
A card that asks for "your performing Yojimbo" names no card type, and the Comprehensive Rules (Perform) let a Personality or a Follower perform an action. So the Clay Yojimbo (Yojimbo of Earth) and Devoted Yojimbo may perform it; a card that prints "Yojimbo Personality" still needs a Personality.

- **Cards/primitives:** Performer categories `own-unit-card-with-keyword`, `own-unit-card-with-keyword-at-battle`, `own-unbowed-unit-card-with-keyword-at-battle`; `IsUnitCardForKeyword` (CardAbilities.cs). Rules revision 20; a game recorded before keeps Personalities only. Tests: `yojimbo-followers`, `wl-strat-gates` (DojoAndBoilingFocus), the native direct-play check.
- **Date:** 2026-12-26
- **Source:** Mendon, in session ("Validate that the clay yojimbo has all of the specified keywords and may perform actions requiring a performing yojimbo. Audit all cards calling for a yojimbo against all cards (including followers) that have the yojimbo keyword"). Issue #1692; audit and readings in the [decision record](../decisions/2026-12-26-yojimbo-followers.md).

### R-120 — Duty Over All Things may bring in Devoted Yojimbo, attached to a Personality
The card does not say "Yojimbo Personality", so a discarded Yojimbo Follower may be chosen as long as one of your Personalities may legally attach him. An ability he used on the turn he was destroyed stays used until the next turn begins. Extends R-070, which still governs the discard pile, the battlefield and the opposing Personality.

- **Cards/primitives:** Duty Over All Things (oracle-l5r-10370), Devoted Yojimbo (oracle-l5r-1992); `w835-duty-attach-discount` / `w835-duty-attach` (the same two prices), `AttachSpec`; the use limit is issue #1366's (`ForgetAbilityUses`). Rules revision 21. Test: `wave-835` (DutyDevotedYojimbo).
- **Date:** 2026-12-26
- **Source:** Mendon, in session ("Duty over all things doesn't specify a yojimbo personality. I think Devoted Yojimbo can be attached. They still require a personality to attach but can be targeted as long as a personality may attach them legally."; "if Devoted Yojimbo's ability was used on the turn when it was destroyed (becoming 'discarded'), its ability should still be unavailable until the next turn begins"). Issue #1696.

### R-121 — Practicing Kata's Equip covers every attachment type
"You may Equip as a Battle/Open action once per turn" lets the Kata's controller Equip an Item, a Follower or a Spell as an Open or a Battle action. The Equip's other requirements are unchanged: a Spell still attaches to a Shugenja only.

- **Cards/primitives:** Practicing Kata (oracle-l5r-10731), `FreeTimingGrantsOf` in `ResolveEquipTiming` (TimingGrants.cs). Rules revision 22; a game recorded before keeps Spells out. Tests: `wave-740` (KataEveryAttachment), `rulebook-modifiers` (CardFreeOncePerTurn), the native `kata` reaction-flow check.
- **Date:** 2026-12-27
- **Source:** Mendon, in session ("practicing kata doesn't seem to be offering me an equip ability as an open action. Troubleshoot this and its battle equip ability (which should cover each attachment type) and resolve it."). Issue #1706.

### R-122 — Stockpiled Resources needs a performer at the battle being engaged
"The target personality must be present at the battle that card is being played as an engage reaction of." A Personality at home, or at another battlefield, may not perform it. This is R-092 applied: the card's own text names the current battlefield.

- **Cards/primitives:** Stockpiled Resources (oracle-l5r-7492), `PerformerMustBeAtCurrentBattlefield` (CardAbilities.cs). The same printed words are enforced on Surrounded!'s performer. Rules revision 23; a game recorded before keeps the old offers. Test: `single-reaction-3` (EngageLocation).
- **Date:** 2026-12-28
- **Source:** Mendon, in session ("stockpiled resources was allowed to choose a personality not at the battle (zansho) and attach a follower to him. The target personality must be present at the battle that card is being played as an engage reaction of."). Issue #1712; audit in the [decision record](../decisions/2026-12-28-engage-reaction-location.md).

### R-123 — Loyal blocks a change of control as well as recruitment
A Loyal Personality will not become controlled by a player who does not share a Clan alignment with it, by entering play or by changing control (Comprehensive Rules, Glossary, Loyal). So The Shadow Dragon cannot take Shinjo Min-Hee for a Spider player. The rest of such an action still applies. The engine already did this; two tutorial lessons said otherwise and were corrected.

- **Cards/primitives:** `LoyaltyAllowsControl` (CardAbilities.cs), `TransferUnitControl` (EmperorMechB.cs); tutorial lessons Recruiting and Keywords 2. Test: `emperor-mech-B` (DragonEdges).
- **Date:** 2026-12-28
- **Source:** Mendon, in session, after reading the Comprehensive Rules' text against the tutorial's ("correct the tutorial"). Issue #1714.

### R-124 — A Cavalry unit with Hunger may be assigned in the Cavalry Maneuvers Segment
Hunger makes its Personality attack if possible. If his unit is Cavalry he may be assigned in either Maneuvers Segment, so he may stay home in the Infantry segment. He must then go in the Cavalry segment if he can.

- **Cards/primitives:** Hunger (oracle-l5r-3514), `RequiredAttackers` (AssignmentRules.cs). No rules revision: every assignment legal before stays legal. Tests: `emperor-p4` (HungerObligation), the bots' `assignment-rules`.
- **Date:** 2026-12-29
- **Source:** Mendon, in session ("Cavalary Units with Hunger may assign during cavalry maneuvers."). Issue #1743; related readings in the [decision record](../decisions/2026-12-29-bot-assignment-rules.md).

### R-125 — A card under changed control is its controller's, but leaves play for its owner's piles
The controller of a card plays and uses it as though he were its owner, except where a text says "owner". When it is discarded or destroyed it goes to its owner's discard pile, or is dead there. A card that would enter another player's deck, a gift in a hand included, enters its owner's deck in the same manner: shuffled in, or on the bottom. A change of control in a match never changes a deck list outside it. This is the Comprehensive Rules' "Card ownership", "Card control", "Fate and Dynasty decks" and "Discard piles".

- **Cards/primitives:** `TakeControl`, `ReturnCardsOutOfPlayToTheirOwners`, `StillItsPlayers`, `DeckOwnerFromHand` (AttachAction.cs); rules revision 24. Tests: `control-ownership`. What was checked and changed: [decision record](../decisions/2026-12-30-changed-control.md).
- **Date:** 2026-12-30
- **Source:** Mendon, in session. Issue #1761.

### R-126 — "Attaches to a [X] Champion ignoring costs" is free for him, not only for him
Any of your Personalities may have the attachment for its printed cost. Only a Personality with the named keyword has it for nothing. "Attaches to ... paying N less Gold" is read the same way (R-108). Only "Will only attach to" and "Will not attach to" restrict who may have an attachment. Weapon and Armor limits are unchanged.

- **Cards/primitives:** Bokken of the Ruby Champion (oracle-l5r-9963), Mantle of the Jade Champion (9967), Mantle of the Onyx Champion (9969), Mempo of the Amethyst Champion (9971), The Emerald Armor (9974), The Ivory Sword (9976), The Obsidian Armor (9978), The Topaz Armor (9980); by the same reading Chiyurei's Axe (10340). `PromoEmperorItemsAbilities.FreeAttachKeyword`, `AttachesFreeToChampion`. No rules revision: every attachment legal before stays legal at the same price. Tests: `attach-text`, which also holds every Item, Follower and Spell to its printed restriction.
- **Date:** 2026-12-30
- **Source:** Mendon, in session ("it attaches for free to a ruby champion. Enable it for all personalities and only reduce the card's cost if the personality has the keyword: Ruby Champion. Do this for the other cards as well"). Issue #1765.

### R-127 — A unit that attacked in a battle that resolved goes to no other battle that Attack Phase
Comprehensive Rules, Second-Battle Rule: "If a unit was in an attacking army at any point during the resolution of a battle at that army's battlefield, then before the unit moves or assigns to a battlefield during the same Attack Phase, the unit's movement or assignment does not happen." The action may still be taken: only the movement fails. Defenders, and attackers who left before the resolution, are free. Straightening him (Conqueror) changes nothing. A battle a card creates in the Action Phase marks nobody; an additional Attack Phase starts and ends its own marks. The banner shown on the Personality only says what he cannot do: it is not a game token, so nothing targets, counts, moves or removes it (Mendon, 2026-12-31, issue #1800).

- **Cards/primitives:** every move, switch or assignment to a battlefield; `SecondBattle.cs` (`NoteSecondBattleAttackers`, `SecondBattleStopsMove`), `CardInstance.FoughtThisAttackPhase`, status kind `secondBattle`. Rules revision 26; a game recorded before replays as it was played. Tests: `second-battle` (engine and bot).
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("Build the engine rule, build the bot rules. Add a status token to attacking personalities that cannot be moved or assigned to new battles"; "Build them all."). Issue #1796; card by card in the [decision record](../decisions/2026-12-31-second-battle-rule.md).

### R-128 — A Follower may be "your performing Scout", Ninja, Monk, Spirit, Nonhuman or Battle Maiden
R-119's reading holds for every keyword: a card that names no card type lets a Personality or a Follower with the keyword perform. A card that prints "Scout Personality" still needs a Personality.

- **Cards/primitives:** the 48 abilities in `KeywordPerformers.cs`; `AbilityDefinition.FollowerMayPerform`, `MayPerformByType`. Rules revision 27; a game recorded before keeps Personalities only. Tests: `keyword-performers`, one of which reads every card's text.
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("Kyuden Hida Survivors are Scouts and have the Keyword. However, Disrupting Communication does not offer them as a viable Scout"; "Yes" to the fix for all the keywords). Issue #1797; readings in the [decision record](../decisions/2026-12-31-keyword-follower-performers.md).

### R-129 — A Terrain that destroys the Terrain in play is playable while one is there

"Battle: Destroy a Terrain (if able). Put this Terrain into play" and Ancient Feud's "Destroy all other Terrains at the current battlefield" clear the way for themselves: a Terrain already at the battlefield does not stop the play. "If there is no Terrain in play" still does. (How many may be in play: R-130.)

- **Cards/primitives:** Ancient Feud, A Moving Battle, Encircled Terrain, Hold the Walls, Lakeside Retreat, Lonely Battlefield, Looting the Ruins; `TerrainDestroysExisting`. No Way Out, Temple Grounds, The Crystal Tears and The Eternal Rainbows do it through an ability of their own. Rules revision 28. Tests: `terrain-statics`, one of which reads every published Terrain's text.
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("Ancient Feud literally destroys the terrain in play before entering play, clearing the way for itself"). Issue #1802.

### R-130 — The rules set no maximum number of Terrains at a battlefield; the cards do
The Emperor rules give no number: the restriction is the "if there is no Terrain in play" a card prints, which The Marshalling Fields ignores once per battle. The effects of "Destroy a Terrain (if able). Put this Terrain into play" are independent (Comprehensive Rules, Action resolution: "If any effect fails to occur ... the other effects still happen"), so the Terrain may be played with none there, and when the Terrain there cannot be destroyed it stays and the new one enters play beside it. Ancient Feud ("Destroy all other Terrains") works the same way.

- **Cards/primitives:** the eleven Terrains of R-129; Map of the Northern Colonies; `ClearTerrains`. Rules revision 29; a game recorded before keeps its result. With two or more there that can be destroyed, the player chooses which as the action resolves; one that cannot be destroyed is not offered (rules revision 30). Tests: `terrain-statics`.
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("more than one terrain can be in play and the restrictions are set based on the card not in the rulebook"; "We will follow the emperor rules."; "Make it a player choice."). Issues #1808, #1812.

### R-131 — Shinjo Tselu: one discard for one action, after it resolves, if he is still in play
"After another player's action resolves which targeted Tselu: That player discards a card." An action that targets him costs its player one card, whatever they hold, and it is discarded when the action has ended, not as it is announced. The trigger is the end of the action, and a triggered trait needs its card in play when the trigger occurs (Comprehensive Rules, Triggered traits), so an action that destroys him costs nothing, and neither does one after which he is under its own player's control. An action whose effects were negated has still ended. Being the target at any time during the action is enough: one redirected onto him counts.

- **Cards/primitives:** Shinjo Tselu (oracle-l5r-10328); `OpenForcedDiscardForTargetedTrait`, `P1ActionEnded`. Rules revision 31; a game recorded before keeps its result. Daigotsu Bofana ("After the first time each phase another player's action targets Bofana") still asks as the action is announced. Test: `wave-689/Tselu`.
- **Date:** 2026-12-31
- **Source:** Mendon, in session (one action made him discard his whole hand); the printed text and the Comprehensive Rules for the timing. Issue #1815.

### R-132 — "A Fate deck" is either player's, and the player using the card chooses
"Discard the top card of a Fate deck" names no owner, so the player taking the action chooses his own or his opponent's, as "any Fate deck" already lets him. The card is chosen blind: the deck is picked before the top card is seen.

- **Cards/primitives:** Aberrations (oracle-l5r-10516) and Fires of Turmoil (oracle-l5r-10552), through `AbilityDefinition.ChoosesFateDeck`; Unbearable Weight and Maddened Horde already gave the choice. "The top card of your Fate deck" is still your own. Rules revision 32; a game recorded before keeps its result. Tests: Goju House Guard and Aberrations, and Fires of Turmoil, in the core suite.
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("aberrations should give the player a choice of which fate deck to discard the top of"). Fires of Turmoil prints the same sentence. Issue #1824.

### R-133 — An ability usable any number of times is used once per target while nothing changes
A use of such an ability that changed nothing may not be repeated on the same target until something in the game changes, so no battle can be kept open with it. A use that kills, lowers Force or costs something is a change and is never blocked. No bot, at any level, takes a pointless use, not even the first; out of Koshin Keep a bot's Isawa Kaname destroys every opposing card she can, leaves alone those whose Ranged Attack penalty makes her shots useless, then passes.

- **Cards/primitives:** Isawa Kaname (oracle-l5r-3844) is the only such ability without a cost; the rule covers every unlimited action (`AbilityUseLimit.Unlimited`, Reactions excepted), in `RepeatedUse.cs`; bots in `TrainingOpponent.FreeAttack.cs`. Rules revision 35; a game recorded before keeps its result. An action that does something every time (a bonus with no upper limit) is not covered. Tests: Isawa Kaname in the core suite, Isawa Kaname and Koshin Keep in the AI suite.
- **Date:** 2026-12-31
- **Source:** Mendon, in session, after the AEG Tournament Floor Rules effective 2012-02-23, "Infinite Loops" (pp. 8-9), which name Kaname: prolonging a loop with no meaningful effect is stalling, and the player who began it ends it. Issue #1837.

### R-134 — Ikoma Tsukasa may target your own cards; Control the Board's -6F may not
Ikoma Tsukasa's "Target a card in a unit" is either player's card at the current battlefield, so he may straighten a card of his own controller's. Control the Board's "Destroy a target Terrain" is either player's Terrain. Its Tactical action, "give a target Follower or Personality -6F and bow it", is for an enemy Personality or an enemy Follower only.

- **Cards/primitives:** Ikoma Tsukasa (oracle-l5r-3655), target `unit-card-terrain-conditional`; Control the Board (oracle-l5r-1486), unchanged: `terrain-at-battle` and `enemy-force`. Tests: the Lion Personality wave 8 and Before the Dawn cases in the core suite.
- **Date:** 2026-12-31
- **Source:** Mendon, in session ("tsukasa may target its controller's cards. control the board may target its controller's terrains"; "enemy personality or enemy follower only for control the board"). Issue #1834.
