# Highlander interview, round 3, 2026-12-16 (issue #1564)

Third round of step 3 of `docs/bots/HIGHLANDER_BRIEF.md`, after `2026-12-16-highlander-interview.md` and `2026-12-16-highlander-interview-round2.md`. It opens with Mendon's follow-ups to round 2 and then
covers eight positions on spending cards in battle, taken from four games. The conventions are unchanged. **Mendon's words are verbatim** under "Mendon:". "Proposed" lines are what the assistant
offered before he answered, "Read as" lines are the assistant's interpretation, and nothing here is a confirmed ruling. Screenshots are reproduced with
`tools/bots/highlander/capture-positions.sh`; positions from the bot's seat show the bot's hand. "Hard" is today's Hard with its full search.

## Follow-ups to round 2

Mendon:

> q11, if the bot is going to lose the battle and can play cards or actions to destroy an opponent's attachments or personalities, it is generally worth it to do so to attempt to reduce the surviving army by as much as possible.
>
> q14: this is nuanced, sometimes more defenders is better. Consider a situation where scorpion has many bows. a strong costed hand isn't necessarily better than having more personalities out from a battle sequencing perspective. So, there needs to be a contextual assessment about which course to pursue.
>
> q10: confirmed, from my perspective as mitsuru.
>
> q16: can be tested in the arena and in the subsequent batches I will play. You can make a note that more player examples can be added to this later to make it more robust. I don't always get it right but I often do okay.
>
> In duels: lost is "no focus I can make can bring the focus + duel stat to meet or exceed the expected value of the opponent's current focused cards + duel stat". Outright won is, "I am >5 ahead in expected value beyond the opponent in the aforementioned scenario. Everything else has to be probabilistic. I'd probably strike at a 75% probability of winning if I were playing a dueling deck (crane dominance) and be willing to strike closer to 50% as a non-dueling deck. Otherwise, keep focusing.
>
> A fairer waste count? If the bot is winning the battle and destroying the province, unless something the opponent can do can alter that dramatically (a duel, send home, personality destruction, etc...) it's worth passing to force the opponent to act in order to swing the battle. This is less true when opposed and very true when unopposed.

Read as:

- Q11, the other side of the waste rule: in a battle it will lose, cards and actions that destroy the opponent's Personalities or attachments are worth playing, to shrink the army that survives.
- Q14 is not a rule. Gold for an expensive hand against more Personalities is decided in context; against a deck with many bows, more Personalities can be worth more than the hand, because
  each is another action in the battle.
- Q10 is confirmed as read (his first sentences were his own side of the duel).
- Q16 (battle action order) is to be tested in the arena and against his later games; further examples from his play may be added to these records.
- Duel thresholds, with focus plus the duelling stat on each side and the opponent's side taken as an expected value: **lost** when no focus available can bring the total up to the opponent's
  expected total; **won outright** when more than 5 ahead of it. Between the two it is a probability: strike at about 75% to win with a duelling deck, nearer 50% with a non-duelling deck,
  otherwise keep focusing.
- When winning the battle and taking the Province, pass and make the opponent act, unless the opponent has something that could change the result sharply (a duel, a send-home, a destruction).
  This holds most strongly when unopposed.

## Q17. Two Personalities against five, and the whole hand goes in

`practice-20261209-092756-152.json`, command 52, seat 1 (bot, Plains of the Maiden) v Mendon's The Towers of the Yogo, turn 7. The bot has two Utaku Eun-ju (11 Force), 9 Honor and six cards: Two-Fold
Virtue three times, Sneak Attack, Surety of Purpose, Preserving Beauty. Mendon has five Personalities, 1 Honor and eight cards; he defended with four (15 Force) at Strength 7. The bot attacked
and played all six cards; Hard declares the same attack. The battle ended 0 against 0 with every unit bowed, and the tie destroyed his four Personalities and its two. The bot gained 12 Honor
from the attack and its cards. He won on turn 14. Options: A, a good attack for an Honor deck; B, a bad attack, it emptied hand and board for a Province it could not take; C, the attack and the
Honor cards were fine, the three Two-Fold Virtues were the waste. Proposed: B.

Mendon:

> Q17: A. destroying 4 scorpion personalities for 2 unicorn isn't a terrible trade. being low on cards is dangerous, so would need to prioritize defense and honor sprinting after that tie. If I had 3 2-fold virtue and surety of purpose, I'd reasonably think I might win that battle, too. Seems like a fair gamble. Sometimes you gamble badly and a fighting to a draw isn't the worst thing to happen.

Read as: this corrects the proposed rule. An outnumbered attack that spends the hand is a fair gamble when the hand gives a real chance of winning the battle, and a draw that trades two
Personalities for four is acceptable. The cost is afterwards: with an empty hand it must put defence and the Honor race first. This battle counts as "cards for no Province result" in the round
2 recount, which shows the limit of that count.

## Q18. Passing with the battle in hand

Same game, command 67, seat 0 (Mendon). Defending, one unit unbowed (3 Force), three bowed, eight cards. Both Utaku Eun-ju are bowed; the bot holds three cards he could not see. He passed; Hard
would play Revenge on Chrysanthemum Blossom, performed by Shosuro Koshiba. The bot then made three copies of Eun-ju and he bowed each (Revenge, Brawl, Shosuro Koshiba). Options: A, ahead 3 to
0, pass and keep every answer; B, Revenge had no target worth the card yet; C, something else, or the tie was a mistake. Proposed: A.

Mendon:

> Q18: A. At this point, I'm already going to destroy the chrysanthemum blossom which has no abilities in battle, so bowing it would make the bot lose the battle because it wouldn't have all the necessary bows to tie. I couldn't have known that, which is why I tend to be conservative on hand cards, you never know when you'll run out of actions before your opponent.

Read as: ahead on paper, it passes and keeps its answers for what the opponent adds. An answer is not spent on a card that will be destroyed anyway and has no battle ability. Hard's Revenge
would have left him one bow short for the three copies. The general reason he gives for holding hand cards: a battle can be lost by running out of actions before the opponent does.

## Q19. Ahead 13 to 10, five cards on the last defender

`practice-20261117-121926.json`, command 143, seat 1 (bot, Steel Soul Dojo) v Mendon's Kyuden Otomo, turn 10. Three unbowed attackers with 13 Force against Kakita Nara alone (2 Force) at Strength 8.
The bot played Overcome Adversity twice, Strength in Terror twice and A Paragon's Strength, all on Nara, then Murderous Intent; Hard starts the same way. He bowed Daigotsu Yutaka with The
Shadow Court and sent Daigotsu Matsuda home with Sheathing the Sword. The battle ended 3 against 0, the Province held, Nara died, and the bot went from five cards to one. Options: A, pass and
make him act; B, one card to put Nara at 0 Force, the other four wasted; C, killing the last defender is worth cards, but one Ranged Attack, not five cards. Proposed: A, then B.

Mendon:

> q19: C. None of those cards changed the outcome of the battle from winning to destroying. Why play them? The bot should be able to do the math to decide if it can move the outcome and play cards to do so. If playing the card doesn't change the outcome (and this should be taken wholistically across all actions necessary to be played to achieve the outcome) then it shouldn't play the actions. I feel like the bot sometimes gave force penalties to bowed personalities, as well, that wouldn't contribute to the battle resolution and never played an action that straightened them. That's a waste and the bot shouldn't do that. Killing Nara early would have been a good option instead of reducing her force. Almost always, eliminating a defender so that an army is unopposed is a strong option for getting to a destroyed province.

Read as: a card is played only if it changes the result of the battle, and the test is made over the whole sequence of actions needed to reach that result, not card by card. Force penalties on a
Personality that is bowed, or already at 0, change nothing. Destroying the last defender early, so the army is unopposed, is almost always the strong line. Not checked: how often the bot puts a
Force penalty on a bowed Personality. The position records hold Force and bowed state per unit but not unit names, so the extractor would need extending. In this battle three of the five cards
were Force reductions on Nara after she was at 0.

## Q20. A Ring focused from hand in a duel

`practice-20261206-174344-167.json`, command 87, seat 1 (bot, Pillars of Virtue) v Mendon's The Aerie, turn 9. He attacks with 9 Force; The Aerie has Doji Genshin duel Togashi Rikyou (the loser is
bowed and dishonoured). The bot defends with 15 Force at Strength 7; Rikyou has 5 of it. It focused Ring of Air and then Introspection from hand and struck, as Hard does, and lost the duel.
It ended the battle with no cards and lost the Province 12 against 0. Options: A, no hand focus, losing this duel does not lose the battle; B, a hand focus is fine, the mistake was which
cards; C, it should focus from hand, each lost duel makes the next worse. Proposed: A.

Mendon:

> Q20. Hard call. I don't think the bot focused wrong here. winning that duel is very valuable. Losing it hurts. There are ways to get rings back into the hand, so that wasn't a bad call at all. I think the only problem is that the ring of air could have solved the bow effect of the aerie, so it wasn't a great use of the ring.

Read as: this corrects the proposed rule. Focusing from hand was right, because the duel mattered. A Ring is not excluded as a focus, since Rings can return to hand. The fault was the choice of
card: Ring of Air had a better use in the same battle, against the bow from The Aerie. With Q19: a card is worth playing when it changes the result, and among its uses it goes where it
changes the most.

## Q21. A hand card before an ability in play (his attack on the last Province)

`practice-20261208-185754-408.json`, command 182, seat 0 (Mendon, Kyuden Kitsune) v Koshin Keep, turn 11. He attacks the bot's last Province with six units, 55 Force, against three units, 31 Force,
Strength 7; the bot has Reconnaissance and had just destroyed Moto Gunso with Ranged Attacks. He played Gripped by Terror on Tsuruchi Yashiro, performed by Thunder Dragon. The bot's choice
was Thunder Dragon's granted bow on Tsuruchi Yashiro; its search ran over the time limit there, so that is its fallback choice. Options: A, its Ranged Attacks were killing performers, so the
hand card goes first; B, the Force swing now, the bow kept for later; C, something else. Proposed: A.

Mendon:

> Q: 21 the bot's choice is correct because it removes a ranged attack from the board and straightening allows a response to bow it again because of how many bows are on the table in favor of kyuden kitsune. at 55 Force against 31 and 2x the units, I was confident that I was going to win that battle and was playing in a lazy/sloppy way. Each personality was well protected from ranged attacks and I could just bow cards left and right with the thunder dragon's ability, so I was comfortably in the lead. Probably not a good idea to use this battle as an exemplar of good play. Though, it is possible that, with a clan standard in play, I was in a position to boost many of my personalities above 6 force, meaning that mantis would need to play several cards that allow them to shoot past followers and then multiply the ranged attack in order to kill any personalities. So, if those cards hadn't been played, this would be prudent but I can't guarantee that it wasn't just sloppy play.

Read as: the bot's choice was right and his was loose play from a comfortable lead. Bowing the Personality that holds a Ranged Attack removes that attack, and with many bows on his side a
straighten can be answered with another bow. **This battle is not to be used as an example of his good play.** The proposed rule is not supported by this position.

## Q22. Two abilities in play on the same target

`practice-20261117-121926.json`, command 139, seat 0 (Mendon), turn 10. He defends with Kakita Nara and Doji Dainagon, 13 Force, against six attackers with 31. He used Home Guard (bow a card without
attachments, gain 2 Honor) on Daigotsu Miki; Hard would use The Shadow Court, performed by Kakita Nara, on the same target. Options: A, the narrower ability first; B, the one that also gains
Honor first; C, The Shadow Court needs Nara as performer and was kept until he saw what the bot did to her. Proposed: A.

Mendon:

> Q22: A, B, and C Home Guard is in play and subject to things that kill followers and destroy attachments. 100% would use that first then respond with something like the shadow court if I were at risk of losing all my defending personalities.

Read as: all three reasons, and a fourth that orders them. The ability on the more fragile card goes first: a Follower can be destroyed by anything that kills Followers or attachments, so
its ability is used before it is lost. The ability that is safe for now is held as the response to a threat to his defenders.

## Q23. Sheathing the Sword before Asahina Munefusa

Same game, command 148, seat 0 (Mendon). Kakita Nara, his last defender, is at 0 Force after four of the bot's cards. He played Sheathing the Sword from hand, performed by Nara, to move Daigotsu
Matsuda home and gain 1 Honor; Hard would use Asahina Munefusa's ability in play on the same target. The bot's next action destroyed Nara. Options: A, Nara was about to die and the card
needs a performer; B, for the Honor; C, Munefusa's ability was worth more later. Proposed: A.

Mendon:

> Q23: Looks like a mis-play on my part. Munefusa should go first, especially because they gain the same honor.

Read as: his mistake, and Hard was right. With the same effect and the same Honor, the ability in play goes before the hand card. The proposed rule (play a hand card while its threatened
performer can still perform) is not supported here; his Q16 statement of that exception stands only as he stated it.

## Q24. Destroy or bow

`practice-20261208-185754-408.json`, command 186, seat 0 (Mendon), turn 11, the same attack as Q21, two cards in hand. He played Fury of a Mob (his army has more units; bow two Nonhumans) to destroy
Yoritomo Nakoshi's unit; Hard would bow Tsuruchi House Guard with Incite the Phantoms. He took the Province 38 against 0 and won the game. Options: A, its condition could stop being true;
B, remove the most dangerous performer first; C, destroying is simply better than bowing. Proposed: A, then B.

Mendon:

> Q24: B and C. Also, this is clearly the last turn of the game, so I don't need to think about winning honor in battle resolution. Destroying Nakoshi was expedient. Unbowed performers can cause problems, if you can destroy an entire big bad unit, do so. Think about that 25 force Asahina Yasutora, so much gold for followers and foregone recruitment only to lose his entire unit to two bowing spirits? That's a pretty powerful move. Here, Nakoshi has a very high force and after Fury of a Mob is just gone. It dramatically changes the entire dynamic of the battle.

Read as: destroying a whole large unit beats bowing something, and the target is the unbowed performer that can still cause trouble; removing a high-Force unit changes the battle. On the
last turn of the game Honor from battle resolution does not count. He did not take the proposed reason (use an action before its condition can be removed). Note that this is the battle he
calls sloppy in Q21; this answer is given as a principle, with the Yasutora game of rounds 1 and 2 as its other example.

## Where the three rounds stand on cards in battle

Read from Q11, the follow-ups and Q17 to Q24 together; the assistant's summary, not Mendon's words:

1. A card is played when it changes the result of the battle, judged over the whole line of actions needed, and it goes to the use that changes most.
2. Ahead and taking the Province: pass, and answer what the opponent adds. Keep answers; a battle can be lost by running out of actions first.
3. Losing: cards that destroy Personalities or attachments are still worth it, to shrink the surviving army.
4. An attack against the odds is a fair gamble when the hand gives a real chance, and a draw that trades well is acceptable; afterwards the empty hand means defence and Honor first.
5. Order: abilities in play before hand cards when the effect is the same; the ability on the more fragile card first; destroy a whole dangerous unit in preference to bowing.

### Amendment to point 4 (Mendon, after reading the summary)

Mendon:

> 4, or recuperate hand cards and prioritize draws from things like clan aligned draws (e.g., quartermaster's depot), ring of the void, contemplate the void, travelling peddler, etc... abilities on personalities that allow card draw.
>
> THen begin the architecture brief

Read as: after an attack that empties the hand, the choice is defence and Honor first, or rebuilding the hand: draw sources come first (Holdings that draw for the Clan, Ring of the Void,
Contemplate the Void, Traveling Peddler, Personalities whose abilities draw). The architecture brief is `docs/bots/HIGHLANDER_ARCHITECTURE.md`.

## Not settled

- Battle action order is to be tested in the arena and against his later games; two of the four order positions here were, by his account, his own loose play or mistake (Q21, Q23).
- Q14 (Gold for the hand or more Personalities) has no test; it is contextual.
- Not measured: Force penalties on bowed Personalities; a waste count that uses rule 1 instead of the battle's outcome. Q17 shows the outcome count of round 2 overstates the waste.
- Open from earlier rounds: the model of which face-up card an opponent buys next; the held-out fifth is unread.
- None of these rules has been encoded or measured, and no design is chosen. Mendon decides when the interview is finished.
