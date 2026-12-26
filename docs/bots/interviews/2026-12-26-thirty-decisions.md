# Thirty decisions: Mendon's answers, 2026-12-26 (issue #1691)

Mendon answered all thirty questions of `docs/bots/REQUESTS_FOR_MENDON.md`. The conventions of the earlier rounds hold: **Mendon's words are verbatim** under "Mendon:", "Read as" lines are the
assistant's interpretation, and nothing here is a confirmed ruling. He is seat 0 throughout. Province numbers in the questions start at 1; in the test output they start at 0.

The answers are decision tests T1 to T30 in `docs/bots/highlander/decisions.json` (`--filter highlander-decisions`). T5 and T10 are tested one command earlier than asked, because his answer is
about that step.

## Result: today's Highlander makes his move in 8 of 30

| Arm | Agrees | Which |
| --- | --- | --- |
| `highlander` (with the final-turn, discard and card rules) | 8 of 30 | T2, T5, T9, T18, T20, T21, T25, T27 |
| `hard` (Conan) | 8 of 30 | the same eight; the two bots make the same move at all thirty |

**This is not a measure of strength.** The questions were picked where a searching bot and the human-like Proxy disagreed most, so a low score is expected. It shows where the difference lies.

### He stays home, the bot attacks

At the eleven positions about whether to attack (T1, T4, T8, T10, T14, T20, T21, T23, T24, T25, T27) Mendon attacks at two. Highlander attacks at nine, and each time it sends units: a lone
Personality at T1, T8, T14 and T24, more at the others.

One cause is in the code. The attack search (`PlanAttack`) stops at the end of the bot's own attack, so "no attack" scores 0.0 every time and the counter-attack is never seen. His T3 answer asks
for that calculation: how many Provinces can the opponent destroy in return?

`lkFar` plays the attack through the opponent's next attack and exists already, switched off. Tried here with `lkAny`, and with `hlDuel` for the duels:

| Positions | Highlander | With `lkFar,lkAny,hlDuel` |
| --- | --- | --- |
| 16 on attacking (T1, T3, T4, T8, T10, T13, T14, T19 to T25, T27, T30) | 4 | 6: gains T4, T14, T30, loses T21 |
| 4 on duels (T6, T7, T17, T18) | 1 | 0: loses T18 by focusing with the Celestial Sword |

So the short look-ahead explains part of the gap and not most of it. A likely second cause, not tested: the opponent inside the playouts is the Contender, which defends and answers less well than a
person, so a lone attacker looks safe. In November `lkFar` measured +12 games on Conan while it was in development (29 to 17, p = 0.10) at about five times the thinking
(`docs/bots/experiments/2026-11-10-conan-vs-contender.md`, block 8100), and was set aside when the work turned to rules.

### Patterns in the answers

The assistant's summary, not Mendon's words. Each is a candidate rule; none is encoded or measured.

1. **An attack needs a reason:** a Province that can be taken, a key Personality that can be destroyed, or cards drained from the defender's hand. Otherwise the units stay home as defenders and
   performers (T1, T4, T8, T10, T14, T20, T23; the reasons to attack are T13, T25, T27).
2. **Estimate the counter-attack first,** counting the Personalities that can still be recruited (T3, T10, T23, T30).
3. **Cavalry waits.** Declare, assign little or no Infantry, read the defence, then place the Cavalry (T3, T19, T22). Highlander assigns Cavalry in the Infantry step at all three.
4. **Read the face-up cards in both sides' Provinces** when choosing whether and where to attack (T10, T13, T30).
5. **In a duel, spend by the odds and by the card's other use.** A lost duel gets no more cards; a card that disables a Personality or pays every turn is never a focus (T6, T7, T17, T18).
6. **Spend nothing on a won battle or a good trade** (T12, T26). Highlander played a card at both.
7. **The Favor and abilities in play protect the Personality the deck depends on** (T9, T28, T29).
8. **A turn is all attack or all economy,** not half of each (T20).

Compared with what he played in these games, some answers are new choices (for example T9, T17, T18, T29). The questions asked for his best play now.

## The answers

### T1. Turn 10 · Declare attack · Honor 4/9 · Provinces 4/4

`practice-20261130-135218.json`, command 106. A: Declare an attack. B: Pass. C: another line.

Mendon: **B**

Read as: no attack. He gave no reason.

### T2. Turn 7 · Assign defenders · Honor 19/4 · Provinces 4/4

`practice-20261202-100442-335.json`, command 85. A: Use Chrysanthemum Blossom. B: Decline the reaction. C: another line.

Mendon: **A**

> Always use Chrysanthemum Blossom.

Read as: the reaction is always taken.

### T3. Turn 11 · Assign infantry · Honor 14/3 · Provinces 4/2

`practice-20261129-203825.json`, command 173. A: Attack with Moto Rani at P4, Iuchi Yupadi at P4, Moto Ming-Gwok at P4, Iuchi Shunshi at P4, Moto Shunsuke at P4, Ancestor Spirit at P4, Ancestor Spirit at P4. B: Attack with Moto Rani at P2. C: another line.

Mendon: **C**

> Assign the lion ancestors one to each province to force scorpion to defend. Then, commit all cavalry personalities to the province that scorpion defends most heavily. Right now, unicorn has an overwhelming advantage in printed actions and personalities and provinces. I would bet the 4 cards in hand + spells attached would enable me as unicorn to defeat all four of the scorpion personalities and, likely, still take a province. If Scorpion divides its defenders, pushing all cavalry against the two most powerful defenders means that Scorpion has no ability to destroy enough provinces in a counterattack to win. The unicorn position is overwhelmingly winning and can push hard against Scorpion because Scorpionsimply doesn't have enough counter attack potential to win before unicorn does.
>
> There is a math that a bot needs to perform regarding estimating how many provinces an opponent can destroy in a counter attack. In this case, the scorpion deck, even with 6 cards, likely can't destroy all 4 provinces even if it attaches powerful attachments to its personalities because dynasty phase unicorn recruits will be sufficient to defend at least 1-2 provinces (also, that 0 force ninja has a LONG way to go to being a province level threat). So, Unicorn can do whatever it wants as long as it doesn't lose roughly 2/3 of its army to the scorpion through poor play.

Read as: stretch first, strike second. The two created Infantry go to different Provinces so the opponent must divide its defence, and the Cavalry is placed after the defence is seen. Before committing, estimate how many Provinces the opponent could destroy in a counter-attack, counting the Personalities that can still be recruited. If it cannot win from there, press.

### T4. Turn 13 · Declare attack · Honor 5/-19 · Provinces 3/4

`practice-20261130-202944.json`, command 247. A: Pass. B: Declare an attack. C: another line.

Mendon: **A**

> Don't attack. Crab doesn't have enough force to win with attacks at this point and not defending risks Mantis attacking and winning. It's unlikely that Mantis can win on attacks with only 2 cards in their hand but why risk it when sitting back and using hand cards defensively will both save provinces and guarantee that mantis goes below the -20 threshold? Safe bet is to go to dynasty and recruit everything possible, suspicions, Jekku and Tono will do the trick next turn, if an incoming attack and relentless conviction/summoned to justice don't do it first.

Read as: no attack that cannot win when staying home wins anyway.

### T5. Turn 16 · Assign cavalry · Honor 41/24 · Provinces 4/4

`practice-20261212-142937-974.json`, command 207. A: Defend with Isawa Kojiro at P1. B: Pass. C: another line.

Mendon: **C**

> Why were there no infantry defenders assigned? This is a huge miss on Phoenix's part. Likely, defend hard against the army at Province 1. Even if they have 4 duel hands, all in against that army is virtually guaranteed to destroy it as long as you target down the personalities (start with highest chi first) with  a preference for bowing over sending home because you want to destroy that army. Then, a big counter attack could destroy 3 or even all 4 provinces without fear of losing to the remaining forces. This is Phoenix's game to lose and not assigning infantry was an enormous fumble.

Read as: the fault is one step earlier: no Infantry was assigned. When the defence can destroy the attacking army, defend with everything, bow in preference to sending home, start with the highest Chi, and then counter-attack. The test is therefore on the Infantry step (command 206).

### T6. Turn 10 · Duel · Honor 3/18 · Provinces 4/3 · Yoshitada challenges Ishibashi. First focus.

`practice-20261210-102540-774.json`, command 153. A: Focus from the deck. B: Focus with Revenge. C: another line.

Mendon: **C**

> Focus with Strength of the Spider and then strike to delay the effects of the duel. Unlikely to win, don't burn fate cards to duels you can't win, just accept the consequence (or, in this case, evade it) and move on. Attacking dueling decks needs to basically assume you'll lose some duels to it. You need to neutralize the duelists systematically until they can't duel anymore and still have an army left to destroy them with.

Read as: a duel that cannot be won gets one focus that softens the result and then a strike, not more cards.

### T7. Turn 9 · Duel · Honor 13/1 · Provinces 4/4 · Mitsuru challenges Rentatsu. Crab has focused once.

`practice-20261206-181003-298.json`, command 97. A: Focus with Discovering a Conspiracy. B: Focus from the deck. C: another line.

Mendon: **B**

> I have no fear of losing this duel as long as I don't strike. If I've seen their focus values and know they're not all high, I MIGHT focuse 3 times and strike on their 4th because losing a duel as a duelling deck is basically the worst possible outcome. If they're focusing from their deck, I would probably risk striking after two focuses because I'm confident that I can force an advantage on the duelist ability. Discovering a conspiracy isn't a good focus once you're already in battle because it's an incredibly powerful card for disabling an enemy personality.

Read as: a duelling deck keeps focusing until it is confident. A card that can disable a Personality in the battle is not a focus.

### T8. Turn 8 · Declare attack · Honor 4/12 · Provinces 4/4

`practice-20261126-083205.json`, command 71. A: Pass. B: Declare an attack. C: another line.

Mendon: **A**

> There's nothing to be gained from an attack. You can't destroy a province and will have fewere courtiers to use hand cards if defending. Sit back, recruit more Jekku/Tono personalities that are the engine of dishonor in this deck. Lion are in trouble if they attack because relentless conviction immediately nerfs the big stacked dishonored personality and then you whittle down the rest with other cards/abilities.

Read as: no attack when no Province can be taken and the attackers are the defence's performers.

### T9. Turn 14 · Battle · Honor 2/20 · Provinces 4/2

`practice-20261124-131438.json`, command 201. A: Use Yasuki Palaces targeting Hida Yamadera. B: Pass all battles. C: another line.

Mendon: **A**

> Save your personality from certain death for use on a future turn.

Read as: the ability that takes the Personality out of a lost battle is used.

### T10. Turn 8 · Assign infantry · Honor 15/12 · Provinces 4/4

`practice-20261204-124725-820.json`, command 82. A: Attack with Akodo Dairuko at P1, Akodo Kamina at P1, Akodo Suoh at P1. B: Attack with Akodo Dairuko at P1. C: another line.

Mendon: **C**

> Go back to actions and take the imperial favor. Having no personalities in provinces makes attacking risky because it could end in disaster easily, especially facing 4 taciticians with 6 cards in hand. Play defensively and build economy. Akodo Dairuko's melee and Akodo Kamina's honor of the lion ability are better defensively because of the likelihood of being able to go first. It means that the incoming attack can be reduced to 3 on 3 straight away. With the favor, you can get that down to 2 on 3 (likely) and then start looking at hand cards to put down the attackers. As an attacker, the gambit is much riskier, so better to play defensively and ramp up the economy until you can get a personality advantage.
>
> also, the problem with attacking is, if you split your army, they can easily pick off the weaker army and then counter attack, likely destroying 3 provinces and setting themselves up with an overwhelming advantage. If you don't split your army and they have a good hand, you lose everyone and the game. If they have a bad hand, they don't defend, and you destroy a province and come back with everyone straightened. I think the prisoner's dilemma here leads to conservative play (unless you're confident they don't have a hand full of good cards).

Read as: no attack; take the Imperial Favor and build. Splitting the army loses the smaller part, and not splitting risks everything against six cards. No Personality face up in the Provinces means nothing replaces the losses. The test is on the attack declaration (command 81).

### T11. Turn 12 · Battle · Honor 10/30 · Provinces 4/2

`practice-20261212-123125-296.json`, command 207. A: Use Tsuruchi Tomaru’s Ranged 3 Attack on Doji Makoto. B: Play Requesting Reinforcements with Tsuruchi Tomaru. C: another line.

Mendon: **C**

> Scouting the pass and surrounded in order to shoot makoto before he can duel Tomaru.
> Scouting the pass lets you act first, surrounded buffs the ranged attack to 5. Makoto destroyed is a big blow to crane even if the provinces is saved.

Read as: the card that gives the next action comes first, so the Ranged Attack resolves before the duelist can act.

### T12. Turn 13 · Battle · Honor 6/-2 · Provinces 4/4

`practice-20261129-232249.json`, command 158. A: Use Hida's Guidance targeting Yasuki Jekku. B: Pass all battles. C: another line.

Mendon: **C**

> pass, the battle is unopposed, there's nothing to do but move to province 2. don't waste cards or actions on a won battle.

Read as: nothing is spent on a won, unopposed battle. Same as Q11 of round 1.

### T13. Turn 6 · Assign infantry · Honor 5/9 · Provinces 4/4

`practice-20261204-214551-346.json`, command 45. A: Attack with Togashi Torazu at P1. B: Attack with Togashi Torazu at P1, Mirumoto Gobashi at P1, Togashi Meiyu at P1. C: another line.

Mendon: **C**

> Attack all in at P2. Face up personalities are a good choice when you have a personality advantage. You know that you're taking away a recruitable personality from your opponent instead of what might be anything else when they desperately need personalities. And, you can recruit defenders to deal with their personality if it counters. If they defend, it doesn't matter if you destroy the province (nice if you can get it) because you're going to destroy their only personality on the field, guaranteed, furthering your personality advantage. I don't even care if one of my guys dies to him first because I'm already up by 2 and my personalities are all pretty good and I have 3 face up in my provinces. Information gleaned from what's in my provinces (and what's in the enemy's) often informs my attacks/defenses. If the bot isn't using information in provinces to inform attacks/defenses, it should.

Read as: attack the Province with a face-up Personality when ahead in Personalities: either it is destroyed or the only defender is. Face-up cards on both sides should inform attack and defence.

### T14. Turn 8 · Declare attack · Honor 11/17 · Provinces 4/4

`practice-20261203-191602-940.json`, command 73. A: Declare an attack. B: Pass. C: another line.

Mendon: **B**

> crane is a defensive honor deck. Akodo Dairuku will straight up kill an important honor producing personality. Your best bet is to work on building the engine, gaining as much honor as fast as possible (hello Two Temple Fortresses!) and using the imperial favor in the most annoying way possible to deflect attacks from the Lion.

Read as: an Honor deck builds its engine and uses the Favor to deflect attacks.

### T15. Turn 11 · Battle · Honor 29/19 · Provinces 4/4

`practice-20261210-144859-133.json`, command 177. A: Pass. B: Straighten Asahina Nanae with Ring of Air. C: another line.

Mendon: **B**

> Hate to lose the ring of air but winning the battle is worth it for the honor.

Read as: a Ring is worth spending when it wins a battle that pays Honor.

### T16. Turn 14 · Assign defenders · Honor 37/17 · Provinces 3/4

`practice-20261118-093237.json`, command 220. A: Defend with Doji Dainagon at P2, Doji Makoto at P2, Daidoji Sosuke at P2, Daidoji Sosuke at P2, Asahina Munefusa at P2, Doji Shunya at P2. B: Defend with Doji Dainagon at P2. C: another line.

Mendon: **no option picked**

> Likely defend with just Daidoji Sosuke (or two to be sure). Use Munefusa to send home the clan champion and assume that Sosuke will be destroyed, allowing me to use Emperor's Address to bring them back and gain 2 honor (to get to 40). Otherwise, inexplicable challenge does it and I win on the start of my next turn no matter what).

Read as: about to win on Honor, defend with the one Personality that can be spared and use abilities for the last points. He picked neither A nor B.

### T17. Turn 8 · Duel · Honor 6/14 · Provinces 4/3 · Mitsuru challenges Madoka. First focus.

`practice-20261124-111309.json`, command 101. A: Focus from the deck. B: Focus with Running Battle. C: another line.

Mendon: **no option picked**

> Moshi Madoka is in trouble because Mantis didn't have a strategy to neutralize Mitsuru's bow ability. Likely just strike since it's very hard to win duels against duelists with a 2 chi advantage and a dueling fate deck. Madoka is a scout, why didn't she use disrupting communication on Mitsuru already?

Read as: strike: against a duelist with 2 more Chi the duel is lost. The earlier fault is not removing the duelist's bow ability first. He picked neither A nor B.

### T18. Turn 9 · Duel · Honor 9/17 · Provinces 4/2 · Mitsuru challenges Torazu. Each side has focused twice.

`practice-20261212-231344-951.json`, command 127. A: Focus with Celestial Sword of the Dragon. B: Strike. C: another line.

Mendon: **B**

> ancestral sword of dragon is huge. It's a free ring of the void which is an extra fate card EVERY turn. So powerful. you're out of your mind to throw it as a focus. This duel is probably lost, anyway.

Read as: strike. He names the sword as the ancestral sword; the card offered as a focus is Celestial Sword of the Dragon. A card that pays every turn is never a focus.

### T19. Turn 8 · Assign infantry · Honor 6/9 · Provinces 3/2

`practice-20261129-163147.json`, command 90. A: Attack with Iuchi Yupadi at P1. B: Pass. C: another line.

Mendon: **C**

> I would assign them as cavalry, out of principle, but you can assign them as infantry. Attack with both, one each at a province. Crane is unlikely to be able to defend and I have a conqueror who won't bow. Really strong position. Who goes to P1 or P2 doesn't matter because I cannot predict what's under either province.

Read as: attack two Provinces with one Cavalry Personality each. He would do it in the Cavalry step, on principle.

### T20. Turn 5 · Declare attack · Honor 6/3 · Provinces 4/4

`practice-20261204-220550-350.json`, command 36. A: Declare an attack. B: Pass. C: another line.

Mendon: **C**

> go back to actions: deadly discipline on Meiyu twice to get her to 8 force, then attack both face down provinces. As is, no attack because Yasuki Palaces has 3 gold to pay for itself, so you can't get a province.
>
> Basically, because the dragon didn't have a strategy for dealing with the palaces (i.e., two personalities capable of destroying a province, there was a huge misplay with the attachment on michi when you could have grown the economy and recruite personalities, saving the attachment for a future turn). So, it needed to be either all in on provinces (good option) or all in on recruit + economy (it could have gotten a michi, incense mill, and gobashi this turn) so this is about as bad of a fumble as the deck could have made.

Read as: no attack as the board stands, because Yasuki Palaces can save the Province. The fault is earlier: the turn was neither all attack nor all economy. An attachment waits when the same Gold buys Personalities and a Holding.

### T21. Turn 11 · Declare attack · Honor 7/14 · Provinces 1/4

`practice-20261202-124446-576.json`, command 156. A: Declare an attack. B: Pass. C: another line.

Mendon: **B**

> This is a lost position. Go to dynasty, recruit the clan champion, hope to hold on but most likely lose on the next turn to an overwhelming attack. It is so far lost that the best players could not save it.

Read as: lost whatever is played.

### T22. Turn 15 · Assign infantry · Honor 12/9 · Provinces 2/2

`practice-20261124-115409.json`, command 214. A: Attack with Iuchi Yuri at P1, Moto Ming-Gwok at P1, Moto Rani at P1, Moto Rani at P1. B: Pass. C: another line.

Mendon: **B**

> Holy shit, I cannot explain the utility of cavalry to the bot enough. Declare an attack, assign no infantry, see how they defend, then build your attack strategy. If scorpion fumbles their defense, you can win outright. No hand cards makes this risky but still worth the try. If you can destroy a single province and still have 3 personalities on defense, the scorpion player is in a very tight spot. This game could still go either way!

Read as: declare the attack, assign no Infantry, read the defence, then place the Cavalry.

### T23. Turn 10 · Declare attack · Honor 1/15 · Provinces 4/4

`practice-20261130-234345.json`, command 99. A: Declare an attack. B: Pass. C: another line.

Mendon: **B**

> The crab deck doesn't attack and rarely has enough force to do so. decks like the unicorn can counter and take several provinces if crab doesn't have unbowed courtiers for its fate actions. It MUST focus on clearing the provinces to dishonor unicorn. Jekku is a big engine personality for dishonor, so getting him and the Slanderer is a good idea.

Read as: a dishonor deck keeps its Courtiers unbowed and clears its Provinces for its engine Personality.

### T24. Turn 9 · Declare attack · Honor 16/0 · Provinces 4/4

`practice-20261117-121926.json`, command 111. A: Pass. B: Declare an attack. C: another line.

Mendon: **A**

Read as: no attack. He gave no reason.

### T25. Turn 8 · Declare attack · Honor 4/20 · Provinces 4/4

`practice-20261209-091438-378.json`, command 84. A: Declare an attack. B: Pass. C: another line.

Mendon: **A**

> all in at a single province. That crane stack is gnarly but can be defeated. Once Munefusa and makoto are destroyed, crane is going to be very vulnerable to future attacks and scropion often can recruit faster than crane, especially with two overlooked palaces hanging around to spam scorpion ninjas with a bow ability .

Read as: all in at one Province to destroy two key defenders, because this deck recruits faster than the opponent.

### T26. Turn 6 · Battle · Honor 7/7 · Provinces 4/3

`practice-20261209-163739-292.json`, command 69. A: Use Incapacitated targeting Akodo Furu. B: Pass. C: another line.

Mendon: **B**

> That's a huge stack for unicorn to lose to one personality. Happily make that trade. Let the unicorn figure out how to save himself (which it can, but that's immaterial), save your cards when you're coming out ahead.

Read as: let a good trade happen and keep the cards.

### T27. Turn 6 · Declare attack · Honor 0/4 · Provinces 4/4

`practice-20261210-095729-210.json`, command 44. A: Pass. B: Declare an attack. C: another line.

Mendon: **B**

> reasonable chance you're getting sent home but crab has to chuck at least a card and the favor to get rid of you. build pressure by attacking and depleting hand cards on repeat until opponent has no hand cards left to deal with your attackers.

Read as: pressure: every attack costs the defender a card or the Favor, until the hand is empty.

### T28. Turn 9 · Battle · Honor 35/11 · Provinces 2/2

`practice-20261213-221516-439.json`, command 144. A: Use the Imperial Favor on Ikoma Shika. B: Use Utaku Tsukiko to straighten Ikoma Shika with The Compassion of the Unicorn. C: another line.

Mendon: **A**

Read as: the Favor on Ikoma Shika. He gave no reason.

### T29. Turn 12 · Battle · Honor 40/28 · Provinces 3/4

`practice-20261203-094850-297.json`, command 194. A: Pass. B: Use the Imperial Favor on Utaku Liu-Xeung. C: another line.

Mendon: **B**

> munefusa is a valuable and important personality in this deck, save him because he saves provinces AND generates honor.

Read as: the Favor is spent to save the Personality that both holds Provinces and gains Honor.

### T30. Turn 8 · Assign infantry · Honor 7/17 · Provinces 3/4

`practice-20261119-201928.json`, command 91. A: Attack with Togashi Torazu at P1. B: Attack with Togashi Torazu at P1, Mirumoto Gobashi at P1. C: another line.

Mendon: **B**

> Doji Shunya isn't a great personality. Usually a good idea to attack the personality but he's meh. Meiyu and Michi will likely be able to defend against the attackers when they're recruited.

Read as: both attackers go, because the Personalities about to be recruited can hold the counter-attack.
