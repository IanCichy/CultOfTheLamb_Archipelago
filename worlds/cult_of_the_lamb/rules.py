from typing import TYPE_CHECKING

from BaseClasses import LocationProgressType
from worlds.generic.Rules import add_rule, set_rule

from .items import (
    BUILDINGS, DI_GATE_ITEM, HUB_TAROT_CARDS, PROGRESSIVE_REGION_ACCESS, TAROT_CARDS,
    TAROT_SHOP_HUBS, di_tech_item, domain_item_name, hub_found_item_name,
)
from .cosmetics import NAMED_FORM_CHECKS
from .locations import SNAIL_SHRINE_COUNT, TAROT_SHOP_CARDS, location_table
from .regions import REGION_NAMES

# The progressive item the curated Divine Inspiration block gates on, and its copy count
PROGRESSIVE_CULT = DI_GATE_ITEM.item_name
_DI_CULT_TIERS = len(DI_GATE_ITEM.upgrades)

if TYPE_CHECKING:
    from . import CultOfTheLambWorld

# Region -> Bishop / Witness location names. Must match locations.py exactly.
BISHOP_LOCATIONS = {
    "Darkwood": "Darkwood - Leshy",
    "Anura": "Anura - Heket",
    "Anchordeep": "Anchordeep - Kallamar",
    "Silk Cradle": "Silk Cradle - Shamura",
}
WITNESS_LOCATIONS = {
    "Darkwood": "Darkwood - Witness Agares",
    "Anura": "Anura - Witness Bathin",
    "Anchordeep": "Anchordeep - Witness Astaroth",
    "Silk Cradle": "Silk Cradle - Witness Allocer",
}


def set_rules(world: "CultOfTheLambWorld") -> None:
    player = world.player
    multiworld = world.multiworld

    # region_order[0] is free. Each region after it needs its named item,
    # or one more progressive copy than the region before it.
    if world.regions_are_gated:
        for i, region_name in enumerate(world.region_order[1:], start=1):
            entrance = multiworld.get_entrance(f"Cult -> {region_name}", player)
            if world.domains_are_named:
                set_rule(entrance, lambda state, item=domain_item_name(region_name):
                         state.has(item, player))
            else:
                set_rule(entrance,
                         lambda state, count=i: state.has(PROGRESSIVE_REGION_ACCESS, player, count))

        if world.options.randomize_sermon_upgrades:
            set_depth_rules(world, "Sermon")
        if world.options.follower_milestone_checks:
            set_depth_rules(world, "Follower")
        if world.options.randomize_tarot_cards:
            set_depth_rules(world, "TarotCard")

        # Banded: these fire on filling the Devotion meter, and no item speeds that up.
        # exclude_tail=False: the block brings as many items as locations and no filler.
        # Excluding its deepest band fails generation.
        if world.divine_inspiration_enabled and not world.divine_inspiration_is_curated:
            set_depth_rules(world, "DivineInspiration", exclude_tail=False)

        # Banded by tier where the player picks the techs.
        # The modes that hand out techs get a real rule in set_building_tech_rules.
        if world.options.building_checks and not world.building_tech_requirements:
            set_building_depth_rules(world)

        if world.options.broom_checks:
            set_depth_rules(world, "Broom")

    # Checks inside a hub need the hub found, not only its region open
    created = {location.name for location in multiworld.get_locations(player)}
    if world.options.tarot_shop_checks:
        for region_name, hub in TAROT_SHOP_HUBS.items():
            for display, _ in TAROT_SHOP_CARDS[region_name]:
                add_rule(multiworld.get_location(f"{hub} - {display}", player),
                         lambda state, item=hub_found_item_name(hub): state.has(item, player))
    display_by_internal = {card.internal: card.display for card in TAROT_CARDS}
    for internal, hub in HUB_TAROT_CARDS.items():
        name = f"Tarot Card - {display_by_internal[internal]}"
        if name in created:
            add_rule(multiworld.get_location(name, player),
                     lambda state, item=hub_found_item_name(hub): state.has(item, player))

    # Outside the gated block on purpose. all_unlocked seeds need these rules too.
    if world.goal_reaches_all_bishops:
        set_woolhaven_rules(world)

    set_building_tech_rules(world)

    # After both building rules above: they replace a location's rule, this adds to it
    if world.options.building_checks:
        set_building_material_rules(world)


    if world.options.snail_shrine_checks:
        set_snail_shrine_rules(world)

    if world.form_checks_on:
        set_named_form_rules(world)

    if world.divine_inspiration_is_curated:
        set_curated_di_rules(world)

    # set_rule overwrites. These locations must never also get a depth band.
    if world.options.randomize_weapons:
        set_equipment_rules(world, "Weapon", world.weapons, world.starting_weapons)
    if world.options.randomize_curses:
        set_equipment_rules(world, "Curse", world.curses, world.starting_curses)


    # Reaching a Bishop or Witness location counts as beating it
    if world.options.goal == "narinder":
        # Narinder has no location. The Gateway opens once all four Bishops are dead.
        multiworld.completion_condition[player] = lambda state: all(
            state.can_reach_location(location_name, player)
            for location_name in BISHOP_LOCATIONS.values()
        )
        return

    # early_narinder counts Bishops too. The client opens the Gateway once that many are dead.
    track = WITNESS_LOCATIONS if world.options.goal == "witnesses" else BISHOP_LOCATIONS
    required = world.options.required_count.value
    multiworld.completion_condition[player] = lambda state: sum(
        1 for location_name in track.values() if state.can_reach_location(location_name, player)
    ) >= required


# Region access items in a gated seed: one per region after the free first.
# The deepest band needs all of them. The last one can't be buried there.
_MAX_REGION_COPIES = len(REGION_NAMES) - 1

# Bands per repeatable block: 0, 1, 2 ... _MAX_REGION_COPIES locked regions open.
_BANDS = _MAX_REGION_COPIES + 1

# Divine Inspiration tier -> locked regions a building check needs open.
# Tiers 4 and 5 share the deepest band.
_BUILDING_TIER_COPIES = {1: 0, 2: 1, 3: 2, 4: 3, 5: 3}

# The only region whose dungeons have the snails that drop Shells.
SHELL_REGION = "Anura"


def set_equipment_rules(world: "CultOfTheLambWorld", prefix, families, starting) -> None:
    """Gates each weapon/curse check on the item that unlocks its family.
    Podiums only offer a family once its item arrives. No depth bands."""
    player = world.player
    already = {e.display for e in starting}

    for family in families:
        if family.display in already:
            continue
        set_rule(
            # The location name has the bare game name. The item name has the category prefix.
            world.multiworld.get_location(f"{prefix} - {family.display}", player),
            lambda state, name=family.item_name: state.has(name, player),
        )


def set_depth_rules(
    world: "CultOfTheLambWorld", category: str, exclude_tail: bool = True
) -> None:
    """Spreads a repeatable "Cult" block across spheres by how many locked regions are open.
    Without bands a region unlock could sit at "Sermon Upgrade 32".
    The deepest band is EXCLUDED unless exclude_tail is False."""
    player = world.player
    include_dlc = bool(world.options.include_woolhaven)

    # location_table order sets depth. Only locations this seed created.
    created = {location.name for location in world.multiworld.get_locations(player)}

    locations = [
        name for name, data in location_table.items()
        if data.category == category
        and (include_dlc or not data.dlc)
        and name in created
    ]
    if not locations:
        return

    # Base-game locations band on the base-game count alone. Woolhaven doesn't move them.
    # DLC ones band by their place in the whole list.
    base_count = sum(1 for name in locations if not location_table[name].dlc)
    base_band = max(1, base_count // _BANDS)
    full_band = max(1, len(locations) // _BANDS)
    base_index = 0

    for index, location_name in enumerate(locations):
        if location_table[location_name].dlc:
            required = min(index // full_band, _MAX_REGION_COPIES)
        else:
            required = min(base_index // base_band, _MAX_REGION_COPIES)
            base_index += 1
        location = world.multiworld.get_location(location_name, player)

        if required > 0:
            set_rule(
                location,
                lambda state, count=required: world.has_domains(state, count),
            )

        if required == _MAX_REGION_COPIES and exclude_tail:
            location.progress_type = LocationProgressType.EXCLUDED


def set_curated_di_rules(world: "CultOfTheLambWorld") -> None:
    """Gates the deeper curated Divine Inspiration checks on Progressive Cult copies.
    Each Cult tier raises the Shrine's capacity and how many Followers can pray.
    No excluded tail: the block brings no filler of its own."""
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}

    locations = [
        name
        for n in range(1, world.divine_inspiration_location_count + 1)
        if (name := f"Divine Inspiration {n}") in created
    ]
    if not locations:
        return

    # Quarters of the block, whatever its length
    band_size = max(1, len(locations) // 4)

    for index, location_name in enumerate(locations):
        required = min(index // band_size, _DI_CULT_TIERS)
        if required == 0:
            continue

        set_rule(
            world.multiworld.get_location(location_name, player),
            lambda state, count=required: state.has(PROGRESSIVE_CULT, player, count),
        )


def set_woolhaven_rules(world: "CultOfTheLambWorld") -> None:
    """Gates the Woolhaven tarot checks on all four Bishop locations, on top of the depth band.
    They're EXCLUDED: the logic doesn't model their chains (Koka's shop and board, Rotten
    followers)."""
    player = world.player

    for name, data in location_table.items():
        if not data.dlc or data.category != "TarotCard":
            continue
        try:
            location = world.multiworld.get_location(name, player)
        except KeyError:
            # Not in this seed: a starting card, or tarot randomization is off.
            continue
        add_rule(
            location,
            lambda state: all(
                state.can_reach_location(bishop, player)
                for bishop in BISHOP_LOCATIONS.values()
            ))
        location.progress_type = LocationProgressType.EXCLUDED


def set_building_depth_rules(world: "CultOfTheLambWorld") -> None:
    """Bands the building checks by the Divine Inspiration tier that unlocks them.
    For the modes with no tech items."""
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}

    for building in BUILDINGS:
        location_name = f"Build - {building.display}"
        if location_name not in created:
            continue

        required = _BUILDING_TIER_COPIES.get(building.tier, _MAX_REGION_COPIES)
        location = world.multiworld.get_location(location_name, player)

        if required > 0:
            set_rule(
                location,
                lambda state, count=required: world.has_domains(state, count),
            )

        # The deepest band is EXCLUDED, as in set_depth_rules
        if required == _MAX_REGION_COPIES:
            location.progress_type = LocationProgressType.EXCLUDED


def set_building_tech_rules(world: "CultOfTheLambWorld") -> None:
    """Gates each building check on the tech item that unlocks its structure.
    checks_and_techs and curated_checks only."""
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}

    for location_name, (item, count) in world.building_tech_requirements.items():
        if location_name not in created:
            continue
        set_rule(
            world.multiworld.get_location(location_name, player),
            lambda state, item=item, count=count: state.has(item, player, count),
        )


def set_building_material_rules(world: "CultOfTheLambWorld") -> None:
    """Adds each building's material source: its one region, or a Refinery.
    The region rule applies in every mode.
    The Refinery rule only where techs are items. Elsewhere the tier bands already cover it."""
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}
    refinery = None
    if world.building_tech_requirements:
        refinery = di_tech_item("Economy_Refinery", world.divine_inspiration_is_curated)

    for building in BUILDINGS:
        location_name = f"Build - {building.display}"
        if location_name not in created:
            continue
        location = world.multiworld.get_location(location_name, player)

        if building.material_region:
            add_rule(
                location,
                lambda state, region=building.material_region:
                    state.can_reach_region(region, player),
            )

        if building.needs_refinery and refinery:
            item, count = refinery
            add_rule(location, lambda state, item=item, count=count:
                     state.has(item, player, count))


def set_named_form_rules(world: "CultOfTheLambWorld") -> None:
    """A named form whose source needs a second region, on top of the one it sits in."""
    player = world.player
    for form in NAMED_FORM_CHECKS:
        for region in form.also_needs:
            add_rule(
                world.multiworld.get_location(form.location, player),
                lambda state, region=region: state.can_reach_region(region, player),
            )


def set_snail_shrine_rules(world: "CultOfTheLambWorld") -> None:
    """Snail Shrine N is the Nth shrine lit, in any order, so it needs N reachable shrines.
    Shells only come from Anura's snails.
    One shrine is at the Lonely Shack, the other four are one per hub."""
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}
    found = [hub_found_item_name(hub) for hub in TAROT_SHOP_HUBS.values()]

    for n in range(1, SNAIL_SHRINE_COUNT + 1):
        name = f"Snail Shrine {n}"
        if name not in created:
            continue
        set_rule(
            world.multiworld.get_location(name, player),
            lambda state, need=n: state.can_reach_region(SHELL_REGION, player)
            and 1 + sum(state.has(item, player) for item in found) >= need,
        )


