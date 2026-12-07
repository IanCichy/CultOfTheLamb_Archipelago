from typing import TYPE_CHECKING

from BaseClasses import Region

from .items import BROOM_LEVEL_COUNT, BROOM_REACHABLE_LEVELS, TAROT_CARDS
from .locations import (
    DIVINE_INSPIRATION_COUNT, CultOfTheLambLocation, get_locations_for_region, location_name_to_id,
    location_table,
)

if TYPE_CHECKING:
    from . import CultOfTheLambWorld

# The four base regions, in the game's own order. Which one is free and the order of the rest is
# rolled per seed in CultOfTheLambWorld.generate_early; this list only builds the region graph.
REGION_NAMES = ["Darkwood", "Anura", "Anchordeep", "Silk Cradle"]

# Its home-base door demands sacrificing a Follower to open, a rough opening move for a seed.
# randomized_safe_start exists to avoid exactly that.
SACRIFICE_GATED_REGION = "Silk Cradle"


def create_regions(world: "CultOfTheLambWorld") -> None:
    """Builds this seed's region graph and hangs each enabled block's locations off it."""
    player = world.player
    multiworld = world.multiworld

    include_dlc = bool(world.options.include_woolhaven)

    # On a goal that doesn't need all four Bishops, Woolhaven's cards sit past the win. Dropped
    # rather than ruled, like POSTGAME_TAROT_CARDS, so no other player's item gets stranded there.
    # Cards only: the sermons and Battler's Bludgeon are earned at home.
    woolhaven_out = set()
    if include_dlc and not world.goal_reaches_all_bishops:
        woolhaven_out = {
            name for name, data in location_table.items()
            if data.dlc and data.category == "TarotCard"
        }

    menu = Region("Menu", player, multiworld)
    cult = Region("Cult", player, multiworld)
    multiworld.regions.append(menu)
    multiworld.regions.append(cult)
    menu.connect(cult)

    # location_table keeps every card because its ids are positional, so cards with no check are
    # filtered by name, for both blocks below. A starting card can never be earned again, and
    # cards handed back to the game (the 15 defaults, shop cards with shop checks off) get no item.
    managed = {card.display for card in world.tarot_cards}
    begins_with = {card.display for card in world.starting_tarot_cards}
    starting = {
        f"Tarot Card - {card.display}" for card in TAROT_CARDS
        if card.display not in managed or card.display in begins_with
    }

    # Starting weapon and curse families are dropped for the same reason: you can't earn what you
    # already have. One filter then covers all three blocks.
    starting |= {f"Weapon - {w.display}" for w in world.starting_weapons}
    starting |= {f"Curse - {c.display}" for c in world.starting_curses}

    # curated_checks shortens the Divine Inspiration block. The tail is dropped by name rather than
    # trimmed from location_table, whose ids are positional and append-only.
    starting |= {
        f"Divine Inspiration {n}"
        for n in range(world.divine_inspiration_location_count + 1, DIVINE_INSPIRATION_COUNT + 1)
    }

    # Only enabled blocks, so a seed never carries unreachable locations for one it isn't using.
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
    if world.options.tarot_shop_checks:
        region_categories.add("TarotShop")
    if world.options.randomize_tarot_cards:
        # Cards earned in one region: knucklebones opponents met there, Helob's follower shop,
        # the Pilgrim's Passage fisherman. The region graph is their real logic, so no depth bands.
        region_categories.add("TarotCardRegion")
    if world.form_checks_on:
        region_categories.add("FollowerForm")
    if world.decoration_checks_on:
        region_categories.add("Decoration")

    for region_name in REGION_NAMES:
        region = Region(region_name, player, multiworld)
        # Same starting-card exclusion as Cult: a region-tied card the player begins with can't
        # be earned there either.
        add_locations(region, [
            name for name in get_locations_for_region(
                region_name, include_dlc, categories=region_categories)
            if name not in starting and name not in woolhaven_out
        ], player)
        multiworld.regions.append(region)
        cult.connect(region, f"Cult -> {region_name}")


# Broom levels past what the game can reach. See BROOM_REACHABLE_LEVELS.
UNREACHABLE_BROOM = {
    f"Broom Level {n}" for n in range(BROOM_REACHABLE_LEVELS + 1, BROOM_LEVEL_COUNT + 1)
}


def add_locations(region: Region, location_names, player: int) -> None:
    for location_name in location_names:
        region.locations.append(CultOfTheLambLocation(
            player, location_name, location_name_to_id[location_name], region))
