from typing import TYPE_CHECKING

from BaseClasses import LocationProgressType
from worlds.generic.Rules import add_rule, set_rule

from .items import (
    BUILDINGS, DI_GATE_ITEM, PROGRESSIVE_REGION_ACCESS, di_tech_item,
    domain_item_name,
)
from .cosmetics import NAMED_FORM_CHECKS
from .locations import SNAIL_SHRINE_COUNT, location_table
from .regions import REGION_NAMES

# The progressive item the curated Divine Inspiration block gates on, and its copy count. Read off
# the table so a renamed or retiered item can't leave the rule silently unsatisfiable.
PROGRESSIVE_CULT = DI_GATE_ITEM.item_name
_DI_CULT_TIERS = len(DI_GATE_ITEM.upgrades)

if TYPE_CHECKING:
    from . import CultOfTheLambWorld

# Region -> Bishop / Witness location names, confirmed real (see locations.py header).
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

    # world.region_order[0] is free, set in generate_early. Each region after that needs its own
    # named item, or one more progressive copy than the region before it.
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

        # Banded: these fire on filling the Devotion meter, and no item makes that faster, so
        # there is no real rule to write.
        #
        # exclude_tail=False because the block brings exactly as many items as locations and no
        # filler, so excluding its deepest band fails generation. Nothing can be blocked there
        # anyway, since that band already needs every locked region open.
        if world.divine_inspiration_enabled and not world.divine_inspiration_is_curated:
            set_depth_rules(world, "DivineInspiration", exclude_tail=False)

        # Where the player picks the techs, the multiworld can't know which buildings exist, so
        # they're banded by tier. The modes that hand out techs get a real rule instead.
        if world.options.building_checks and not world.building_tech_requirements:
            set_building_depth_rules(world)

        if world.options.broom_checks:
            set_depth_rules(world, "Broom")

    # Not gated on regions_are_gated: the rule asks for the Bishops, so it holds in an
    # all_unlocked seed too.
    if world.goal_reaches_all_bishops:
        set_woolhaven_rules(world)

    # Outside the gated block, since a tech item is a real requirement in an all_unlocked seed too.
    set_building_tech_rules(world)

    # After both building rules above, which replace a location's rule rather than add to it.
    if world.options.building_checks:
        set_building_material_rules(world)


    if world.options.snail_shrine_checks:
        set_snail_shrine_rules(world)

    if world.form_checks_on:
        set_named_form_rules(world)

    # Outside the gated block: Progressive Cult exists in every curated seed, so this rule holds
    # in an all_unlocked seed too.
    if world.divine_inspiration_is_curated:
        set_curated_di_rules(world)

    # Real item rules, so they hold in an all_unlocked seed too. set_rule overwrites, so these
    # locations must never also get a depth band.
    if world.options.randomize_weapons:
        set_equipment_rules(world, "Weapon", world.weapons, world.starting_weapons)
    if world.options.randomize_curses:
        set_equipment_rules(world, "Curse", world.curses, world.starting_curses)


    # Reaching a Bishop/Witness location counts as beating it, the standard AP assumption, so
    # victory is a reachable count rather than a synthetic "defeated" item.
    if world.options.goal == "narinder":
        # Narinder has no location, because a check that fires at the win pays nothing. The
        # Gateway opens only after all four Bishops are dead, so this is the same statement.
        multiworld.completion_condition[player] = lambda state: all(
            state.can_reach_location(location_name, player)
            for location_name in BISHOP_LOCATIONS.values()
        )
        return

    # early_narinder counts Bishops too. Once that many are dead the client opens the
    # Gateway, and the Narinder fight behind it needs no item, so the count is the whole rule.
    track = WITNESS_LOCATIONS if world.options.goal == "witnesses" else BISHOP_LOCATIONS
    required = world.options.required_count.value
    multiworld.completion_condition[player] = lambda state: sum(
        1 for location_name in track.values() if state.can_reach_location(location_name, player)
    ) >= required


# Bishop's Domain items in a gated seed, named or progressive: one per region after the free first.
# The deepest band requires all of them, which is what stops the last copy being buried.
_MAX_REGION_COPIES = len(REGION_NAMES) - 1

# Bands per repeatable block: 0, 1, 2 ... _MAX_REGION_COPIES locked regions open.
_BANDS = _MAX_REGION_COPIES + 1

# Divine Inspiration tier -> locked regions a building check needs open. Five tiers but only
# three locked regions, so the top two share the deepest band.
_BUILDING_TIER_COPIES = {1: 0, 2: 1, 3: 2, 4: 3, 5: 3}

# The only region whose dungeons have the snails that drop Shells.
SHELL_REGION = "Anura"


def set_equipment_rules(world: "CultOfTheLambWorld", prefix, families, starting) -> None:
    """Gate each weapon/curse check on the item that unlocks its family.

    The client filters what podiums may offer, so a family can't be equipped until its item
    arrives. That is a real constraint, so these skip the depth bands. Starting families have
    no location to gate.
    """
    player = world.player
    already = {e.display for e in starting}

    for family in families:
        if family.display in already:
            continue
        set_rule(
            # The location keeps the game's own name. The rule names the AP item, which carries
            # its category prefix. They are deliberately different strings.
            world.multiworld.get_location(f"{prefix} - {family.display}", player),
            lambda state, name=family.item_name: state.has(name, player),
        )


def set_depth_rules(
    world: "CultOfTheLambWorld", category: str, exclude_tail: bool = True
) -> None:
    """Spread a repeatable "Cult" block across spheres, and keep progression out of its tail.

    "Cult" is free from the start, so without bands the fill could put a region unlock at
    "Sermon Upgrade 32". The deepest band needs every locked region open, so the last unlock has
    nowhere late to go, and it is EXCLUDED so progression lands on bosses and shops instead.

    Only called when regions are gated. Otherwise no Bishop's Domain items exist.
    """
    player = world.player
    include_dlc = bool(world.options.include_woolhaven)

    # location_table order defines "deeper". Filtered to what this seed created, since
    # create_regions drops some locations, such as starting cards.
    created = {location.name for location in world.multiworld.get_locations(player)}

    locations = [
        name for name, data in location_table.items()
        if data.category == category
        and (include_dlc or not data.dlc)
        and name in created
    ]
    if not locations:
        return

    # Base-game locations are banded on the base-game count alone, so turning Woolhaven on doesn't
    # make them shallower. DLC ones are banded by their place in the whole list.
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
    """Gate the deeper curated Divine Inspiration checks on Progressive Cult.

    Each Cult tier raises the Shrine's capacity and how many Followers can pray, so the tier held
    sets how fast this block pays out. No excluded tail: the block brings no filler of its own, so
    excluding its deepest quarter fails generation.
    """
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}

    locations = [
        name
        for n in range(1, world.divine_inspiration_location_count + 1)
        if (name := f"Divine Inspiration {n}") in created
    ]
    if not locations:
        return

    # Quarters, so the requirement tracks the block's length rather than a fixed cutoff. The
    # length is a YAML range and can be anything from 5 to 69.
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
    """Puts Woolhaven's tarot cards behind all four Bishops, and excludes them.

    Reaching Woolhaven takes the Bishops, and its cards then need long Woolhaven chains (Koka's
    shop and board, Rotten followers) that the logic doesn't model, so nothing that matters may
    sit there. Asks for the Bishop locations, which carry their own gates, and uses add_rule to
    keep the depth band.
    """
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
    """Band the building checks by the Divine Inspiration tier that unlocks them.

    Pacing, not logic: the real rule would name the unlocking item, which these modes don't have.
    """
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

        # The deepest band is excluded rather than called unreachable, as in set_depth_rules.
        if required == _MAX_REGION_COPIES:
            location.progress_type = LocationProgressType.EXCLUDED


def set_building_tech_rules(world: "CultOfTheLambWorld") -> None:
    """Gate each building check on the item that unlocks its structure.

    Only in checks_and_techs and curated_checks. The table is the type StructuresData.GetUnlocked
    checks before the structure can be placed.
    """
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
    """A building also needs what its materials come from: one region's crop, or a Refinery.

    The region in every mode, since the tech modes ask only for the tech and the bands only count
    regions. The Refinery only where techs are items: in the points modes the bands already put
    these at or past the Refinery's tier, and it is that tier's central node.
    """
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
    """Snail Shrine N is the Nth shrine lit, in any order, so it needs N shrines you can reach.

    Shells only come from Anura's snails, and there is one shrine at the Lonely Shack plus one in
    each region's hub. With Anura open that is two shrines, and each other open region adds one.
    """
    player = world.player
    created = {location.name for location in world.multiworld.get_locations(player)}
    others = [region for region in REGION_NAMES if region != SHELL_REGION]

    for n in range(1, SNAIL_SHRINE_COUNT + 1):
        name = f"Snail Shrine {n}"
        if name not in created:
            continue
        set_rule(
            world.multiworld.get_location(name, player),
            lambda state, extra=max(0, n - 2): state.can_reach_region(SHELL_REGION, player)
            and sum(state.can_reach_region(region, player) for region in others) >= extra,
        )


