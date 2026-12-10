# Copying one ability copies the whole printed action

Status: accepted (Mendon, 2026-12-10). Issue #1497. Lane: rules. Amends [copy and Either/Or primitives](2026-09-19-copy-and-either-or-primitives.md).

## Ruling

A printed action with a choice in it is one ability. Togashi Hizumi's "Battle: Give the current battlefield's province +4 or -4 strength" is one ability; a card that copies "one ability" (Fukuzo, Asahina Kitiaru, Stolen Merchandise) copies all of it and may use it once a turn as either option. The same holds for a choice of cost ("bow or destroy"), of timing ("Battle/Limited") and of price (Daigotsu Yutaka's return at full cost or 3 less).

## Behaviour

- The engine holds such an action as one ability id per option, sharing one `AbilityDefinition.UsageKey`. The audit found 157 such groups across the catalogue, 67 on Personalities.
- `CardCopy.cs` (`GroupPrintedAbilities`): the ids of the source that share a usage key are offered as one choice, named by the first id, labelled with every option ("...; or ..."), and all of them are granted. Naming any option's id chooses the action. A half the receiver already has, or that may not be copied, is left out.
- Stolen Merchandise (`EmperorP5Hidden.cs`) offers and copies a Holding's base ability the same way.
- `PrintedActions.cs` gives one usage key to nine printed actions that were catalogued as two independent abilities (each option had its own use per turn): Isawa Norimichi, Shosuro Chizuru, Kamalakar, Kunji, Daidoji Gensai, The Sorrow, Scorching Lash, Ring of Water, Togashi's Guidance. Kaiu Village (two printed Reactions) and The Spider's Web were checked and left as they are.
- Guard: `card-copy/PrintedActionsShareOneUse` fails when a card in play has two same-timing abilities whose labels differ only by an opposite pair and they share no usage key.

## Recorded games

`MatchState.RulesRevision` 3. A game recorded under an earlier revision copies one option at a time and gives the nine actions above a use per option, exactly as it was played, so no recorded or uploaded game is refused. A copy made earlier in a game in progress stays the single option until the copying ability is next used.

## Client contract

None changed. `CopyChoiceView.Value` is still one ability id (it now stands for the whole action); `Label` and `Detail` carry every option and timing.
