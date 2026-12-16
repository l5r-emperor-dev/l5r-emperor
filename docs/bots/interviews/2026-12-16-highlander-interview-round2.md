# Highlander interview, round 2, 2026-12-16 (issue #1562)

Second round of step 3 of `docs/bots/HIGHLANDER_BRIEF.md`, on the topics left open by round 1 (`2026-12-16-highlander-interview.md`): duels, the hand as a resource, declining to defend, and four
specific habits of the bot. The conventions are the same. **Mendon's words are verbatim** under "Mendon:". "Proposed" lines are what the assistant offered before he answered, "Read as" lines are
the assistant's interpretation, and nothing here is a confirmed ruling. Each position was shown as a screenshot of the native table, reproduced with
`tools/bots/highlander/capture-positions.sh`; positions from the bot's seat show the bot's hand, which Mendon could not see during the game. "Hard" is today's Hard with its full search.

## Q9. Duels: a third focus where Hard would strike

`practice-20261124-111309.json`, command 94, seat 0 (Mendon, Koshin Keep) v The Aerie. Tsuruchi Yashiro is challenged by Doji Mitsuru, a Duelist. Two focuses each: his from his deck, the bot's
from its hand (Fear Me! and Home Guard, which he could not see). He focused a third time from his deck; Hard would strike. The bot struck next and Mitsuru won. Options: A, behind on Chi and a deck
focus is free, so focus until ahead on the estimate; B, every card the bot burns from hand is a gain even if the duel is lost; C, something else. Proposed: A and B together.

Mendon:

> Q9: I kept focusing because I knew the bot rule of focus twice then strike. However, in a duel that is close, a single focus can swing the outcome. Focusing from the deck is free, so I'm inclined to focus up in order to try to bait my opponent to focus from their hand and spend useful battle actions on winning the duel. I knew it was not favorable but chose to continue anyway. Sometimes, I just strike to get an obviously lost duel over with and not worry about the focused cards, especially if the consequence of the duel won't likely change the outcome of the battle.

Read as: in a close duel it keeps focusing from its deck, because that is free, one focus can swing it, and it may draw the opponent's hand cards into the duel. It strikes at once in a duel that is
plainly lost and whose result would not change the battle. He was also playing the bot's fixed habit (two focuses, then strike): Highlander's stopping point must not be a fixed count an opponent
can learn.

## Q10. Duels: two focuses from hand, then a strike, and the duel is lost

`practice-20261206-102715-602.json`, command 110, seat 1 (bot, The Temple of Death) v Mendon's The Aerie. Doji Mitsuru duels Moto Rani, the only defender. Mendon focused Focus from his hand and one
card from his deck. The bot focused Inescapable Snare twice, both from hand, and struck; Hard does the same. Mitsuru won. Options: A, focus from the deck, never from hand unless the card is
unplayable anyway; B, against a Duelist with higher Chi strike at once or after one deck focus; C, focusing from hand was fine, the mistake was stopping at two. Proposed: A, with B as the cut-off.

Mendon:

> Q10: A calculated gamble. I was pretty confident that with focus values I used, I would at least tie, giving me the victory, so I struck instead. Focusing from the hand is advisable when the focus value is above the expected value drawn from the deck and can swing the outcome of the duel. If the bot focuses a 1 from the deck on an expected value much higher, the duel might be lost no matter what, in which case, save your cards.

Read as: this corrects the proposed rule. A card is focused from hand when its focus value is above the expected value of a deck focus and it can swing the duel; "never from hand" is wrong. Once
the duel is lost whatever is added (a low deck focus against a much higher expectation, for example), it stops and keeps its cards. His first two sentences describe his own side of this duel: he
struck because he expected at least a tie, which the challenger wins. With round 1: the opponent's focus is always an estimate from the decklist average, never the cards actually focused.

## Q11. The hand as a resource: 40 Force at an undefended Province, and it keeps playing cards

`practice-20261212-145104-945.json`, command 166, seat 1 (bot, Monastery of New Thought) v Mendon's Library of Rebirth, turn 12. Five Personalities, 40 Force, at a Province of Strength 6 with no
defender. In this battle the bot played Breath of the Heavens, Again!, Engulfing Flames (no target), Two Hands and Unstoppable Strike from hand, with Hundred-Fold Cut drawing cards three times. The
Province fell 23 against 0; the bot won on turn 14 (one of its six wins). Options: A, play nothing from hand once the Province falls on paper with no defender present, card-drawing abilities in
play being fine; B, play only what gains something outside the battle; C, it depends on what else the hand is for. Proposed: B.

Mendon:

> Q11: What a stunning example of the bot playing cards past a winning position, depleting its hand. This wastes the player's time and doesn't help the bot (unless there are cards that grant honor and so allow the bot to better pursue an honor victory, or some other victory condition, like enlightenment or dishonor). So, in general, A and B. There might be cards that move personalities to a new province and fight there, those would be valuable to use, too, if they create a new battlefield that can destroy a province or defending personalities already there or moved there. If there are more than one move to a new battlefield abilities, these should be weighed in aggregate against the defenders already there and any that would be moved there by said effects.  So, A, and B, and the context above.

Read as: once a Province falls on paper with no defender present, no hand card is played into that battle unless it advances a victory condition (Honor, Enlightenment, dishonour) or gains
something outside the battle. Cards that move Personalities to another battlefield are worth playing when the new battlefield can destroy a Province or the defenders there; several such moves are
judged together, against the defenders already there and those the same effects would bring.

## Q12. Declining to defend on two Provinces

Same game, command 158, seat 0 (Mendon). Two Provinces, 24 Honor, five cards; unbowed, Isawa Kojiro twice (5 each) and Natsumi (3). The bot has four Provinces, 22 Honor and all five Personalities
(40 Force) at one Province. He assigned no defenders; Hard would defend with one Isawa Kojiro. He lost the Province and, two turns later, the game. Options: A, declining was still right, nothing
could stop 40 Force and the units were kept for the last Province; B, in hindsight he should have defended; C, decline when a counter-attack is possible or when defending only loses units, here
the second. Proposed: C.

Mendon:

> Q12: A, not B, and C was right. This was a losing position and it was the Dragon deck's game to lose. having 1 province against 4 and an opposing army that large is a very difficult position if you're not near an honor victory and difficult even if you are.

Read as: the test stands. It declines when defending cannot hold the Province and would only lose units, or when the units are worth more in a counter-attack; it defends when its hand or abilities
can hold, or on the last Province. Hard's choice here (one defender into 40 Force) is the hopeless defence of round 1, Q3.

## Q13. Contemplate the Void with a playable hand

`practice-20261202-092207-954.json`, command 47, seat 1 (bot, The Temple of Death) v Mendon's Shamate Keep. The bot holds Contemplate the Void twice, Intervening Spirit, Our Ancestor's Call and Bo
of Water, with one Personality in play (Moto Ming-Gwok). Mendon has Akodo Michitsu, Akodo Furu and Akodo Uehara in play and nine cards. The bot attached Contemplate the Void for 5 Gold and used it
at once, discarding the other four cards; Hard does the same. Options: A, attach Bo of Water and whatever else is affordable first, hold Contemplate the Void until the hand is empty or junk; B,
with Akodo Michitsu on the table attachments on a lone Shugenja are wasted, so redrawing is acceptable; C, do not pay 5 Gold for it this turn at all, recruit instead. Proposed: A.

Mendon:

> Q13: C. Focus on immediately useful spell attachments, like bo of water. Our Ancestor's call is a very useful defensive spell that can be used as an additional action (intervening spirits, sometimes). so focus on recruitment and attach and cast bow of water if there's 2 gold to spare from recruitment.

Read as: this corrects the proposed rule. With one Personality in play the Gold goes to recruiting first; a cheap, immediately useful attachment (Bo of Water, 2 Gold) is added only from what is
left over. Our Ancestor's Call, and sometimes Intervening Spirit, are kept as defensive cards, not discarded for a redraw. Paying 5 Gold for Contemplate the Void was wrong whatever it then
discarded.

## Q14. Discarding Temple Fortress on turn 4

`practice-20261203-094850-297.json`, command 31, seat 1 (bot, Plains of the Maiden) v Mendon's Kyuden Otomo, turn 4. The bot had bought Stables and Utaku Tsukiko twice and proclaimed for 4 Honor,
with seven cards in hand. He has one Personality in play, Yasuki Baiko. The bot discarded Temple Fortress from its Province; Hard does the same. Options: A, wrong here, against an Honor deck it
needs its own Honor engine; B, right here, a fresh card is worth more than a Holding it will not want next turn either; C, it depends on the Dynasty deck and the race. Proposed: A, as a default.

Mendon:

> Q14: A. Especially because there are expensive actions and attachments in hand, the extra gold instead of an extra Tsukiko would have been helpful in taking a province through use of cavalry maneuvers Two fold virtue should be weighed as augmenting force because it creates a personality with force). And, there's virtually zero chance that baiko can destroy a province, so no need to recruit personalities for defense. So, one tsukiko with the intent to chrysanthemum festival and/or armor of the heavens and two-fold virtue to destroy an undefended province would be wise.

Read as: the discard was wrong, and so was the second Utaku Tsukiko. A hand of expensive actions and attachments makes Gold worth more than another Personality. Personalities are not recruited
for defence against a board that cannot destroy a Province. A card that creates a Personality with Force (Two-Fold Virtue) counts as Force when the attack is planned. His line: one Tsukiko, the
Gold kept for the hand, and an undefended Province taken with Cavalry manoeuvres.

## Q15. A fourth and fifth attachment on the only Personality

`practice-20261130-135218.json`, command 61, seat 1 (bot, Shinden Asahina) v Mendon's Yasuki Palaces, turn 7 (the game of round 1, Q5). Asahina Yasutora, bowed, already carries Pure Strike Blade,
Rank & File and Native Guide (14 Force). Mendon has four small Personalities; his Stronghold and the Imperial Favor each send a whole unit home. The bot attached Rank & File and Light Armor to
Yasutora, did not attack, then bought Prosperous Village and Asahina Nanae; Hard does the same. Options: A, hold both cards until Asahina Nanae is in play; B, Light Armor on Yasutora, hold the
Follower; C, attach both now. Proposed: A.

Mendon:

> Q15: A, 14 force is a liability as much as a threat. The opponent can send two units home without burning a single card, so why keep stacking on one personality when you can save money and recruit several personalities instead? Then, load them up and force the opponent to burn hand cards to defend. Overwhelming the crab's card advantage is basically the only way to win against it (or rushing it with very early personalities).

Read as: confirms the round 1 addendum. Against repeatable effects that remove a whole unit from the battle for nothing, Force concentrated in one unit is a liability: the Gold goes to more
Personalities, attachments are spread, and the aim is to make the opponent spend hand cards to defend. Against a deck with card advantage the ways to win are to present more units than it can
answer, or to rush with very early Personalities.

## Q16. An ability in play before a card from hand

`practice-20261117-121926.json`, command 84, seat 0 (Mendon, Kyuden Otomo) v Steel Soul Dojo. He defends with Asahina Munefusa and a Home Guard against Daigotsu Matsuda, Negishi and Yutaka (5
each) and Tenbatsu (3). He used Home Guard's bow on Negishi, then Inexplicable Challenge on Tenbatsu; Hard would play Inexplicable Challenge on Negishi first. Options: A, abilities on cards in
play first, hand cards only for what the board cannot do; B, the order was about targets, the narrow ability first; C, the order was about the bot's possible responses. Proposed: A, then B.

Mendon:

> Q16: abilities on cards in play are generally preferable unless there is something important that must be done to mitigate a serious threat. So, if an opposing personality has some very dangerous ability (destroy a unit/personality with attachments, etc...) and the only way to be rid of that ability is through a hand card, use the hand card. But, otherwise, there is often a give and take in a battle. Knowing when to use a hand card vs when to use in play abilities is an art. Use too many hand cards, and you deplete yourself while your enemy sits on cards. Use too many weak in play abilities and the opportunity to play a card in the hand is gone because your performer is bowed/sent home/destroyed/moved to a new province/is no longer able to perform actions or target the desired target. battle action sequencing is probably the hardest part of the game to learn to get right and is nuanced based on context and even your opponent.

Read as: a default with two exceptions, not a rule. Abilities in play come first. A hand card comes first when it is the only answer to a dangerous opposing ability, or when waiting risks losing the
chance to play it (its performer bowed, sent home, destroyed or moved, or its target gone). He did not take up the proposed tie-break (fewest legal targets first), and he says the order depends
on context and on the opponent. This is the least settled answer of the two rounds.

## Cards wasted

Mendon:

> Cards wasted: one good card wasted can lose a future battle and be the pivotal turning point for a loss. This needs remediation and feels like one of the reasons I am so good at beating the Conan bot.

Checked (the 124 diagnosis games, position records; a hand card is one that enters the resolution area in the Battle phase, and "falls on paper" compares unbowed Force at that battlefield with
Province Strength at the moment the card is played):

- Cards played past a won battle, as in Q11, are rare. With no defender present and the Province already falling, the bot played 20 hand cards in 12 battles over 10 games, eight of them in the
  Q11 battle. Mendon played 12 in 11 battles. With round 1's count (0.4 cards per undefended attack), this pattern does not explain the gap in hand size.
- The larger loss is cards played into battles that bring no Province result. Attacking, the bot played 277 hand cards, 202 of them (73%) in battles where it did not take the Province; Mendon,
  85 of 205 (41%). Defending, the bot played 263, 105 of them (40%) in battles where the Province was lost anyway; Mendon, 22 of 218 (10%). In all, 307 of the bot's 540 battle cards (57%)
  against 107 of his 423 (25%).
- When the card was played: 147 of the bot's 277 attacking cards (53%) went in while its unbowed Force there was not above the defenders' (Mendon 45 of 205, 22%), and 130 of those were in
  attacks that failed. Of its defending cards, 30 were played with the Province falling by 10 or more and then lost (Mendon 2).
- 40 bot battles in 34 games took three or more of its hand cards for no Province result; the largest took seven (`practice-20261117-121926`, turn 10, attacking).
- Limits: the outcome is known only afterwards, so some of these cards were reasonable when played; a card in a failed attack may still have destroyed a unit, which this count ignores; Force
  on paper ignores what either hand could still add.

Read as: he is right that the bot wastes cards, but the measured waste is mostly cards thrown into battles it then loses, attacking from behind or defending a Province that is already falling by
a wide margin, not cards played after the battle is won. Both belong to one question the bot does not ask: does this card change the result of this battle, and if not, what is it worth later?

## Not settled

- Battle action order (Q16) has a default and two exceptions, no test. More positions are needed before it can be encoded.
- The duel rules have no numbers yet: how close is "close", and how far behind is "lost whatever is added".
- The count of wasted cards judges by outcome. A fairer measure would ask, at each card, whether Hard's own search already expected the battle lost.
- Open from round 1: the model of which face-up card an opponent buys next; where the bot's hand goes from turn 6 (the count above is a first part of the answer); the held-out fifth is unread.
- None of these rules has been encoded or measured, and no design is chosen. Mendon decides when the interview is finished.
