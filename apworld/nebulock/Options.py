"""Player options for the Nebulock APWorld."""
from dataclasses import dataclass

from Options import (Choice, DeathLink, PerGameCommonOptions, Range, Toggle,
                     StartInventoryPool)


class GoalLevel(Range):
    """
    Which level must be completed to finish. 25 is the final level.

    Lowering this makes for a much shorter game, which is useful when
    Nebulock is one slot in a large multiworld.
    """
    display_name = "Goal Level"
    range_start = 5
    range_end = 25
    default = 25


class LevelsInPool(Toggle):
    """
    Shuffle level unlocks into the item pool.

    On: levels beyond the first are locked until their unlock item is
    received, which gives the world 24 extra progression items.
    Off: all levels are open from the start and only upgrades are shuffled,
    making the world far more open and much easier to route.
    """
    display_name = "Shuffle Level Unlocks"
    default = 1


class UpgradeRequirement(Choice):
    """
    How many upgrades logic expects you to hold before a level is considered
    beatable.

    strict   - assumes little player skill; demands a lot of power per level
    standard - the default curve
    lenient  - assumes you can clear levels underpowered
    """
    display_name = "Upgrade Requirement"
    option_strict = 0
    option_standard = 1
    option_lenient = 2
    default = 1


class ResourceFillerWeight(Range):
    """
    Percentage of leftover filler slots that become Resource Caches rather
    than generic filler. Resource Caches grant in-game currency.
    """
    display_name = "Resource Filler Weight"
    range_start = 0
    range_end = 100
    default = 100


@dataclass
class NebulockOptions(PerGameCommonOptions):
    goal_level: GoalLevel
    shuffle_levels: LevelsInPool
    upgrade_requirement: UpgradeRequirement
    resource_filler_weight: ResourceFillerWeight
    start_inventory_from_pool: StartInventoryPool
    death_link: DeathLink
