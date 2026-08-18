"""
Archipelago world definition for Nebulock.

STRUCTURE
    113 locations = 88 upgrade purchases + 25 level completions
    112 items     = 88 upgrade unlocks (across 55 groups) + 24 level unlocks

LOGIC MODEL
    Buying an upgrade in game no longer grants its benefit -- the plugin
    suppresses UpgradeData.UpdateUpgradeValuesFromScrObj, the single method
    that applies every stat change. Buying is therefore a pure *check*, and
    the power arrives as an Archipelago *item*.

    That decoupling matters for generation as much as for play. Previously
    each purchase location required its own unlock item, which made the whole
    world a 1:1 chain -- roughly two reachable locations per sphere. Now the
    upgrade tree is open from the moment you can play a level, and only two
    things gate progress:

      * Access -- a level needs its unlock item (when levels are shuffled).
      * Power  -- a level needs enough *mechanic* upgrades to survive it.

    "Power" counts only the ~15 groups that unlock a capability (extra
    bullets, bounce, shields, drones, explosives, usable items) rather than
    the ones that scale a number, so the requirement stays meaningful. Those
    are the progression items; everything else is `useful`.
"""
from __future__ import annotations

import math

from BaseClasses import Item, ItemClassification, Location, Region, Tutorial
from worlds.AutoWorld import WebWorld, World

from .Data import (FILLER_NAME, FIRST_LEVEL, GROUP_ORDER, GROUPS,
                   LEVEL_COUNT, MECHANIC_GROUPS, group_levels, group_slot_data,
                   item_counts, item_name, item_table, level_item_name,
                   level_location_name, location_table, node_location_name)
from .Options import NebulockOptions

# mechanic items logic expects you to hold by the time you clear level N
REQUIREMENT_FACTOR = {0: 0.75, 1: 0.60, 2: 0.40}   # strict / standard / lenient

MECHANIC_ITEMS = [item_name(g) for g in MECHANIC_GROUPS]
MECHANIC_TOTAL = sum(group_levels(g) for g in MECHANIC_GROUPS)


class NebulockItem(Item):
    game = "Nebulock"


class NebulockLocation(Location):
    game = "Nebulock"


class NebulockWeb(WebWorld):
    theme = "partyTime"
    tutorials = [Tutorial(
        "Multiworld Setup Guide",
        "A guide to playing Nebulock in Archipelago.",
        "English", "setup_en.md", "setup/en",
        ["qeadw"],
    )]


class NebulockWorld(World):
    """
    Nebulock is a bullet-hell arena shooter with a large upgrade tree.
    Buying upgrades and clearing levels are the checks; the upgrades
    themselves and the level unlocks are the items.
    """

    game = "Nebulock"
    web = NebulockWeb()
    options_dataclass = NebulockOptions
    options: NebulockOptions

    item_name_to_id = item_table
    location_name_to_id = location_table

    item_name_groups = {
        "Upgrades": {item_name(g) for g in GROUP_ORDER},
        "Mechanics": set(MECHANIC_ITEMS),
        "Levels": {level_item_name(n)
                   for n in range(FIRST_LEVEL + 1, LEVEL_COUNT + 1)},
    }
    location_name_groups = {
        "Upgrade Purchases": {
            node_location_name(g, i)
            for g in GROUP_ORDER for i in range(1, group_levels(g) + 1)},
        "Level Completions": {level_location_name(n)
                              for n in range(FIRST_LEVEL, LEVEL_COUNT + 1)},
    }

    # ------------------------------------------------------------- helpers

    @property
    def goal(self) -> int:
        return int(self.options.goal_level.value)

    def mechanics_needed(self, level: int) -> int:
        factor = REQUIREMENT_FACTOR[int(self.options.upgrade_requirement.value)]
        return min(MECHANIC_TOTAL, max(0, math.floor(level * factor)))

    # -------------------------------------------------------------- items

    def create_item(self, name: str) -> NebulockItem:
        if name == FILLER_NAME:
            cls = ItemClassification.filler
        elif name in self.item_name_groups["Levels"]:
            cls = ItemClassification.progression
        elif name in self.item_name_groups["Mechanics"]:
            cls = ItemClassification.progression
        else:
            # Nothing gates on these now that purchases are free, so they are
            # genuinely `useful` -- power, not keys.
            cls = ItemClassification.useful
        return NebulockItem(name, cls, item_table[name], self.player)

    def get_filler_item_name(self) -> str:
        return FILLER_NAME

    def create_items(self) -> None:
        pool: list[NebulockItem] = []

        for group in GROUP_ORDER:
            name = item_name(group)
            for _ in range(item_counts[name]):
                pool.append(self.create_item(name))

        if self.options.shuffle_levels:
            for n in range(FIRST_LEVEL + 1, LEVEL_COUNT + 1):
                pool.append(self.create_item(level_item_name(n)))

        total = len(self.multiworld.get_unfilled_locations(self.player))
        while len(pool) < total:
            pool.append(self.create_item(FILLER_NAME))
        if len(pool) > total:
            trimmable = [i for i in pool
                         if i.classification == ItemClassification.useful]
            self.random.shuffle(trimmable)
            for item in trimmable[:len(pool) - total]:
                pool.remove(item)

        self.multiworld.itempool += pool

    # ------------------------------------------------------------ regions

    def create_regions(self) -> None:
        mw, player = self.multiworld, self.player

        menu = Region("Menu", player, mw)
        mw.regions.append(menu)

        shop = Region("Upgrade Tree", player, mw)
        mw.regions.append(shop)

        level_regions: dict[int, Region] = {}
        for n in range(FIRST_LEVEL, LEVEL_COUNT + 1):
            r = Region(f"Level {n}", player, mw)
            mw.regions.append(r)
            level_regions[n] = r

            loc = NebulockLocation(player, level_location_name(n),
                                   location_table[level_location_name(n)], r)
            # A level must never be gated behind another level: fill will
            # otherwise put "Level 5 Unlock" on "Complete Level 25".
            loc.item_rule = (
                lambda item: item.name not in self.item_name_groups["Levels"])
            r.locations.append(loc)

        # Buying anything needs resources, which needs a playable level.
        level_regions[FIRST_LEVEL].connect(shop, "Enter Upgrade Tree")

        for group in GROUP_ORDER:
            for i in range(1, group_levels(group) + 1):
                name = node_location_name(group, i)
                shop.locations.append(
                    NebulockLocation(player, name, location_table[name], shop))

        menu.connect(level_regions[FIRST_LEVEL], f"Start Level {FIRST_LEVEL}")
        for n in range(FIRST_LEVEL + 1, LEVEL_COUNT + 1):
            menu.connect(level_regions[n], f"Start Level {n}")

    # -------------------------------------------------------------- rules

    def set_rules(self) -> None:
        mw, player = self.multiworld, self.player
        shuffle = bool(self.options.shuffle_levels)
        mech = list(MECHANIC_ITEMS)

        def level_rule(n: int):
            need = self.mechanics_needed(n)

            def rule(state, n=n, need=need):
                if shuffle and n > FIRST_LEVEL:
                    if not state.has(level_item_name(n), player):
                        return False
                if need <= 0:
                    return True
                return sum(state.count(m, player) for m in mech) >= need
            return rule

        for n in range(FIRST_LEVEL, LEVEL_COUNT + 1):
            mw.get_entrance(f"Start Level {n}", player).access_rule = \
                level_rule(n)

        mw.completion_condition[player] = (
            lambda state: state.can_reach_location(
                level_location_name(self.goal), player))

    # ---------------------------------------------------------- slot data

    def fill_slot_data(self) -> dict:
        """
        `groups` maps each upgrade item id to the game's upgrade node ids in
        tree order, so the client knows the 3rd "Progressive Damage" applies
        node 14. Keeping it here means there is no duplicate table in C# to
        drift out of sync.
        """
        return {
            "goal_level": self.goal,
            "shuffle_levels": bool(self.options.shuffle_levels),
            "death_link": bool(self.options.death_link),
            "groups": group_slot_data,
        }
