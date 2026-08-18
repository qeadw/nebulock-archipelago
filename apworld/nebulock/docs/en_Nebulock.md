# Nebulock

Welcome to Nebulock in Archipelago! Blast your way through 25 arenas and grow a
huge upgrade tree — except the upgrades you buy aren't the ones you get.

## Where is the options page?

The [player options page for Nebulock](../player-options) has all the settings
you need and exports a config file for you.

## What does randomization do to this game?

Two things change.

**Buying an upgrade no longer makes you stronger.** It still costs resources and
still fills in the tree, but the actual stat boost is gone. Buying is just how
you send a check. Your power comes from Archipelago items instead, and they can
be for upgrades you haven't bought yet.

**Levels are locked.** Normally you unlock the next level by beating the one
before it. Now every level past the first stays shut until its unlock item
turns up. You can leave this off if you'd rather have the whole map open.

Upgrade nodes can be bought several times, and *every* purchase is its own
check — 189 of them across the tree.

## Which items can be in another player's world?

All of them. Every upgrade level and every level unlock can end up anywhere in
the multiworld. Leftover slots are filled with Resource Caches.

## What does another world's item look like in Nebulock?

There's nothing special to look at. You buy an upgrade or clear a level as
normal, and the client reports it to the server — the item that comes back is
displayed by whoever receives it.

## What is considered a location check in Nebulock?

- **Upgrade purchases:** every level of every upgrade you buy. Nodes with three
  levels are three separate checks.
- **Level completions:** clearing each of the 25 levels for the first time.

That's 214 checks in total.

## When the player receives an item, what happens?

Upgrade items apply their stat boost immediately. Repeated upgrades arrive as
Progressive items — the first *Progressive Damage* gives you the first damage
level, the second gives the next, and so on.

Level unlocks make that level selectable right away, even if you haven't
touched the levels before it.

## What is the goal?

Clear your goal level — level 25 by default. You can lower it for a shorter
game.
