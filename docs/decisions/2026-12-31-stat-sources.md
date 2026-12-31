# Where Force and Chi come from (issue #1801)

Mendon asked for three things: a Follower's Force changes on the card as a Personality's does; the mouseover shows base and current Force with the total bonuses and penalties; and no bonus is applied without being shown (Zansho and The Second City were).

## What the players see

- A face-up attached Follower shows its current Force in the Personality's Force inlay, with the same change animation. Its other printed number is a Chi modifier, which nothing changes, so the scan keeps it.
- The mouseover and the inspector of a Personality or Follower give, for Force (and a Personality's Chi): the current value, the base value, total bonuses, total penalties, and one line for each source. "(until the turn ends)" or "(permanent)" marks an effect; a line without either is a trait or an attachment that lasts while its source does.
- Two copies of one card share a line. A maximum Force is a line named for the card that sets it. A sum below 0 says so.
- A modifier that is set aside for the turn is not listed, because it does not apply.

## The engine

`StatSources.cs` is the ledger. Each term of a card's Force or Chi passes through `By(source, amount)` or `ByEach(sources)`; the value itself is calculated as before. The names go in the existing `CardView.CurrentValues`, so the online format did not change. Only face-up cards in play have them, and every source is a public card, so both players see the same lines.

**A new card that gives Force or Chi must name itself.** The Core test program sets `MatchEngine.RequireNamedStats`: a view of a card with an unnamed term is an error that gives the card and the amount. In a real game the remainder is shown as "Other card effects" instead.
