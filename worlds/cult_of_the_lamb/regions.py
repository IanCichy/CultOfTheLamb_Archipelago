from typing import TYPE_CHECKING

from BaseClasses import Region

from .items import (
    BROOM_LEVEL_COUNT, BROOM_REACHABLE_LEVELS, TAROT_CARDS, TAROT_SHOP_HUBS, hub_found_item_name,
)
from .locations import (
    DIVINE_INSPIRATION_COUNT, CultOfTheLambLocation, get_locations_for_region, location_name_to_id,
    location_table,
)

if TYPE_CHECKING:
    from . import CultOfTheLambWorld

# The four base regions, in the game's own order.
# The seed's unlock order is region_order, rolled in generate_early.
REGION_NAMES = ["Darkwood", "Anura", "Anchordeep", "Silk Cradle"]

# Shamura turns three of your Followers against you over your first runs there.
# randomized_safe_start never puts it first.
SACRIFICE_GATED_REGION = "Silk Cradle"


def create_regions(world: "CultOfTheLambWorld") -> None:
    """Builds this seed's region graph and adds each enabled block's locations."""
    player = world.player
    multiworld = world.multiworld

    include_dlc = bool(world.options.include_woolhaven)

    # Woolhaven's tarot checks, dropped when the goal doesn't need all four Bishops.
    # Dropped, not ruled: they'd sit past the win holding other players' items.
    # Cards only: the sermons and Battler's Bludgeon are earned at the base.
    # A starting-hand seed drops them on every goal. Their sources are Woolhaven chains the logic doesn't model.
    woolhaven_out = set()
    if include_dlc and (not world.goal_reaches_all_bishops or world.tarot_hand_on):
        woolhaven_out = {
            name for name, data in location_table.items()
            if data.dlc and data.category == "TarotCard"
        }

    menu = Region("Menu", player, multiworld)
    cult = Region("Cult", player, multiworld)
    multiworld.regions.append(menu)
    multiworld.regions.append(cult)
    menu.connect(cult)

    # Locations this seed skips, filtered by name. location_table keeps them for stable ids.
    # Cards handed back to the game (shop cards with shop checks off, the 15 defaults with vanilla).
    # A default card never has a location: nothing in the game unlocks one.
    # Starting cards keep theirs. Earning a card you already hold is still a check.
    managed = {card.display for card in world.tarot_cards}
    starting = {
        f"Tarot Card - {card.display}" for card in TAROT_CARDS
        if card.display not in managed or card.default
    }

    # Starting weapon and curse families
    starting |= {f"Weapon - {w.display}" for w in world.starting_weapons}
    starting |= {f"Curse - {c.display}" for c in world.starting_curses}

    # Divine Inspiration checks past divine_inspiration_location_count
    starting |= {
        f"Divine Inspiration {n}"
        for n in range(world.divine_inspiration_location_count + 1, DIVINE_INSPIRATION_COUNT + 1)
    }

    # Only enabled blocks
    cult_categories = set()
    if world.options.randomize_sermon_upgrades:
        cult_categories.add("Sermon")
    if world.options.follower_milestone_checks:
        cult_categories.add("Follower")
    if world.options.snail_shrine_checks:
        cult_categories.add("Snail")
    if world.options.randomize_tarot_cards:
        cult_categories.add("TarotCard")
    if world.options.randomize_weapons:
        cult_categories.add("Weapon")
    if world.options.randomize_curses:
        cult_categories.add("Curse")
    if world.divine_inspiration_enabled:
        cult_categories.add("DivineInspiration")
    if world.options.building_checks:
        cult_categories.add("Building")
    if world.options.broom_checks:
        cult_categories.add("Broom")
    if world.form_checks_on:
        cult_categories.add("FollowerForm")
    if cult_categories:
        add_locations(cult, [
            name for name in get_locations_for_region(
                "Cult", include_dlc, categories=cult_categories)
            if name not in starting and name not in woolhaven_out and name not in UNREACHABLE_BROOM
        ], player)

    region_categories = {"Miniboss", "Bishop", "Witness"}
    # Always: shop slots, hub cards and Snail Shrines gate on these
    region_categories.add("HubDiscovery")
    if world.options.tarot_shop_checks:
        region_categories.add("TarotShop")
    if world.options.randomize_tarot_cards:
        # Cards earned in one region (REGION_TAROT_CARDS). No depth bands.
        region_categories.add("TarotCardRegion")
    if world.form_checks_on:
        region_categories.add("FollowerForm")
    if world.decoration_checks_on:
        region_categories.add("Decoration")

    for region_name in REGION_NAMES:
        region = Region(region_name, player, multiworld)
        # Same skipped-location filter as Cult
        add_locations(region, [
            name for name in get_locations_for_region(
                region_name, include_dlc, categories=region_categories)
            if name not in starting and name not in woolhaven_out
        ], player)
        multiworld.regions.append(region)
        cult.connect(region, f"Cult -> {region_name}")

    # Each hub's Found item stays on its own Discovered check
    for hub in TAROT_SHOP_HUBS.values():
        multiworld.get_location(f"{hub} - Discovered", player).place_locked_item(
            world.create_item(hub_found_item_name(hub)))


# Broom levels the game can't reach. See BROOM_REACHABLE_LEVELS.
UNREACHABLE_BROOM = {
    f"Broom Level {n}" for n in range(BROOM_REACHABLE_LEVELS + 1, BROOM_LEVEL_COUNT + 1)
}


def add_locations(region: Region, location_names, player: int) -> None:
    for location_name in location_names:
        region.locations.append(CultOfTheLambLocation(
            player, location_name, location_name_to_id[location_name], region))
