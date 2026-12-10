import logging
from typing import Any, Dict, List, Optional, Tuple

from BaseClasses import ItemClassification

from Options import OptionError
from worlds.AutoWorld import WebWorld, World

from .cosmetics import (
    DECORATION_CHECKS, DECORATION_ITEMS, FORM_CHECKS, FORM_ITEMS, NAMED_FORM_CHECKS,
    REGION_DECORATION_SETS,
    REGION_FORM_POOLS, decoration_location_names, form_location_names,
)
from .items import (
    BROOM_REACHABLE_LEVELS, BUILDINGS,
    CURSES, DI_CURATED_BUNDLES, DI_CURATED_ITEM_NAMES, DI_CURATED_PROGRESSIVE,
    DI_EARLY_ITEM_NAMES,
    DECORATION_UPGRADES, DI_DECORATION_BUNDLE_ITEM,
    DI_CURATED_SINGLES, DI_FREE_UPGRADES, DI_INTERNAL_BY_DISPLAY,
    DI_POINT, DI_TIER_THRESHOLDS, DIVINE_INSPIRATION,
    SERMON_ITEM_UPGRADES, TAROT_CARDS, WEAPONS, CultOfTheLambItem, EquipmentData,
    PROGRESSIVE_REGION_ACCESS, TarotCardData, create_item, domain_item_name, item_table,
    ap_item_name, di_tech_item, poolable_equipment, poolable_tarot_cards, sermon_item_counts,
    sermon_item_name, trap_table,
    weighted_filler_names,
)
from .locations import (
    BISHOP_DUNGEON_LOCATIONS, DIVINE_INSPIRATION_COUNT, FOLLOWER_MILESTONE_COUNT,
    MINIBOSS_AND_WITNESS_KEYS, SNAIL_SHRINE_COUNT, TAROT_SHOP_CARDS,
    TAROT_SHOP_HUBS,
    location_name_to_id,
    location_table,
)
from .options import (
    CultOfTheLambOptions, Decorations, DivineInspirationChecks, DivineInspirationMode,
    FAST_BUILD_MINUTES, FollowerForms,
    LegendaryWeapons, ObjectiveGuidePinning, RegionAccessItems, RegionAccessOrder, StartingCurses,
    StartingTarotPool, StartingWeapons,
)
from .regions import REGION_NAMES, SACRIFICE_GATED_REGION, create_regions
from .rules import set_rules

# The apworld version, sent in slot data and logged by the client next to its own.
# A mismatch is only logged, never refused.
# Keep in step with ArchipelagoPlugin.PluginVersion.
MOD_VERSION = "0.10.1"


class CultOfTheLambWeb(WebWorld):
    theme = "dirt"
    bug_report_page = "https://github.com/IanCichy/CultOfTheLamb_Archipelago/issues"

    # Website presets. Each one overrides only what it names; the rest stay default.
    # Generate each one again after editing it.
    # None turn on Woolhaven: a player without the DLC can't beat that seed.
    options_presets = {
        # Every randomizer on, with the whole checklist pinned.
        # Pinning everything takes two of the game's three tracker slots.
        "First Seed": {
            "goal": "bishops",
            "required_count": 4,
            "region_access_order": "vanilla_order",
            # Opens the regions in the game's own order
            "region_access_items": "progressive",
            "objective_guide_pinning": "everything",
            "divine_inspiration_mode": "checks_and_points",
            "divine_inspiration_devotion_cap": 70,
            "sermon_xp_cap": 20,
            "randomize_sermon_upgrades": True,
            "randomize_weapons": True,
            "randomize_curses": True,
            "randomize_tarot_cards": True,
            "vanilla_follower_quests": "thin_trickle",
            "broom_checks": False,
            "trap_percentage": 0,
            "fast_build": True,
            # Cosmetics unlocked, no checks
            "follower_forms": "unlock_all",
            "decorations": "unlock_all",
        },
        # ~130 locations rather than the default 218. Tarot and broom checks off.
        # curated_checks is the only mode that shortens Divine Inspiration, the biggest block.
        "Short Session": {
            "goal": "bishops",
            "required_count": 2,
            "region_access_order": "randomized_safe_start",
            "region_access_items": "named",
            "divine_inspiration_mode": "curated_checks",
            "divine_inspiration_checks": 20,
            "divine_inspiration_devotion_cap": 50,
            "sermon_xp_cap": 12,
            "randomize_tarot_cards": False,
            "tarot_shop_checks": False,
            "broom_checks": False,
            "fast_build": True,
            # Cosmetics unlocked, no checks
            "follower_forms": "unlock_all",
            "decorations": "unlock_all",
        },
        # Every block on, traps at the default 5%, caps raised but not removed.
        # Uncapped is roughly 24,000 Devotion and ~150 sermons.
        "Long Haul": {
            "goal": "narinder",
            "region_access_order": "randomized",
            "region_access_items": "named",
            "divine_inspiration_mode": "checks_and_points",
            "divine_inspiration_devotion_cap": 150,
            "sermon_xp_cap": 40,
            "randomize_sermon_upgrades": True,
            "randomize_tarot_cards": True,
            "randomize_weapons": True,
            "randomize_curses": True,
            "building_checks": True,
            "broom_checks": True,
            "snail_shrine_checks": True,
            "follower_milestone_checks": True,
            "tarot_shop_checks": True,
            "fast_build": True,
            "follower_forms": "checks",
            "decorations": "checks",
        },
        # Shuffled tree handed out as items, and one filler in five is a trap.
        # Four Witnesses needs all four Bishops dead first.
        "Chaos": {
            "goal": "witnesses",
            "required_count": 4,
            "region_access_order": "randomized",
            "region_access_items": "named",
            "divine_inspiration_mode": "checks_and_techs",
            "divine_inspiration_shuffle": "true_random",
            "divine_inspiration_devotion_cap": 70,
            "sermon_xp_cap": 20,
            "starting_tarot_cards": 3,
            "starting_tarot_pool": "any",
            "trap_percentage": 20,
            "fast_build": True,
            "follower_forms": "checks_plus_free",
            "decorations": "checks_plus_free",
        },
    }


class CultOfTheLambWorld(World):
    """
    Build a cult and crusade through four corrupted regions. Archipelago gates those regions and
    scatters the weapons, curses, sermons, tarot cards and Divine Inspiration upgrades.
    """
    game = "Cult of the Lamb"
    options_dataclass = CultOfTheLambOptions
    options: CultOfTheLambOptions
    topology_present = True

    # Lets Universal Tracker rebuild the per-seed rolls from slot data (see interpret_slot_data).
    ut_can_gen_without_yaml = True

    # On the class: an item-link group world asks for filler without running generate_early.
    weighted_filler: List[str] = weighted_filler_names()

    item_name_to_id = {name: data.code for name, data in item_table.items()}
    location_name_to_id = location_name_to_id
    item_name_groups = {
        "Weapons": {name for name, data in item_table.items() if data.category == "Weapon"},
        "Curses": {name for name, data in item_table.items() if data.category == "Curse"},
        "Tarot Cards": {name for name, data in item_table.items() if data.category == "Tarot"},
        "Relics": {name for name, data in item_table.items() if data.category == "Relic"},
        "Sermon Upgrades": {
            name for name, data in item_table.items() if data.category == "Sermon"
        },
        "Divine Inspiration": {
            name for name, data in item_table.items() if data.category == "DivineInspiration"
        },
    }

    web = CultOfTheLambWeb()

    # Per-seed picks, set once in generate_early.
    # The free region first, then the order the rest open in.
    region_order: List[str]

    # The managed set, and the ones the player starts with.
    # Starting cards and families get neither a check nor an item.
    tarot_cards: List[TarotCardData]
    starting_tarot_cards: List[TarotCardData]
    weapons: List[EquipmentData]
    starting_weapons: List[EquipmentData]
    curses: List[EquipmentData]
    starting_curses: List[EquipmentData]

    @staticmethod
    def interpret_slot_data(slot_data: Dict[str, Any]) -> Dict[str, Any]:
        """Universal Tracker hook. The return value lands in re_gen_passthrough[game]."""
        return slot_data

    def generate_early(self) -> None:
        """Per-seed choices every later step reads: region order, starting equipment and cards."""
        passthrough = getattr(self.multiworld, "re_gen_passthrough", {})
        if self.game in passthrough:
            self.load_from_slot_data(passthrough[self.game])
            return

        self.warn_about_ignored_options()
        self.region_order = self.build_region_order()
        self.tarot_cards, self.starting_tarot_cards = self.pick_tarot_cards()
        self.weapons, self.starting_weapons = self.pick_equipment(
            WEAPONS, self.options.randomize_weapons, self.options.starting_weapons.value)
        self.curses, self.starting_curses = self.pick_equipment(
            CURSES, self.options.randomize_curses, self.options.starting_curses.value)
        self.legendary_weapon_chance = self.pick_legendary_chance()

    def load_from_slot_data(self, sd: Dict[str, Any]) -> None:
        """Rebuilds generate_early's per-seed choices from slot data, for Universal Tracker.
        Options go first: regions_are_gated and divine_inspiration_is_curated read them.
        Skips the ignored-option warnings."""
        opts = self.options
        opts.goal.value = sd["goal"]
        opts.required_count.value = sd["requiredCount"]
        opts.narinder_ritual_followers.value = sd.get("narinderRitualFollowers", 20)
        opts.include_woolhaven.value = int(sd["includeWoolhaven"])
        opts.randomize_sermon_upgrades.value = int(sd["randomizeSermonUpgrades"])
        opts.follower_milestone_checks.value = int(sd["followerMilestoneChecks"])
        opts.snail_shrine_checks.value = int(sd["snailShrineChecks"])
        opts.randomize_tarot_cards.value = int(sd["randomizeTarotCards"])
        opts.tarot_shop_checks.value = int(sd["tarotShopChecks"])
        opts.randomize_weapons.value = int(sd["randomizeWeapons"])
        opts.randomize_curses.value = int(sd["randomizeCurses"])
        opts.building_checks.value = int(sd["buildingChecks"])
        opts.broom_checks.value = int(sd["broomChecks"])
        # Defaults for pre-0.10.0 seeds, which lack these keys
        opts.follower_forms.value = int(sd.get("followerForms", 0))
        opts.region_access_items.value = int(sd.get("regionAccessItems", 1))
        opts.decorations.value = int(sd.get("decorations", 0))
        opts.divine_inspiration_mode.value = sd["divineInspirationMode"]
        opts.divine_inspiration_checks.value = sd["divineInspirationLocationCount"]

        # Only regions_are_gated reads this, to test for all_unlocked.
        # The exact randomized mode isn't needed.
        opts.region_access_order.value = (
            RegionAccessOrder.option_vanilla_order if sd["randomizeRegionAccess"]
            else RegionAccessOrder.option_all_unlocked
        )

        self.region_order = list(sd["regionOrder"])
        self.legendary_weapon_chance = sd["legendaryWeaponChance"]

        # Slot-data order, not table order. The starting picks are a random sample.
        cards = {c.internal: c for c in TAROT_CARDS}
        self.tarot_cards = [cards[i] for i in sd["tarotCards"].values()]
        self.starting_tarot_cards = [cards[i] for i in sd["startingTarotCards"]]

        self.weapons, self.starting_weapons = self._equipment_from_slot_data(
            WEAPONS, sd["weaponItems"], sd["startingWeapons"])
        self.curses, self.starting_curses = self._equipment_from_slot_data(
            CURSES, sd["curseItems"], sd["startingCurses"])

    @staticmethod
    def _equipment_from_slot_data(
        table: List[EquipmentData], managed: Dict[str, str], starting: List[str],
    ) -> Tuple[List[EquipmentData], List[EquipmentData]]:
        by_internal = {e.internal: e for e in table}
        return (
            [by_internal[i] for i in managed.values()],
            [by_internal[i] for i in starting],
        )

    def warn_about_ignored_options(self) -> None:
        """Logs a warning for each option this YAML set that its other options switch off.
        Only where the value differs from the default. Each case still generates."""
        opts = self.options
        ignored: List[str] = []

        if opts.starting_tarot_cards.value > 0:
            if not opts.randomize_tarot_cards:
                ignored.append(
                    "starting_tarot_cards is set, but randomize_tarot_cards is off, so this "
                    "seed manages no cards to start you with"
                )
            elif opts.starting_tarot_pool == StartingTarotPool.option_vanilla_defaults:
                ignored.append(
                    "starting_tarot_cards is set, but starting_tarot_pool is vanilla_defaults, "
                    "which draws from the 15 cards you already begin with. Set "
                    "starting_tarot_pool to 'any' to actually get extra cards"
                )

        if opts.starting_weapons.value > StartingWeapons.range_start and not opts.randomize_weapons:
            ignored.append(
                "starting_weapons is set, but randomize_weapons is off, so the game hands out "
                "weapons on its own schedule and there is nothing to start you with"
            )

        if opts.starting_curses.value > StartingCurses.range_start and not opts.randomize_curses:
            ignored.append(
                "starting_curses is set, but randomize_curses is off, so the game hands out "
                "curses on its own schedule and there is nothing to start you with"
            )

        # Only curated_checks reads divine_inspiration_checks
        if (opts.divine_inspiration_checks.value != DivineInspirationChecks.default
                and not self.divine_inspiration_is_curated):
            ignored.append(
                f"divine_inspiration_checks is set to "
                f"{opts.divine_inspiration_checks.value}, but divine_inspiration_mode is "
                f"{opts.divine_inspiration_mode.current_key}, which always uses all "
                f"{DIVINE_INSPIRATION_COUNT}. Only curated_checks reads this option"
            )

        if opts.legendary_weapons != LegendaryWeapons.option_off and not opts.include_woolhaven:
            ignored.append(
                "legendary_weapons is set, but Legendary weapons are Woolhaven content and "
                "include_woolhaven is off, so it has been forced off"
            )

        if opts.include_woolhaven and not self.goal_reaches_all_bishops:
            ignored.append(
                "include_woolhaven is on, but this seed's goal does not need all four Bishops "
                "and Woolhaven only opens once they are dead, so its tarot card checks have "
                "been dropped rather than left sitting past the win condition. The Woolhaven "
                "sermon tiers and Battler's Bludgeon are still in, because those are earned in "
                "the base"
            )

        if not opts.archipelago_objective_guide and opts.objective_guide_pinning != ObjectiveGuidePinning.default:
            ignored.append(
                "objective_guide_pinning is set, but archipelago_objective_guide is off, so "
                "there is no checklist to pin"
            )

        for message in ignored:
            logging.warning("Cult of the Lamb (%s): %s.", self.player_name, message)

    def pick_legendary_chance(self) -> float:
        """How often a weapon offer is upgraded to its family's Legendary, 0 to 1.
        0 without Woolhaven, which owns the Legendaries."""
        if not self.options.include_woolhaven:
            return 0.0

        return {
            LegendaryWeapons.option_off: 0.0,
            LegendaryWeapons.option_rare: 0.1,
            LegendaryWeapons.option_common: 0.25,
            LegendaryWeapons.option_always: 1.0,
        }[self.options.legendary_weapons.value]

    def pick_equipment(
        self, families: List[EquipmentData], enabled, starting_count: int
    ) -> Tuple[List[EquipmentData], List[EquipmentData]]:
        """The seed's weapon or curse families, and which of them the player starts with.
        The count is clamped to the pool, so 7 weapons without Woolhaven means all 6."""
        if not enabled:
            return [], []

        pool = poolable_equipment(families, bool(self.options.include_woolhaven))
        count = min(starting_count, len(pool))
        return pool, self.random.sample(pool, count)

    def pick_tarot_cards(self) -> Tuple[List[TarotCardData], List[TarotCardData]]:
        """The seed's card set, and which of them the player starts holding."""
        if not self.options.randomize_tarot_cards:
            return [], []

        cards = poolable_tarot_cards(
            bool(self.options.include_woolhaven), self.goal_reaches_postgame
        )

        # A shop card's only location is its shop slot.
        # With shop checks off, shop cards go back to the game and buy as in vanilla.
        if not self.options.tarot_shop_checks:
            shop_cards = {
                internal
                for cards_in_hub in TAROT_SHOP_CARDS.values()
                for _, internal in cards_in_hub
            }
            cards = [c for c in cards if c.internal not in shop_cards]

        # Default cards go back to the game too.
        # Nothing that calls TarotCards.UnlockTrinket hands out a default card.
        cards = [c for c in cards if not c.default]

        if self.options.starting_tarot_pool == StartingTarotPool.option_vanilla_defaults:
            # Always empty: defaults aren't managed, and all 15 are already in hand.
            candidates = [c for c in cards if c.default]
        else:
            candidates = list(cards)

        # Clamped, not an error. warn_about_ignored_options reports it.
        count = min(self.options.starting_tarot_cards.value, len(candidates))
        starting = self.random.sample(candidates, count)

        return cards, starting

    def build_region_order(self) -> List[str]:
        """The region unlock order for this seed. Index 0 is free.
        The rest each need a region access item (see rules.set_rules).
        REGION_NAMES is already in the game's own order."""
        order = self.options.region_access_order

        if order in (RegionAccessOrder.option_vanilla_order,
                     RegionAccessOrder.option_all_unlocked):
            return list(REGION_NAMES)

        if order == RegionAccessOrder.option_randomized_safe_start:
            # Reshuffles until Silk Cradle, whose door costs a Follower sacrifice, isn't first.
            # Keeps every other order equally likely.
            while True:
                shuffled = self.random.sample(REGION_NAMES, len(REGION_NAMES))
                if shuffled[0] != SACRIFICE_GATED_REGION:
                    return shuffled

        return self.random.sample(REGION_NAMES, len(REGION_NAMES))

    @property
    def divine_inspiration_enabled(self) -> bool:
        return self.options.divine_inspiration_mode != DivineInspirationMode.option_off

    @property
    def divine_inspiration_is_curated(self) -> bool:
        """Whether this seed uses the regrouped 38-item block instead of one item per upgrade."""
        return (self.options.divine_inspiration_mode
                == DivineInspirationMode.option_curated_checks)

    @property
    def divine_inspiration_grants_upgrades(self) -> bool:
        """Whether Archipelago hands out the upgrades themselves instead of ability points.
        Both modes grant the five DI_FREE_UPGRADES at connect."""
        return self.options.divine_inspiration_mode in (
            DivineInspirationMode.option_checks_and_techs,
            DivineInspirationMode.option_curated_checks,
        )

    @property
    def divine_inspiration_location_count(self) -> int:
        """How many Divine Inspiration checks this seed creates.
        Set by the option in curated_checks, else all 69."""
        if self.divine_inspiration_is_curated:
            return self.options.divine_inspiration_checks.value
        return DIVINE_INSPIRATION_COUNT

    @property
    def decorations_are_free(self) -> bool:
        """Whether the two decoration techs are unlocked at connect instead of randomized.
        Applies in every divine_inspiration_mode, `off` included."""
        return self.options.decorations in (
            Decorations.option_unlock_all, Decorations.option_checks_plus_free)

    @property
    def domains_are_named(self) -> bool:
        return self.options.region_access_items == RegionAccessItems.option_named

    def domain_items(self) -> List[str]:
        """This seed's region access items in unlock order, one per locked region.
        A progressive seed repeats the one name. Entry N opens region_order[N + 1]."""
        locked = self.region_order[1:]
        if self.domains_are_named:
            return [domain_item_name(region) for region in locked]
        return [PROGRESSIVE_REGION_ACCESS] * len(locked)

    def has_domains(self, state, count: int) -> bool:
        """Whether this many locked regions are open, whichever items open them."""
        if count <= 0:
            return True
        if self.domains_are_named:
            # Distinct items: a duplicate from start inventory or plando can't count twice
            return state.has_from_list_unique(set(self.domain_items()), self.player, count)
        return state.has(PROGRESSIVE_REGION_ACCESS, self.player, count)

    @property
    def form_checks_on(self) -> bool:
        return self.options.follower_forms in (
            FollowerForms.option_checks, FollowerForms.option_checks_plus_free)

    @property
    def decoration_checks_on(self) -> bool:
        return self.options.decorations in (
            Decorations.option_checks, Decorations.option_checks_plus_free)

    @property
    def divine_inspiration_gives_items(self) -> Optional[List[str]]:
        """Item names that buy Divine Inspiration unlocks, or None if this mode has none.
        One name means one copy per location (checks_and_points).
        A longer list is the pool as is, one entry per copy."""
        mode = self.options.divine_inspiration_mode

        if mode == DivineInspirationMode.option_checks_and_points:
            return [DI_POINT]
        # Anything unlocked at connect has no item: the free tier-1 set, and the decoration
        # techs when decorations_are_free.
        granted = set(DI_FREE_UPGRADES)
        if self.decorations_are_free:
            granted |= set(DECORATION_UPGRADES)

        if mode == DivineInspirationMode.option_checks_and_techs:
            return [u.item_name for u in DIVINE_INSPIRATION
                    if u.internal not in granted]
        if mode == DivineInspirationMode.option_curated_checks:
            # The curated block carries both decoration techs in one bundle item
            return [name for name in DI_CURATED_ITEM_NAMES
                    if not (self.decorations_are_free and name == DI_DECORATION_BUNDLE_ITEM)]

        # off and checks_only: the player spends their own ability points
        return None

    @property
    def goal_reaches_postgame(self) -> bool:
        """Whether finishing this seed takes the player past the vanilla final boss.
        Always False: every goal ends at or before Narinder's death.
        The Mystic Cellar and the corrupted cards open after it."""
        return False

    @property
    def goal_reaches_all_bishops(self) -> bool:
        """Whether winning needs every Bishop dead, which opens Woolhaven.
        The Yngya shrine waits for four Bishops, Interaction_DLCShrine (:103).
        A Witness only appears once its Bishop is dead, MiniBossManager (:52-57)."""
        if self.options.goal == "narinder":
            return True
        # early_narinder doesn't record skipped Bishops as beaten
        return self.options.required_count.value >= len(REGION_NAMES)

    @property
    def regions_are_gated(self) -> bool:
        """False only for all_unlocked, where no access items exist at all."""
        return self.options.region_access_order != RegionAccessOrder.option_all_unlocked

    def create_regions(self) -> None:
        """Menu -> Cult -> the four crusade regions, with this seed's locations.
        Blocks whose option is off add no locations."""
        create_regions(self)

    def create_item(self, name: str) -> CultOfTheLambItem:
        """One item with its item_table classification.
        A tech a building check needs is progression, or the check reads as unreachable."""
        item = create_item(name, self.player)
        if name in self.building_tech_items:
            item.classification = ItemClassification.progression
        return item

    @property
    def building_tech_requirements(self) -> Dict[str, Tuple[str, int]]:
        """Building check -> the item that unlocks the building, and how many copies.
        Empty unless Archipelago hands out the techs. The other modes use tier bands.
        The free tier-1 buildings need nothing."""
        try:
            if not self.options.building_checks or not self.divine_inspiration_grants_upgrades:
                return {}
        except AttributeError:
            # An item-link group world has no options of its own.
            return {}

        curated = self.divine_inspiration_is_curated
        return {
            f"Build - {b.display}": di_tech_item(b.upgrade, curated)
            for b in BUILDINGS
            if b.upgrade not in DI_FREE_UPGRADES
        }

    @property
    def building_tech_items(self) -> set:
        return {item for item, _ in self.building_tech_requirements.values()}

    def create_items(self) -> None:
        item_pool: List[CultOfTheLambItem] = []

        if self.regions_are_gated:
            # One per locked region. region_order[0] is free.
            for name in self.domain_items():
                item_pool.append(self.create_item(name))

        if self.options.randomize_sermon_upgrades:
            counts = sermon_item_counts(bool(self.options.include_woolhaven))
            for name, count in counts.items():
                for _ in range(count):
                    item_pool.append(self.create_item(sermon_item_name(name)))

        # One item per managed card the player doesn't start with, matching its location
        starting = {c.display for c in self.starting_tarot_cards}
        for card in self.tarot_cards:
            if card.display not in starting:
                item_pool.append(self.create_item(card.item_name))

        # One per family the player doesn't start with, matching regions.py
        for families, begun in ((self.weapons, self.starting_weapons),
                                (self.curses, self.starting_curses)):
            held = {e.display for e in begun}
            for family in families:
                if family.display not in held:
                    item_pool.append(self.create_item(family.item_name))

        # checks_and_points: one point per location. The other modes pool their list as is.
        di_items = self.divine_inspiration_gives_items
        if di_items is not None:
            if len(di_items) == 1:
                for _ in range(self.divine_inspiration_location_count):
                    item_pool.append(self.create_item(di_items[0]))
            else:
                for name in di_items:
                    item_pool.append(self.create_item(name))

        # Cosmetic items, a random pick capped at the number of cosmetic checks.
        # Any checks left over take filler below.
        self.pooled_form_items = []
        self.pooled_decoration_items = []
        if self.form_checks_on:
            self.pooled_form_items = self.random.sample(
                FORM_ITEMS, min(len(FORM_ITEMS), sum(FORM_CHECKS.values())))
        if self.decoration_checks_on:
            self.pooled_decoration_items = self.random.sample(
                DECORATION_ITEMS, min(len(DECORATION_ITEMS), sum(DECORATION_CHECKS.values())))
        for item in self.pooled_form_items:
            item_pool.append(self.create_item(item.form_item_name))
        for item in self.pooled_decoration_items:
            item_pool.append(self.create_item(item.decoration_item_name))

        # Resource Production and Refining go in sphere 1.
        # They're the base's passive lumber and stone, and its only planks and bricks.
        # Early items don't need to be progression, Fill.py (:441).
        if self.divine_inspiration_is_curated:
            # Not PRIORITY: priority locations fill from progression only, Fill.py (:549).
            # Keep this list short. Overflow logs "Ran out of early locations" and fills normally.
            for name in DI_EARLY_ITEM_NAMES:
                self.multiworld.local_early_items[self.player][name] = 1

        # The first region access item goes in sphere 1 too, opening region_order[1].
        # Else all three can land in other games and hold the player in one region for hours.
        if self.regions_are_gated:
            self.multiworld.local_early_items[self.player][self.domain_items()[0]] = 1

        # Counts the locations this seed created, not the whole table
        remaining = len(self.multiworld.get_unfilled_locations(self.player)) - len(item_pool)

        # Fails early with the cause. Else AP fails later with "Unplaced Items remaining".
        # curated_checks brings all 38 items whatever divine_inspiration_checks is.
        if remaining < 0:
            raise OptionError(
                f"This Cult of the Lamb seed has {-remaining} more item(s) than locations to put "
                f"them in, so it can't be generated. The usual cause is "
                f"divine_inspiration_checks ({self.options.divine_inspiration_checks.value}) "
                f"being low while other check blocks are switched off - the curated Divine "
                f"Inspiration block always contributes "
                f"{len(DI_CURATED_ITEM_NAMES)} items regardless of how many checks it has. "
                f"Raise divine_inspiration_checks, or turn another check block back on."
            )

        for _ in range(remaining):
            item_pool.append(self.create_item(self.get_filler_item_name()))

        self.multiworld.itempool += item_pool

    def set_rules(self) -> None:
        """Access rules and the completion condition. See rules.py."""
        set_rules(self)

    def get_filler_item_name(self) -> str:
        """Weighted filler, or a trap at the Trap Percentage chance.
        Rolled per item, so the trap count varies between seeds."""
        if self.options.trap_percentage.value > 0 and trap_table:
            if self.random.randint(1, 100) <= self.options.trap_percentage.value:
                return self.random.choice(trap_table)
        return self.random.choice(self.weighted_filler)

    def fill_slot_data(self) -> Dict[str, Any]:
        """Every id map and option the C# client reads at connect.
        The client matches keys by exact string. Renaming one breaks it."""
        created = {location.name for location in self.multiworld.get_locations(self.player)}
        return {
            "worldVersion": MOD_VERSION,

            "goal": self.options.goal.value,
            "requiredCount": self.options.required_count.value,
            # Missing on older seeds, where the client leaves the ritual's 20 alone
            "narinderRitualFollowers": self.options.narinder_ritual_followers.value,

            # The client adds the DeathLink tag after login when this isn't off
            "deathLink": self.options.death_link.value,
            "deathLinkCooldown": self.options.death_link_cooldown.value,
            "deathLinkFaithLoss": self.options.death_link_faith_loss.value,
            "deathLinkAmnesty": self.options.death_link_amnesty.value,

            # Off blocks every achievement. Missing on older seeds, where the game's default holds.
            "allowAchievements": int(bool(self.options.allow_achievements.value)),

            # A checklist in the game's quest log. No location, item or rule.
            # The client reads each line's progress from the other keys here.
            "objectiveGuide": bool(self.options.archipelago_objective_guide.value),
            "objectiveGuidePinning": self.options.objective_guide_pinning.value,
            # How much of the game's follower-quest table stays in rotation
            "vanillaFollowerQuests": self.options.vanilla_follower_quests.value,

            # Keyed by what the client reads off each kill.
            # MiniBossController.name for minibosses and Witnesses, FollowerLocation for Bishops.
            "bossKeyLocations": {
                key: location_name_to_id[name]
                for name, key in MINIBOSS_AND_WITNESS_KEYS.items()
            },
            "bishopLocations": {
                dungeon: location_name_to_id[name]
                for name, dungeon in BISHOP_DUNGEON_LOCATIONS.items()
            },

            "randomizeRegionAccess": self.regions_are_gated,
            # The region open at start, then the order a progressive seed opens the rest
            "regionOrder": self.region_order,
            # named (0) or progressive (1), and which item opens which region when named.
            "regionAccessItems": self.options.region_access_items.value,
            "regionItems": {
                domain_item_name(region): region for region in self.region_order[1:]
            } if self.domains_are_named else {},

            "includeWoolhaven": bool(self.options.include_woolhaven.value),
            "randomizeSermonUpgrades": bool(self.options.randomize_sermon_upgrades.value),
            # "Sermon Upgrade N" ids run on from here.
            # The client maps DataManager.Doctrine_PlayerUpgrade_Level straight to a check id.
            "sermonLocationBaseId": location_name_to_id["Sermon Upgrade 1"],
            "sermonLocationCount": sum(
                1 for name, data in location_table.items()
                if data.category == "Sermon" and (self.options.include_woolhaven or not data.dlc)
            ),

            "followerMilestoneChecks": bool(self.options.follower_milestone_checks.value),
            # "Followers Recruited N" ids run on from here
            "followerLocationBaseId": location_name_to_id["Followers Recruited 1"],
            "followerLocationCount": FOLLOWER_MILESTONE_COUNT,

            "randomizeTarotCards": bool(self.options.randomize_tarot_cards.value),
            # AP name -> TarotCards.Card enum name.
            # The managed set: the client revokes these on connect and watches for unlocks.
            "tarotCards": {card.item_name: card.internal for card in self.tarot_cards},
            # Granted back right after the revoke
            "startingTarotCards": [card.internal for card in self.starting_tarot_cards],
            # Only cards whose location regions.py created.
            # The client sends no check for a managed card missing here.
            "tarotCardLocations": {
                card.internal: location_name_to_id[f"Tarot Card - {card.display}"]
                for card in self.tarot_cards
                if f"Tarot Card - {card.display}" in created
            },

            "randomizeWeapons": bool(self.options.randomize_weapons.value),
            "randomizeCurses": bool(self.options.randomize_curses.value),
            # Already 0 without Woolhaven
            "legendaryWeaponChance": self.legendary_weapon_chance,
            # AP item name -> EquipmentType. A podium only offers a family whose item has arrived.
            # Variants come with their family (a Bane Axe with the Axe).
            "weaponItems": {w.item_name: w.internal for w in self.weapons},
            "curseItems": {c.item_name: c.internal for c in self.curses},
            # Granted from the start, with no item and no location
            "startingWeapons": [w.internal for w in self.starting_weapons],
            "startingCurses": [c.internal for c in self.starting_curses],
            # Keyed by the enum name the client reads off PlayerWeapon.SetWeapon and
            # PlayerSpells.SetSpell. No starting families, matching regions.py.
            "weaponLocations": {
                w.internal: location_name_to_id[f"Weapon - {w.display}"]
                for w in self.weapons if w not in self.starting_weapons
            },
            "curseLocations": {
                c.internal: location_name_to_id[f"Curse - {c.display}"]
                for c in self.curses if c not in self.starting_curses
            },

            "divineInspirationMode": self.options.divine_inspiration_mode.value,
            "divineInspirationShuffle": self.options.divine_inspiration_shuffle.value,
            # Most Devotion one ability point may cost.
            # The client clamps DataManager.GetTargetXP to this. 0 leaves the game's curve.
            "divineInspirationDevotionCap":
                self.options.divine_inspiration_devotion_cap.value,
            # "Divine Inspiration N" ids run on from here. The Nth tree unlock is check N.
            "divineInspirationLocationBaseId": location_name_to_id["Divine Inspiration 1"],
            "divineInspirationLocationCount": self.divine_inspiration_location_count,
            # AP item name -> UpgradeSystem.Type, for checks_and_techs and curated singles
            "divineInspirationUpgrades": (
                {ap_item_name("DivineInspiration", d): DI_INTERNAL_BY_DISPLAY[d]
                 for d in DI_CURATED_SINGLES}
                if self.divine_inspiration_is_curated
                else {u.item_name: u.internal for u in DIVINE_INSPIRATION}
            ),
            # curated_checks only. A bundle grants every upgrade at once.
            # A progressive grants the Nth upgrade on the Nth copy.
            "divineInspirationBundles": (
                {g.item_name: list(g.upgrades) for g in DI_CURATED_BUNDLES}
                if self.divine_inspiration_is_curated else {}
            ),
            "divineInspirationProgressive": (
                {g.item_name: list(g.upgrades) for g in DI_CURATED_PROGRESSIVE}
                if self.divine_inspiration_is_curated else {}
            ),
            # Unlocked on connect, with no check and no item
            "divineInspirationFreeUpgrades": (
                list(DI_FREE_UPGRADES) if self.divine_inspiration_grants_upgrades else []
            ),
            # Separate from the key above, which is empty in the modes that don't hand out upgrades
            "freeDecorationUpgrades": (
                list(DECORATION_UPGRADES) if self.decorations_are_free else []
            ),
            # The techs cover fifteen decorations.
            # The client unlocks the rest from the game's table.
            "decorations": self.options.decorations.value,
            # The follower_forms mode. Its checks and items follow.
            "followerForms": self.options.follower_forms.value,
            # Pool or set name -> its check ids, lowest first.
            # The client sends one per item of that pool the save holds.
            "formLocations": {
                REGION_FORM_POOLS[region]: [location_name_to_id[n] for n in form_location_names(region)]
                for region in FORM_CHECKS
            } if self.form_checks_on else {},
            "decorationLocations": {
                REGION_DECORATION_SETS[region]: [
                    location_name_to_id[n] for n in decoration_location_names(region)]
                for region in DECORATION_CHECKS
            } if self.decoration_checks_on else {},
            # Skin -> its check, for forms with one fixed source. Sent once the save holds it.
            "namedFormLocations": {
                form.skin: location_name_to_id[form.location] for form in NAMED_FORM_CHECKS
            } if self.form_checks_on else {},
            "formItems": {c.form_item_name: c.internal for c in FORM_ITEMS},
            "decorationItems": {c.decoration_item_name: c.internal for c in DECORATION_ITEMS},
            # Forms in this seed's pool. checks_plus_free doesn't unlock these at connect.
            "pooledForms": [c.internal for c in getattr(self, "pooled_form_items", [])],

            "divineInspirationPointItem": DI_POINT,
            # Cumulative unlocks per tier, for rebuilding a shuffled tree
            "divineInspirationTierThresholds": DI_TIER_THRESHOLDS,
            # Fixed per seed. A reconnect rebuilds the same tree
            "divineInspirationShuffleSeed": self.random.getrandbits(31),

            # Pacing caps apply whether or not the matching block is randomized
            "sermonXpCap": self.options.sermon_xp_cap.value,
            # The client clamps build times to this. 0 leaves the game's own times.
            "buildTimeCap": FAST_BUILD_MINUTES if self.options.fast_build else 0,

            "buildingChecks": bool(self.options.building_checks.value),
            # Keyed by the StructureBrain.TYPES name the client reads off
            # Structures_BuildSite.Data.ToBuildType
            "buildingLocations": {
                b.internal: location_name_to_id[f"Build - {b.display}"] for b in BUILDINGS
            },

            "broomChecks": bool(self.options.broom_checks.value),
            # "Broom Level N" ids run on from here.
            # The client maps DataManager.ChoreXPLevel straight to a check id.
            "broomLocationBaseId": location_name_to_id["Broom Level 1"],
            "broomLocationCount": BROOM_REACHABLE_LEVELS,

            "snailShrineChecks": bool(self.options.snail_shrine_checks.value),
            # "Snail Shrine N" ids run on from here.
            # The client sends the Nth once N shrines hold a Shell, in any order.
            "snailLocationBaseId": location_name_to_id["Snail Shrine 1"],
            "snailLocationCount": SNAIL_SHRINE_COUNT,

            "tarotShopChecks": bool(self.options.tarot_shop_checks.value),
            # Keyed by the TarotCards.Card enum name the client reads off a BuyEntry
            "tarotShopLocations": {
                internal: location_name_to_id[f"{TAROT_SHOP_HUBS[region]} - {display}"]
                for region, cards in TAROT_SHOP_CARDS.items()
                for display, internal in cards
            },
            # Sermon item name -> the UpgradeSystem.Type names it unlocks, in order.
            # A longer list is a progressive chain: the Nth copy unlocks the Nth entry.
            "sermonUpgrades": {
                sermon_item_name(name): [
                    internal for internal, dlc in tiers
                    if self.options.include_woolhaven or not dlc
                ]
                for name, tiers in SERMON_ITEM_UPGRADES.items()
            },
        }
