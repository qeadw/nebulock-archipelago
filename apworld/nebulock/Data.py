"""
Data.py -- Nebulock item/location tables.

MODEL
-----
Upgrade nodes are multi-level: 87 nodes hold 189 purchasable levels between
them (one node goes to 6). Every *level* is a location and every *level* is an
item, so the pool matches vanilla progression exactly -- granting one item per
node would have left the player at roughly half vanilla power.

Buying grants nothing: the plugin suppresses
UpgradeData.UpdateUpgradeValuesFromScrObj, the single method that applies
every stat change. A purchase is a check; the power arrives as an item.

Nodes that share a base name collapse into one Progressive item with as many
copies as the group has levels -- "Progressive Damage" x21 across 7 nodes --
so the pool reads meaningfully instead of listing "Max Health 5-2".

    189 locations   one per upgrade level     "Buy Damage 12"
    189 items       across 53 groups          "Progressive Damage" x21
     25 locations   one per level             "Complete Level 7"
     24 items       level unlocks             "Level 7 Unlock"

Location id = BASE_ID + node*8 + (level-1), which stays below LEVEL_OFFSET.
The flattened node order per group ships in slot_data, so the client knows the
Nth "Progressive Damage" applies one level to a specific node.
"""
from __future__ import annotations

BASE_ID = 8_270_000
LEVEL_OFFSET = 1_000          # location ids for level completions
ITEM_OFFSET = 2_000           # item ids for upgrade groups

LEVEL_COUNT = 25
FIRST_LEVEL = 1
FILLER_NAME = "Resource Cache"

# node id -> (group, max purchasable levels). Sourced from the RUNTIME
# upgrade table, not the shipped assets: assets define ids 62 and 63
# which the game never registers (they would be unreachable locations),
# and omit id 88 which it does.
GROUPS: dict[str, list[tuple[int, int]]] = {
    "All Damage": [(78, 2)],
    "Blue Damage": [(81, 2)],
    "Bullet Bounce": [(15, 3)],
    "Bullet Bounce From Arena": [(16, 2)],
    "Bullet Damage Multiplier": [(17, 2)],
    "Bullet Drones Count": [(56, 3), (57, 1)],
    "Bullet Explode On Bounce": [(43, 1)],
    "Bullet Explode On Every Bounce": [(44, 1)],
    "Bullet Speed": [(2, 2)],
    "Clear Wave": [(66, 1), (67, 3)],
    "Collecting Drones Count": [(33, 3)],
    "Collecting Drones Speed": [(34, 6)],
    "Combat Drones Count": [(52, 5), (55, 1)],
    "Combat Drones Shoot Speed": [(53, 5), (54, 1)],
    "Damage": [(1, 3), (12, 3), (14, 3), (40, 3), (41, 4), (42, 3), (65, 2)],
    "Damage Decrease On Bounce": [(50, 1)],
    "Drones Unlock": [(51, 1)],
    "Explosion Damage": [(45, 1), (46, 1), (47, 1)],
    "Explosion Radius": [(48, 2), (49, 1)],
    "Extra Bullet": [(9, 2), (10, 2)],
    "Extra Resources": [(22, 5), (23, 5)],
    "Green Damage": [(83, 2)],
    "Health Regeneration": [(30, 5), (31, 5)],
    "In Clip Time": [(11, 2), (21, 1)],
    "Invincibility Time": [(27, 2)],
    "Item Clear Wave": [(69, 3)],
    "Item Clear Wave Radius": [(70, 3), (71, 1)],
    "Item Rocket Count": [(72, 3)],
    "Item Rocket Power": [(73, 2), (74, 2)],
    "Item Rocket Radius": [(75, 2)],
    "Items Max Count": [(89, 2)],
    "Items Restore": [(87, 1), (88, 1)],
    "Lasers Damage": [(85, 1)],
    "Max Health": [(4, 2), (8, 1), (18, 2), (26, 1), (28, 2), (29, 3), (64, 1), (77, 3)],
    "Max Health Multiplier": [(19, 2), (79, 3), (86, 1)],
    "Pickup Range": [(13, 2)],
    "Player Shield": [(35, 1), (36, 3)],
    "Player Size": [(32, 2)],
    "Player Speed": [(3, 2), (5, 1)],
    "Purple Damage": [(84, 1)],
    "Red Damage": [(80, 2)],
    "Reload Time": [(6, 2), (7, 1), (20, 2)],
    "Resource Mixer": [(76, 1)],
    "Shield Extra Damage": [(60, 2)],
    "Shield Regeneration": [(37, 5)],
    "Shield Reload": [(38, 1)],
    "Shield Reload Time": [(39, 4)],
    "Shields Knockback": [(61, 1)],
    "Swarm Damage": [(59, 1)],
    "Swarm Reloading": [(58, 3)],
    "Usable Items": [(68, 1)],
    "Win Extra Resources": [(24, 2), (25, 1)],
    "Yellow Damage": [(82, 2)],
}


# Groups that unlock a capability rather than scaling a number. Only these
# feed the level power requirement.
MECHANIC_GROUPS = {
    "All Damage", "Bullet Bounce", "Bullet Bounce From Arena",
    "Bullet Drones Count", "Bullet Explode On Bounce",
    "Bullet Explode On Every Bounce", "Clear Wave", "Combat Drones Count",
    "Drones Unlock", "Extra Bullet", "Item Clear Wave", "Item Rocket Count",
    "Player Shield", "Resource Mixer", "Usable Items",
}

GROUP_ORDER = list(GROUPS)


def group_levels(group: str) -> int:
    """Total purchasable levels across every node in the group."""
    return sum(m for _n, m in GROUPS[group])


def is_progressive(group: str) -> bool:
    return group_levels(group) > 1


def item_name(group: str) -> str:
    return f"Progressive {group}" if is_progressive(group) else group


def item_id(group: str) -> int:
    return BASE_ID + ITEM_OFFSET + GROUP_ORDER.index(group)


def flat_nodes(group: str) -> list[int]:
    """Node id repeated once per level, in tree order -- the grant order."""
    out: list[int] = []
    for node, mx in GROUPS[group]:
        out.extend([node] * mx)
    return out


def node_location_id(node: int, level: int) -> int:
    """level is 1-based."""
    return BASE_ID + node * 8 + (level - 1)


def node_location_name(group: str, index: int) -> str:
    """index is 1-based across the whole group."""
    return f"Buy {group} {index}" if is_progressive(group) else f"Buy {group}"


def level_item_name(n: int) -> str:
    return f"Level {n} Unlock"


def level_location_name(n: int) -> str:
    return f"Complete Level {n}"


def level_item_id(n: int) -> int:
    return BASE_ID + LEVEL_OFFSET + n


# ---------------------------------------------------------------- tables

item_table: dict[str, int] = {}
for _g in GROUP_ORDER:
    item_table[item_name(_g)] = item_id(_g)
for _n in range(FIRST_LEVEL + 1, LEVEL_COUNT + 1):
    item_table[level_item_name(_n)] = level_item_id(_n)
item_table[FILLER_NAME] = BASE_ID + 9_000

location_table: dict[str, int] = {}
for _g in GROUP_ORDER:
    _i = 0
    for _node, _max in GROUPS[_g]:
        for _lv in range(1, _max + 1):
            _i += 1
            location_table[node_location_name(_g, _i)] =                 node_location_id(_node, _lv)
for _n in range(FIRST_LEVEL, LEVEL_COUNT + 1):
    location_table[level_location_name(_n)] = level_item_id(_n)

item_counts: dict[str, int] = {item_name(g): group_levels(g)
                               for g in GROUP_ORDER}

# item id -> node id repeated per level; the Nth copy applies flat[N-1]
group_slot_data: dict[str, list[int]] = {
    str(item_id(g)): flat_nodes(g) for g in GROUP_ORDER
}
