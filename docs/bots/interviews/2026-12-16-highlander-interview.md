# Highlander interview, round 1, 2026-12-15/16 (issues #1556, #1560)

Step 3 of `docs/bots/HIGHLANDER_BRIEF.md`: Mendon interviewed on the loss patterns of the diagnosis (`docs/bots/experiments/2026-12-15-highlander-diagnosis.md`), one real position from his Hard games
for each. **Mendon's words are verbatim** (typos and voice-dictation slips included), quoted under "Mendon:". "Proposed" lines are what the assistant offered before he answered; "Read as" lines are the
assistant's interpretation, not his words. Nothing here is a confirmed ruling; it is design input for a practice bot, and the first encoding of a human's rule has lost games before (see the header of
`2026-11-07-planner-interview.md`).

Each position was shown as a screenshot of the native table. The images are not in the repository; any of them is reproduced with

    bash tools/bots/highlander/capture-positions.sh <game>.json <command index> <out dir>

which shows the recorded game just before that command, from the acting seat (its own hand face up, the other side's hidden cards hidden). Positions from the bot's seat therefore show the bot's hand,
which Mendon could not see during the game. "Hard" below is today's Hard with its full search, as recorded by `--filter highlander-extract`.

## Q1. Out-recruited: a Personality where Hard wants a Holding

`practice-20261209-115952-462.json`, command 24, seat 0 (Mendon, Shamate Keep) v The Temple of Death, turn 3, Dynasty. Provinces: Temple Fortress, The Quartermaster's Depot, Akodo Dairuko, Akodo
Kamina. Mendon bought Akodo Kamina; Hard would buy The Quartermaster's Depot. Proposed: from turn 3, the best affordable Personality before any Holding.

Mendon:

> Q1: whether to recruit a personality on the first turn or not is somewhat complex and dependant on the board state. In this case, I recruited akodo kamina because he's a tactician and can gain force bonuses by discarding cards. But also, I had the honor of the lion and brothers of the Great lake in my hand. The brothers of the Great lake give kamina enough of a force bonus that he can use his tactician ability to take a province if it is undefended. What's more, between the honour of the lion and the brothers of the Great lake, I have two bow abilities that are reusable. Having a 6-force tactician unit ready to go on the second turn with two static bow abilities is an excellent way to put pressure on an opponent. In order to defend against kamina with this follower, an opponent will need to have a specific set of cards or abilities and some likely that they will be able to recruit that ability on their first turn. It puts the opponent in a really difficult position of sacrificing their economy as well in order to have somebody to attempt to defend versus being at the mercy of one or more attacks by kamina. If I didn't have follower, other static force bonus, say satoshi's dual warfans, in my hand, I probably wouldn't recruit him so early. Additionally, if the opponent had a personality with an ability that countered that scenario, I might have waited longer to recruit him and preferred to develop the economy. The risk of recruiting fewer personalities than your opponent is that you have fewer static abilities that you can call on. Fewer static abilities necessitates more reliance on fate cards. And more reliance on fate cards depletes your fate hand more quickly, meaning that you'll have fewer options against your opponents in the mid to late game. There are a number of matches against the bot where, I would assess the turning point to be an attack where the bot destroys one of my provinces that is undefended and plays for five cards from its hand that don't move the needle on the battle at all because it was already one. After that battle, the paucity of cards in the bath hand is a real weakness that I exploit on a routine basis. If you haven't already done an analysis on how many cards I hold in my hand versus how many cards the bot holds in its hand, when I begin attacking the bot, it would be meritorious to do so. I suspect I'm much better at exploiting that advantage than the bot is.
>
> So in summary, I recruited Kamina because I sensed that he was an efficient threat to my opponent's provinces. Worth doing an analysis here, how many of my opponent's provinces was Kamina involved in destroying during this game? I bet it's more than one.

Checked (the 124 diagnosis games, position records):

- Kamina was in all four of Mendon's attacks that game and in three of the four Provinces destroyed (turns 7, 9, 11). His first attack, alone with the Brothers on turn 5, was 5 against 0: the
  Province held, Moto Miyu died defending, the Brothers were lost.
- Hands at the start of a turn, the 118 games the bot lost (Mendon / bot): turn 5, 7.7 / 7.7; turn 8, 6.6 / 5.3; turn 10, 5.6 / 4.0; turn 12, 5.1 / 3.1.
- When Mendon declares an attack (340 times) he holds 5.4 cards and the bot 5.1. When the bot declares (198 times) it holds 3.8 and he holds 6.4; it has at least as many cards as he does in 16% of
  its attacks. Cards leaving the attacker's hand between the declaration and the Dynasty phase: bot 1.5, Mendon 0.8.
- Not found: cards wasted on a won battle. In the 37 bot attacks where he assigned no defender its hand fell by 0.4 on average, by three or more twice, by five never. This does not count cards it
  attaches in the Action phase before attacking. Where the bot's cards go from turn 6 has not been traced.

### Rule 4 (the opponent's answer), workshopped

Proposed first: "if the opponent already has a card in play that stops that threat, it waits and builds economy."

Mendon:

> Rule 4 is vague and needs to be workshoped. Something that would give me pause about the scenario would be if my opponent had akodo michitsu in play or face up in their provinces because he can casually destroy the brothers of the Great lake and then its personality and personality. However, if my opponent had michitsu, I likely would have recruited Kamina defensively so you have to evaluate. Your opponent is already starting to push personalities into play that need to be defended against as well.

Then, to three follow-ups (keep the Follower in hand against Michitsu; does a face-up Province card count as one in play; how many opposing Personalities trigger a defensive recruit):

> One. I might attach it anyway. If my opponent decides to attack with michitsu, they would need to burn a sneak attack, a valuable card, in order to get to the dollars of the Great lake before they could get to michitsu. Defensively they have lots of utility.
>
> 2. That's good intuition. I also would be less worried about a personality face up in a province. If I can see that there is a different card that is much more desirable that my opponent is likely to purchase instead. This is an intuitive read based on players so is likely difficult to build model around, but I encourage you to try it.
>
> 3. Higher force personalities should generally trigger more urgency to get personalities to defend. Tacticians should probably be treated as having three to four force higher than their printed force with regard to the threat that they they present. If my opponent has a zero force shuginja out, even knowing that they might have some spells like in Grant force bonuses, I'm a lot less likely to be worried than if my opponent has an 8-force berserker out.

And on the threshold for "recruit a defender now":

> defensive urgency: Personality's threat force is: personality's force + potential force bonuses + potential province strength penalties > province strength. So, Togashi Hizumi should be interpreted as a standalone province threat on his own because he is 6 force and can reduce the province strength by 4, meaning he can destroy a 9 strength province on his own.

### Read as: buying rules

1. **Default is economy** only while the opponent has nothing to attack with: with no enabler in hand and no opposing threat, the Holding.
2. **Threat check.** A Personality is bought early when it, with the Followers, Items and static bonuses already in hand, would beat an undefended Province's Strength on its first attack.
3. **Repeatable abilities count.** A purchase is scored by the reusable abilities it turns on: its own, and those on hand cards that need a Personality. One-shot cards do not count.
4. **The opponent's answer.**
   - a. An answer is a card with a repeatable ability that removes what the threat depends on (Akodo Michitsu, "Battle: Target an enemy attachment: Destroy it", against a threat built on an
     attachment; a repeatable bow, send-home or destroy that can target the Personality against any threat). In play it counts in full.
   - b. An answer cancels the threat bonus (rules 2 and 5), not the purchase: the Personality is then judged as a defender.
   - c. Attachments are still attached when the unit will mostly defend (the defender acts first; the attacker needs a Sneak Attack to get there before the attachment is used). Held only when
     attacking into the unbowed answer.
   - d. A face-up answer in a Province counts by the chance the opponent buys it next turn, from their Gold and what else is face up. To be fitted on Mendon's purchases and tested on the held-out
     games; he expects this to be hard to model.
   - e. **Threat Force** of an opposing Personality = Force + potential Force bonuses (3 to 4 for a Tactician) + potential Province Strength penalties. Above a Province's Strength it is a
     standalone Province threat (Togashi Hizumi: 6 Force and -4 Strength takes a 9-Strength Province alone) and a defender is recruited now; below it, urgency rises with the Force. A 0-Force
     Shugenja barely counts.
5. **Pressure bonus.** The purchase is worth more when the opponent has no defender and must choose between economy and a defender.
6. **Static before Fate.** At similar cost, the purchase that adds abilities in play; recruit when behind in such Personalities.
7. **Hand as a resource.** No Fate card in a battle already won on paper; attack more readily when the opponent's hand is small.

## Q2. The exception: a Holding where Hard wants a Personality

`practice-20261203-140958-050.json`, command 19, seat 0 (Mendon, Kyuden Otomo) v The Towers of the Yogo, turn 3, Dynasty. One Kakita Nara in play; Provinces show Temple Fortress twice and a second
Kakita Nara. Mendon bought Temple Fortress; Hard would buy Kakita Nara. Proposed: the buying order follows the deck's win condition.

Mendon:

> Q2: My opponent has only one face down province and one face up personality with no personalities in play. I'm ahead on honor, I can't proclaim that other kakita Nara, but I can develop my economy and my honor engine. Temple Fortress is very good card for honor decks because it feeds the engine. I see the bot discard it all the time and I usually think, "That lucky for me". The other card I see get discarded is Suspicions in the crab deck when it's revealed using border keep. Suspicions is one of the most powerful dishonor engines in the game. Look at games where the bot lost by dishonor (or had very low honor when crab won by destruction), I would be surprised if Suspicions contributed less than 5 honor loss in all of those games. Since this crane deck is an honor deck almost exclusively, it's important to get those temple fortresses out and since the risk is low, that second temple fortress comes out. So, this purchase was contextual to both the deck's purpose and to the environment created by the opponent's play. In addition, the fate hand is strong with two dismissing the curs and Request authorization to provide good opportunities to defend with just one Kakita Nara. And, being the first to put a personality in play for a defensive deck is a real advantage because it means I can put attachments on her that make her a better defender, like home guard and the celestial sword. But, I won't be able to afford either of those if I don't build the economy.

And later:

> Q2: Sometimes discarding the temple fortress (or other holding/personality IS the right decision but the bot makes it very lightly, as it is, and needs to consider the context more closely. 3 temple fortresses in play, used preferentially every turn, can be the equivalent of a second proclaim action in a turn and really drive the honor victory. Other games, its financial inefficiency blocks getting crucial personalities in play to defend against an aggressive player/deck. So, the bot needs to have some flexibility to read the board state to make the decision.

Checked: the bot discarded Temple Fortress from a Province 23 times and bought it 12 times in the diagnosis games; it is its most-discarded card (next, Prosperous Village, 10). In the eight Yasuki
Palaces games of the diagnosis set, Suspicions took 4, 3, 1, 4 and twice 0 Honor from the bot in the six games where it lost any; over those games its losses were dishonorable deaths 72, Yasuki
Jekku 69, Yasuki Baiko 48, Scars of War 24, Bayushi Rentatsu 20, Suspicions 12. The held-out games are not counted. So his expectation of 5 or more a game is not met in these games.

Read as: cards that feed the deck's win condition are bought ahead of bodies when the opponent's board carries little risk, and are not discarded lightly; the same card is the wrong buy when it
blocks the Personalities needed against an aggressive deck. Defensive Fate cards in hand count as defence. A defensive deck's first Personality is worth more with the Gold to attach to it.

## Q3. Hopeless defences

`practice-20261202-103836-204.json`, command 65, seat 1 (bot, The Temple of Death) v Mendon's The Towers of the Yogo, turn 6. He attacks one Province with 13 Force; the bot's only unit is Moto
Ming-Gwok (4 Force), Province Strength 7, three Provinces left. It defended; the unit and the Province were destroyed. Hard does the same. Proposed: behind on paper, defend only if its hand closes
the gap or it is the last Province.

Mendon:

> Q3: Moto-Ming Gwok is as good as useless as a defender. I can't tell for certain but it looks like the Scorpion player can bow Moto Ming Gwok trivially with a personality or an attachment, reducing his contributed force to 0, even with an attached spell. Since the Swell of Strength is the only useful defending card and you can't attach the strength of the flood to Ming Gwok to send himself home after using the swell of strength, he's not a useful defender at all and committing him to die and lose the province likely dooms the unicorn player. On the other hand, putting the swell of strength and scouring flood on him the next turn and leveraging his cavalry trait means that he can counter attack and have a good chance of destroying a province by assigning somewhere with no defenders. In a game against the scorpion, a deck that has no followers (or very few) has to choose its battles very carefully because the towers of the yogo makes every personality a bow threat. With two provinces gone, Unicorn is probably already finished, especially with 3 contemplate the voids clogging its hand (which, by the way, the bot uses very poorly, often discarding a hand full of cards, it's unclear what it hopes to gain by doing so, it's best use in this deck is to attach most of its spells and only discard the remainder to redraw if it thinks the spells in hand are junk. Otherwise, use it as a "draw 4" when the hand is empty (or draw 3 when the hand is at 1 and the remainder is expensive/unaffordable) (or even draw 2 when the hand has cards that aren't great, but if they're free, just attach them first).

And later, on Q3 and Q8 together:

> Q3, Q8 on Defense, bow abilities on attackers need to be taken into context of the number of necessary defenders. So, a single defender might pass if it's just going to get bowed or destroyed straight away. However, in a larger army, each personality must be considered in light of its utility to the combat. A high force personality that is likely to be bowed might have an attachment with a useful ability that swings the battle, in which case, excluding that personality for likelihood of being targeted may be the wrong decision. It is also important to consider action order. Personalities that are vulnerable to being bowed/destroyed that have useful abilities should have those abilities prioritised over card play/other in play actions to make sure that their effects are utilized before they are removed from the battle context (except for abilities that move the personality to a battle such as Natsuki or mirumoto michi, those abilities should be reserved for if the personality is sent home and, if they have no effect while the personality is at a battle, should not be used and held as a contingency as the personality returning can sometimes swing the battle.

Read as:

- A lone defender's worth is its Force after the attacker's visible free bow and send-home abilities; near zero, it does not defend, and is valued for its counter-attack (more with Cavalry).
- In a larger army each Personality is judged by what it adds to the battle, including an attachment's ability, not excluded because it is a likely target.
- Action order: a vulnerable Personality's useful ability is used before card play. Abilities that move the Personality to a battle are held for when it has been sent home.
- Against a Stronghold that makes every Personality a bow threat, a deck with few Followers picks its battles.
- Card rule CR-6, Contemplate the Void: attach what can be attached first; then use it as a draw when the hand is empty or holds only unaffordable or poor cards.

## Q4. The final turn

`practice-20261203-143600-080.json`, command 194, seat 1 (bot, Steel Soul Dojo) v Mendon's Kyuden Otomo, turn 12. He has 42 Honor and two Provinces, 11 unbowed Force. The bot has eight unbowed
Personalities, 39 Force; it sent four (23 Force) at one Province and kept four home. The battle ended 0 against 5 and he won on Honor at the start of his turn. Hard does the same. Proposed: send
every unit at every Province it needs.

Mendon:

> Q4. If the opponent is going to win on the next turn, the bot must go all in on achieving a victory condition. That means, attacking all remaining provinces with sufficient force to destroy them. If the the bot cannot find a way to reduce province strength, boost its own force, and still have enough force to, at a minimum, destroy each province (in this case, do not factor in defending personalities), split force as equally as possible across the two provinces, taking into account printed battle actions and divvying them up between provinces where possible so that one battle isn't lopsided is the way to play it. If the bot cannot field a sufficiently powerful army to destroy all remaining provinces (with bonuses and penalties applied), then it may skip to the "quit game" sequence where it passes its dynasty phase and ends the game. Moreover, the bot should avoid bowing personalities on final turns during the action phase. So, pay costs, accept consequences that aren't personality destruction, but mostly avoid bowing personalities with force/battle abilities to commit them during the attack.

Read as: when the opponent wins next turn, attack every remaining Province; the sufficiency test is against Province Strength with bonuses and penalties, ignoring defenders; split as evenly as
possible and share the printed Battle actions between the battles; do not bow Personalities with Force or Battle abilities in the Action phase; if the Provinces cannot fall even undefended, pass
through to the end. This corrects the proposed rule, which did not say how to split.

## Q5. Passive

`practice-20261130-135218.json`, command 92, seat 1 (bot, Shinden Asahina) v Mendon's Yasuki Palaces, turn 9. The bot has 25 unbowed Force, most of it Followers on Asahina Yasutora; Mendon has 6
unbowed Force and seven cards in hand. The bot passed; Hard passes. Proposed: attack whenever ahead on paper, whatever the enemy hand.

Mendon:

> Q5: Why did the bot stuff asahina yasutora full of all those followers if it wasn't planning to attack with him every turn. Also, it's in a tough spot because the crab have two send home a whole unit abilities that require no card play (stronghold and imperial favor). If it had spent its money recruiting personalities instead, it could have spread those followers out and made defending more challenging for the crab. More personalities contributing force means that a defender has to find a way to remove all or most of them instead of just one dangerous unit, which means playing cards. A crab deck with a depleted hand is much more vulnerable than a crab deck with a hand because it has relatively low force personalities. If it can't act, it can't reduce the incoming threat. This is a very bad position for crane against a deck that has a static stronghold ability that sends an attacking unit home. Paired with Yasuki Tanamuri's reaction, it also means it will almost always be available and likely the first action in a battle that it plays. I don't think I could rescue the crane deck from the position it's gotten itself into.

Asked what he would do in the position itself:

> Q5: If you've got a bunch of personalities to recruit, saving it for one turn isn't the worst because you'll just lose honor sending him to attack this turn. However, recruiting a bunch of personalities, spreading out new attachments and attacking with everyone then puts the crab into a posture where they likely have to spend cards to defend, so saving him is reasonable. It's a tough call to advise such a losing position and probably doesn't matter much.

And, after the record was first written:

> Q5: recruiting personalities in favor of massively stacking attachments on a single personality is also useful. Consider how an ability that destroys a personality or unit regardless of its attachments will significantly disadvantage a position before putting more force than necessary on a personality. a 25 force asahina yutaka that gets destroyed could have been 3 personalities with 8ish force each in attachments. Individually, each of those units could threaten a province on their own. It makes sense to put attachments on a personality until they're able to destroy a province and, if facing a defender, to add one or two more for additional security, if affordable, but 25 force on a single unit is usually not a good idea (unless the personality has a powerful ability like, "will not be destroyed by opponent's card effects").

Read as, for attachments: attach to a Personality until its unit can destroy a Province alone, plus one or two more when a defender is expected and they are affordable; then start the next
Personality. More than that on one unit only when the Personality protects itself (cannot be destroyed by the opponent's card effects).

Read as: the proposed rule is not confirmed. The fault was upstream: against free whole-unit removal (a Stronghold or the Imperial Favor sending a unit home), Force is spread over several
Personalities so the defender must spend cards; one stacked unit is the wrong shape. In the position itself, waiting a turn to recruit and spread is reasonable.

## Q6. The Honor race

`practice-20261203-094850-297.json`, command 147, seat 1 (bot, Plains of the Maiden) v Mendon's Kyuden Otomo, turn 10. He has 29 Honor and 11 unbowed Force; the bot has 24 Honor and 16 unbowed
Force of Cavalry. The bot passed; Hard passes; he won on Honor on turn 13. Proposed: attack every turn once the opponent is three turns or fewer from 40.

Mendon:

> Q6: The unicorn can use attacking to get ahead of the crane in honor. It's not clear if they can actually win because 4 cards in hand, asahina munefusa, and the imperial favor tokens mean that crane can send 2 personalties away trivially. However, if the bot calculates that the other player has a superior honor engine, attack it must! This includes the honor the crane receives from using munefusa. If you can't neutralize him (by, say, using a card that bows him with a sneak attack) the bot will have to assume that the crane will get to use his ability and earn the honor. Even still, if you're coming up short on your own honor engine vs another honor deck, you have to play like you're a destruction deck. Given Makoto's reusable duel ability, chi, and duelist keyword, he's likely to plow through unicorn personalities. Worth noting that the bot always focuses twice and then strikes. That's not a particularly good tactic as a personality that focuses 3 times against a personality that focuses 2 times had a real advantage. Instead, the bot should make some guesses about the values of focused cards. So, take a weighted average of focus values based on cards that have been played (netting out the cards that are in the discard pile) and assume that focuses from the top of the deck are equivalent to the weighed average FV. Cards focused from the hand should be assumed to be higher than the weighted average (round up to the nearest .5 FV). Then if it thinks it will win, regardless of focused cards, it should strike. Otherwise, it should continue focusing. On the flip side, if it is so far behind that it cannot make up the assumed difference based on its own weighted average FV (or actually focused cards from its hand) it should strike. The ONLY time a bot should continue focusing regardless is if the opponent is focusing entirely out of its own hand. So, if the opponent focuses from its hand, the bot should focus from its deck (or focus using cards in hand it cannot play, such as limited/open/attachments it cannot use a battle equip ability on) to see if the opponent will continue focusing from their hand. An inferior human opponent may focus away good battle actions from its hand rather than take a chance from its fate deck. Exploit that.

And later:

> Honor Race: If it is behind and cannot achieve a lead, it plays as a military deck until it is ahead and it will be difficult to be caught, in which case, it can play as either military or honor (but shouldn't neglect the honor).
>
> Highlander may never see what an opponent has actually focused, it may only use the calculation to make decisions.
>
> Q6: Yes. Or, "Opponent begins its turn with 40 honor one turn sooner" because that's the actual win condition, it's the straighten phase with 40 that matters.

Read as:

- The two Honor engines are compared by the turn on which each player would begin a turn with 40 Honor, counting gains the bot cannot stop (Asahina Munefusa's ability unless he is neutralised).
  Behind by a turn or more, it plays as a military deck until it is ahead and hard to catch; then either, without neglecting Honor.
- Duels: no fixed "focus twice, then strike". Estimate the value of each face-down focus from the average Focus Value of the deck it came from (deck focuses at the average, hand focuses above it,
  rounded up to the nearest half). Strike when it wins on that estimate, or when it cannot catch up on its own; otherwise keep focusing. Keep focusing regardless only while the opponent focuses
  entirely from hand, and then from its own deck or with hand cards it cannot play. It never looks at what the opponent actually focused.

## Q7. Splitting an attack

`practice-20261124-111309.json`, command 129, seat 0 (Mendon, Koshin Keep) v The Aerie, turn 10. The bot has two Provinces and one defender, Kakita Gonji (2 Force). Mendon split five Personalities
across both Provinces, took both (11 and 15 against 0) and won; Hard would send two units at one. Proposed: attack every Province it beats on paper with all defenders counted against each.

Mendon:

> Q7: Context here matters. The mantis have a virtually unsurmountable advantage against the crane. Kakita Gonji cannot destroy provinces, so there is no threat of reprisal (and, even if there is, a single personality cannot destroy more than one province). So, the question to ask is, can I destroy more than one province this turn? Gonji can duel someone and I don't have a sneak attack (though I do have Naval), so can I produce a couple of armies that are likely able to destroy a province even if Gonji can do something in defence? In which case, I'll split them and attack multiples. I think, here, I have multiple naval actions that can shoot Gonji, so I'm not even thinking about him as a real defender. And, either way, an all in on one province can only destroy one province. If I split my forces and Gonji defends one successfully and is destroyed, then the crane only has whatever is in that face down province to defend with vs the 3 personalities I'm likely to bring out to add to my army for the next turn. attrition of opponent personalities IS valuable on its own. In a good scenario, I destroy both provinces and win immediately. If crane had more personalities and more good defensive options, i'd be more inclined to go for the safe one province knowing that if crane countered, I could just let them run past and, while bowed, I could claim an easy victory. There are a number of games where the bot attacked me when I had more one province left and I simply didn't defend it because then I was able to attack their remaining  province(s) and face only the personalities they'd recruited that turn, if any, which are usually weaker for having no attachments. I don't think that behavior from the bot changed the outcome of many/any games but it definitely made it easier for me to achieve the victory.

And later:

> Attacking. Reprisal can be okay. If I can split and take 2 provinces but lose one province to reprisal, I will take that trade almost all the time. So, sometimes the bot should evaluate that losing a province to a reprisal is okay because it can simply win the game by taking another two provinces. Even if I only get one more province on the next attack, so long as they opponent can't destroy 3 of my provinces and win outright, leaving an opponent at 1 province to my 2 or 3 is a very strong position to be in.

Read as: the question is whether more than one Province can fall this turn. Split when each army should win after the defender's visible actions; take the safe single Province when the defender has
more Personalities and better options. Destroying defenders has value on its own. Reprisal is weighed as a trade in Provinces, not avoided: two for one is taken almost always, provided the opponent
cannot take enough Provinces to win outright. Before attacking, the bot also counts what the defender takes back while its attackers are bowed if the defender simply does not defend.

## Q8. Nothing to defend with

`practice-20261129-163147.json`, command 71, seat 1 (bot, The Aerie) v Mendon's The Temple of Death, turn 7. The bot has two Provinces, Doji Shigeyuki (6) and Kakita Tadanobu (4); Mendon has four
Provinces, Moto Miyu (10) and Iuchi Yupadi (4) unbowed at home and eight cards. The bot attacked with both and took an undefended Province; on his turn he took its last two Provinces undefended.
Hard does the same. Proposed: on two Provinces or fewer, attack only with Force not needed at home.

Mendon:

> Q8: We just discussed this. Actually, the hand it's holding is pretty impressive defensively. Fear me, a stain cleansed, steel on steel, retribution. I could have done a lot with this hand. I don't know if I could have rescued the position but I could have made it ugly for unicorn. The game is likely lost already because two provinces against 4 at 9 honor (so very far away from an honor victory) is just too difficult to overcome. However, this ended the game prematurely. Forcing the unicorn player to lose good personalities to the steel on steel and a stain cleansed coupled with retribution might have leveled the playing field enough for Crane to get a temporary advantage. If it can then destroy a second province, it can level the dynasty output of the two decks and play for a longer game with destruction or honor still on the table. As it stands, attacking is absolutely the wrong call here because it needs an infantry defender for each province. The unicorn player should probably sit back and out recruit the crane as hard as possible to be able to overwhelm it. But, if I were playing it, I'd declare attacks routinely to see how infantry defenders are positioned, then consider whether or not to send my cavalry at a province to see if I could bait it into leaving a province undefended or under-defended. Retribution isn't particularly scary (if you know/assume the opponent is holding it) if you have the advantage  and commit no attackers.

Read as: on few Provinces it keeps an Infantry defender for each Province before attacking at all, and a strong defensive hand is a reason to defend and prolong the game. For the side with
Cavalry and the lead: declare attacks routinely to see where the Infantry defenders go, then decide whether to commit the Cavalry.

## Not settled

- Whether to hold a further round of positions (duels; defending from a strong hand; declining to defend so as to counter-attack) before the design is chosen. Mendon decides.
- The model of which face-up card an opponent buys next (rule 4d) is unbuilt and unmeasured.
- Where the bot's hand goes from turn 6 is not traced.
- None of these rules has been encoded or measured. The held-out fifth of the games remains unread.
