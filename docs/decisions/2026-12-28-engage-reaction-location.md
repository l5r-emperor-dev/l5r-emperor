# Engage Reactions that name the current battlefield (issue #1712)

Mendon reported that Stockpiled Resources attached a Follower to a Personality at home (R-122). Two of the games of 2026-12-28 show it: the bot chose Zansho and Moto Jun-Ni, both at home.

## Cause

A Reaction is not a Battle action, so the performer categories ending in `at-battle` do not check the location for it. Cards that print "at the current battlefield" on a Reaction need an explicit check. Grateful Reward had the same gap (#833).

## Audit

Every Reaction in the catalogue of playable cards whose text names a battlefield was listed with its performer, target and slot categories.

| Card | Printed words | Before | Now |
|---|---|---|---|
| Stockpiled Resources (both prices) | "your performing Personality at the current battlefield" | any of your Personalities | at the current battlefield |
| Surrounded! | "your performing unbowed Scout at the current battlefield" | any of your unbowed Scouts | at the current battlefield |

The others already check it: Burn the Towers, Detained (its target), Forest Cover, Grateful Reward, Kensai's Blade, Nakanu Technique, Ninja Tricks, Redoubled Attack, Scouting the Pass, Seeking the Truth, Steady Resolve, Torch's Flame Flickers, Watchers in the Dark.

## Reading awaiting Mendon's confirmation

Detained's Magistrate: the location is printed on the enemy only, so under R-092 a Magistrate at home may still perform it. Unchanged.
