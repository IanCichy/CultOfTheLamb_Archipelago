"""Divine Inspiration tree.

The block is 69 locations whose items change per mode. These check that:
- each mode creates the same 69 locations (none when off, the option's count when curated);
- the item pool matches the mode;
- outside curated_checks only the building techs are progression. The checks fire on
  filling the Devotion meter, and no item makes that faster;
- the shuffle moves no item or location.
"""

import unittest

from BaseClasses import LocationProgressType
from test.bases import WorldTestBase

from ..items import (
    DI_CURATED_BUNDLES, DI_CURATED_ITEM_NAMES, DI_CURATED_PROGRESSIVE, DI_CURATED_SINGLES,
    DI_FREE_UPGRADES, DI_INTERNAL_BY_DISPLAY, DI_POINT, DIVINE_INSPIRATION, ap_item_name,
)
from ..locations import DIVINE_INSPIRATION_COUNT
from ..options import DivineInspirationChecks
from ..rules import PROGRESSIVE_CULT

# PROGRESSIVE_CULT comes from rules.py. The rule and the pool must name the same item.
PROGRESSIVE_SHRINE_FLAME = ap_item_name("DivineInspiration", "Progressive Shrine Flame")
PROGRESSIVE_RESOURCE_PRODUCTION = ap_item_name("DivineInspiration", "Resource Production")
REFINING = ap_item_name("DivineInspiration", "Refining")


class DITestBase(WorldTestBase):
    game = "Cult of the Lamb"

    @property
    def location_names(self):
        return {location.name for location in self.multiworld.get_locations(1)}

    @property
    def item_names(self):
        return [item.name for item in self.multiworld.itempool]

    @property
    def di_locations(self):
        return sorted(n for n in self.location_names if n.startswith("Divine Inspiration "))

    def assert_locations_exist(self):
        self.assertEqual(len(self.di_locations), DIVINE_INSPIRATION_COUNT)
        for n in (1, DIVINE_INSPIRATION_COUNT):
            self.assertIn(f"Divine Inspiration {n}", self.location_names)

    def assert_items_are_not_gates(self, item_names):
        """No Divine Inspiration location needs any of these items.

        Removes them from an all-items state and checks the locations are still reachable.
        """
        state = self.multiworld.get_all_state()
        for name in item_names:
            for _ in range(sum(1 for i in self.multiworld.itempool if i.name == name)):
                state.remove(self.world.create_item(name))

        for n in (1, 2, 35, DIVINE_INSPIRATION_COUNT):
            location = self.multiworld.get_location(f"Divine Inspiration {n}", 1)
            self.assertTrue(
                location.can_reach(state),
                f"Divine Inspiration {n} needs a Divine Inspiration item - the checks fire on "
                "filling the Devotion meter, which no item affects",
            )

    def assert_items_are_useful_not_progression(self, item_names):
        """None of these are progression. No rule names them."""
        for name in set(item_names):
            item = self.world.create_item(name)
            self.assertFalse(
                item.advancement,
                f"{name} is marked progression but no rule references it",
            )


class TestOff(DITestBase):
    options = {"divine_inspiration_mode": "off"}

    def test_no_block_at_all(self):
        self.assertFalse(self.di_locations)
        self.assertIsNone(self.world.divine_inspiration_gives_items)
        self.assertFalse([n for n in self.item_names if n == DI_POINT])
        for upgrade in DIVINE_INSPIRATION:
            self.assertNotIn(upgrade.item_name, self.item_names)


class TestChecksOnly(DITestBase):
    """checks_only: checks but no items. The player spends their own points."""
    options = {"divine_inspiration_mode": "checks_only"}

    def test_locations_without_items(self):
        self.assert_locations_exist()
        self.assertIsNone(self.world.divine_inspiration_gives_items)
        self.assertNotIn(DI_POINT, self.item_names)
        for upgrade in DIVINE_INSPIRATION:
            self.assertNotIn(upgrade.item_name, self.item_names)


class TestChecksAndPoints(DITestBase):
    """One item name, one copy per location."""
    options = {"divine_inspiration_mode": "checks_and_points"}

    def test_point_items(self):
        self.assert_locations_exist()
        self.assertEqual(self.world.divine_inspiration_gives_items, [DI_POINT])
        self.assertEqual(
            sum(1 for n in self.item_names if n == DI_POINT), DIVINE_INSPIRATION_COUNT)

        # The player picks the techs in this mode. None are items.
        for upgrade in DIVINE_INSPIRATION:
            self.assertNotIn(upgrade.item_name, self.item_names)

    def test_points_do_not_gate_the_checks(self):
        self.assert_items_are_not_gates([DI_POINT])
        self.assert_items_are_useful_not_progression([DI_POINT])


class TestChecksAndTechs(DITestBase):
    """checks_and_techs: one item per upgrade, none for the five free ones."""
    options = {"divine_inspiration_mode": "checks_and_techs"}

    def test_tech_items(self):
        self.assert_locations_exist()
        pool = self.item_names
        self.assertNotIn(DI_POINT, pool)

        for upgrade in DIVINE_INSPIRATION:
            # The five free upgrades are granted on connect, not pooled
            expected = 0 if upgrade.internal in DI_FREE_UPGRADES else 1
            self.assertEqual(sum(1 for n in pool if n == upgrade.item_name), expected,
                             f"{upgrade.item_name} should appear exactly {expected} time(s)")

    def test_techs_do_not_gate_the_checks(self):
        names = [u.item_name for u in DIVINE_INSPIRATION]
        self.assert_items_are_not_gates(names)

        # A building check's rule names its tech. Those techs are progression
        # (test_building_techs.py covers them).
        self.assert_items_are_useful_not_progression(
            [n for n in names if n not in self.world.building_tech_items])


class TestShuffleIsLogicNeutral(DITestBase):
    """The shuffle rearranges tiers client-side and changes no item or rule."""
    options = {"divine_inspiration_mode": "checks_and_techs",
               "divine_inspiration_shuffle": "true_random"}

    def test_same_shape_as_unshuffled(self):
        self.assert_locations_exist()
        for upgrade in DIVINE_INSPIRATION:
            if upgrade.internal in DI_FREE_UPGRADES:
                continue
            self.assertIn(upgrade.item_name, self.item_names)

    def test_rules_unchanged(self):
        self.assert_items_are_not_gates([u.item_name for u in DIVINE_INSPIRATION])


class TestAllUnlockedRegions(DITestBase):
    """all_unlocked skips set_depth_rules. The block has no rules and still generates."""
    options = {"divine_inspiration_mode": "checks_and_techs",
               "region_access_order": "all_unlocked"}

    def test_generates_without_bands(self):
        self.assert_locations_exist()
        self.assert_items_are_not_gates([u.item_name for u in DIVINE_INSPIRATION])


class TestSlotData(DITestBase):
    options = {"divine_inspiration_mode": "checks_and_techs"}

    def test_agrees_with_locations(self):
        slot_data = self.world.fill_slot_data()

        self.assertEqual(slot_data["divineInspirationLocationCount"], DIVINE_INSPIRATION_COUNT)
        self.assertEqual(
            slot_data["divineInspirationLocationBaseId"],
            self.multiworld.get_location("Divine Inspiration 1", 1).address,
        )

        # Ids are contiguous. The client sends base + N - 1 for N unlocks.
        last = self.multiworld.get_location(
            f"Divine Inspiration {DIVINE_INSPIRATION_COUNT}", 1).address
        self.assertEqual(
            last, slot_data["divineInspirationLocationBaseId"] + DIVINE_INSPIRATION_COUNT - 1)

    def test_upgrade_mapping_is_complete(self):
        mapping = self.world.fill_slot_data()["divineInspirationUpgrades"]
        self.assertEqual(len(mapping), DIVINE_INSPIRATION_COUNT)
        for upgrade in DIVINE_INSPIRATION:
            self.assertEqual(mapping[upgrade.item_name], upgrade.internal)

    def test_thresholds(self):
        """The game's tier thresholds, read from an F4 dump."""
        self.assertEqual(
            self.world.fill_slot_data()["divineInspirationTierThresholds"], [0, 4, 10, 20, 25])

    def test_devotion_cap_reaches_slot_data(self):
        """The default cap of 70 reaches slot data."""
        self.assertEqual(self.world.fill_slot_data()["divineInspirationDevotionCap"], 70)


class TestDevotionCapOff(DITestBase):
    """0 leaves the game's economy alone. The client skips the clamp."""
    options = {"divine_inspiration_devotion_cap": 0}

    def test_zero_passes_through(self):
        self.assertEqual(self.world.fill_slot_data()["divineInspirationDevotionCap"], 0)


# ---------------------------------------------------------------------------
# curated_checks
# ---------------------------------------------------------------------------
#
# The regrouped block: the 69 upgrades as 38 items, a shorter location list and five free upgrades.
# Its Progressive Cult item is progression and gates the block's deeper checks.


class TestCuratedTablesCoverEverything(unittest.TestCase):
    """Table tests, no world. The curated tables claim every upgrade exactly once.

    A misspelled internal name still generates, and that upgrade never unlocks in game.
    """

    def test_every_upgrade_claimed_exactly_once(self):
        claimed = (
            list(DI_FREE_UPGRADES)
            + [name for g in DI_CURATED_PROGRESSIVE for name in g.upgrades]
            + [name for g in DI_CURATED_BUNDLES for name in g.upgrades]
            + [DI_INTERNAL_BY_DISPLAY[d] for d in DI_CURATED_SINGLES]
        )
        self.assertEqual(len(claimed), len(set(claimed)), "an upgrade is claimed twice")
        self.assertEqual(set(claimed), {u.internal for u in DIVINE_INSPIRATION})
        self.assertEqual(len(claimed), DIVINE_INSPIRATION_COUNT)

    def test_block_may_be_shorter_than_its_own_item_count(self):
        """The option's floor is below the curated item count.

        Items go into the general pool, not onto their own block. Location-only checks elsewhere
        (buildings, followers, broom, snail shrines, bosses) take them in place of filler.
        """
        self.assertLess(DivineInspirationChecks.range_start, len(DI_CURATED_ITEM_NAMES))

    def test_progressive_families_contribute_one_item_per_tier(self):
        for group in DI_CURATED_PROGRESSIVE:
            self.assertEqual(
                sum(1 for n in DI_CURATED_ITEM_NAMES if n == group.item_name),
                len(group.upgrades))

    def test_singles_reuse_existing_item_names(self):
        """Singles reuse DIVINE_INSPIRATION's item names and ids."""
        for display in DI_CURATED_SINGLES:
            self.assertIn(display, DI_INTERNAL_BY_DISPLAY)

    def test_bundle_names_do_not_collide_with_single_upgrade_names(self):
        """A collision would silently overwrite the earlier item_table entry."""
        existing = set(DI_INTERNAL_BY_DISPLAY)
        for group in DI_CURATED_PROGRESSIVE + DI_CURATED_BUNDLES:
            self.assertNotIn(group.display, existing, f"{group.display} collides")


class TestCuratedChecks(DITestBase):
    options = {"divine_inspiration_mode": "curated_checks"}

    def test_block_is_shortened_to_the_option(self):
        self.assertEqual(len(self.di_locations), DivineInspirationChecks.default)
        self.assertIn("Divine Inspiration 1", self.location_names)
        self.assertIn(f"Divine Inspiration {DivineInspirationChecks.default}",
                      self.location_names)
        # The tail beyond the seed's count must not exist, or it would be unreachable.
        self.assertNotIn(f"Divine Inspiration {DIVINE_INSPIRATION_COUNT}", self.location_names)

    def test_pool_is_the_curated_items(self):
        pool = self.item_names
        self.assertNotIn(DI_POINT, pool)

        for name in set(DI_CURATED_ITEM_NAMES):
            expected = sum(1 for n in DI_CURATED_ITEM_NAMES if n == name)
            self.assertEqual(sum(1 for n in pool if n == name), expected,
                             f"{name} should appear {expected} time(s)")

    def test_free_upgrades_are_not_items(self):
        """The free upgrades are granted on connect, so none are items."""
        free_displays = {
            u.item_name for u in DIVINE_INSPIRATION if u.internal in DI_FREE_UPGRADES}
        for display in free_displays:
            self.assertNotIn(display, self.item_names)

    def test_progressive_cult_is_progression(self):
        """Progressive Cult is progression. rules.py names it.

        The fill's state sweep ignores non-progression items. Its locations would be unreachable."""
        self.assertTrue(self.world.create_item(PROGRESSIVE_CULT).advancement)

    def test_shrine_flame_is_not_progression(self):
        """No rule names it, so it stays useful like the rest of the block."""
        self.assertFalse(self.world.create_item(PROGRESSIVE_SHRINE_FLAME).advancement)

    def test_deeper_checks_need_progressive_cult(self):
        """The deepest checks need Progressive Cult, so it can't be the last item found."""
        state = self.multiworld.get_all_state()
        for _ in range(3):
            state.remove(self.world.create_item(PROGRESSIVE_CULT))

        first = self.multiworld.get_location("Divine Inspiration 1", 1)
        self.assertTrue(first.can_reach(state), "the opening checks must not be gated")

        last = self.multiworld.get_location(
            f"Divine Inspiration {DivineInspirationChecks.default}", 1)
        self.assertFalse(
            last.can_reach(state),
            "the deepest checks should require Progressive Cult - without that rule the item "
            "governing this block's Devotion rate can be placed last",
        )

    def test_no_excluded_tail(self):
        """No curated location is excluded. The block brings 38 items for 30 default locations."""
        for n in range(1, DivineInspirationChecks.default + 1):
            location = self.multiworld.get_location(f"Divine Inspiration {n}", 1)
            self.assertNotEqual(location.progress_type, LocationProgressType.EXCLUDED)

    def test_slot_data_round_trips_the_tables(self):
        slot_data = self.world.fill_slot_data()

        self.assertEqual(slot_data["divineInspirationLocationCount"],
                         DivineInspirationChecks.default)
        self.assertEqual(sorted(slot_data["divineInspirationFreeUpgrades"]),
                         sorted(DI_FREE_UPGRADES))

        bundles = slot_data["divineInspirationBundles"]
        self.assertEqual(len(bundles), len(DI_CURATED_BUNDLES))
        for group in DI_CURATED_BUNDLES:
            self.assertEqual(bundles[group.item_name], list(group.upgrades))

        progressive = slot_data["divineInspirationProgressive"]
        self.assertEqual(len(progressive), len(DI_CURATED_PROGRESSIVE))
        for group in DI_CURATED_PROGRESSIVE:
            self.assertEqual(progressive[group.item_name], list(group.upgrades))

        singles = slot_data["divineInspirationUpgrades"]
        self.assertEqual(len(singles), len(DI_CURATED_SINGLES))
        for display in DI_CURATED_SINGLES:
            self.assertEqual(
                singles[ap_item_name("DivineInspiration", display)],
                DI_INTERNAL_BY_DISPLAY[display])

        # Every upgrade the client could be asked to grant, across all three maps plus the free
        # list, is still exactly the 69.
        reachable = (
            set(slot_data["divineInspirationFreeUpgrades"])
            | {n for names in bundles.values() for n in names}
            | {n for names in progressive.values() for n in names}
            | set(singles.values())
        )
        self.assertEqual(reachable, {u.internal for u in DIVINE_INSPIRATION})


class TestCuratedEarlyItems(DITestBase):
    """Resource Production and Refining are pinned to sphere 1.

    One gives passive lumber and stone. The other is the only source of planks and bricks.
    """
    options = {"divine_inspiration_mode": "curated_checks"}

    def test_declared_early(self):
        early = self.multiworld.local_early_items[1]
        self.assertEqual(early.get(PROGRESSIVE_RESOURCE_PRODUCTION), 1)
        self.assertEqual(early.get(REFINING), 1)


class TestCuratedShortestBlock(DITestBase):
    """The shortest block, 5 checks for 38 items.

    Every item is still pooled and the Cult gate still divides the block.
    """
    options = {"divine_inspiration_mode": "curated_checks",
               "divine_inspiration_checks": DivineInspirationChecks.range_start}

    def test_short_block_still_pools_every_item(self):
        self.assertEqual(len(self.di_locations), DivineInspirationChecks.range_start)

        pool = self.item_names
        for name in set(DI_CURATED_ITEM_NAMES):
            expected = sum(1 for n in DI_CURATED_ITEM_NAMES if n == name)
            self.assertEqual(sum(1 for n in pool if n == name), expected,
                             f"{name} should still appear {expected} time(s) in a 5-check block")

    def test_cult_gate_still_divides(self):
        state = self.multiworld.get_all_state()
        for _ in range(3):
            state.remove(self.world.create_item(PROGRESSIVE_CULT))

        first = self.multiworld.get_location("Divine Inspiration 1", 1)
        last = self.multiworld.get_location(
            f"Divine Inspiration {DivineInspirationChecks.range_start}", 1)
        self.assertTrue(first.can_reach(state))
        self.assertFalse(last.can_reach(state))


class TestCuratedLongestBlock(DITestBase):
    options = {"divine_inspiration_mode": "curated_checks",
               "divine_inspiration_checks": DivineInspirationChecks.range_end}

    def test_full_length_block_still_generates(self):
        self.assertEqual(len(self.di_locations), DIVINE_INSPIRATION_COUNT)


class TestCuratedRulesSurviveAllUnlocked(DITestBase):
    """The Cult gate still applies with all_unlocked, where the depth bands are skipped.

    Depth bands need region access items. Progressive Cult exists in every curated seed.
    """
    options = {"divine_inspiration_mode": "curated_checks",
               "region_access_order": "all_unlocked"}

    def test_gate_still_applies(self):
        state = self.multiworld.get_all_state()
        for _ in range(3):
            state.remove(self.world.create_item(PROGRESSIVE_CULT))

        last = self.multiworld.get_location(
            f"Divine Inspiration {DivineInspirationChecks.default}", 1)
        self.assertFalse(last.can_reach(state),
                         "the Cult gate was dropped along with the depth bands")


class TestOtherModesIgnoreTheCheckCount(DITestBase):
    """divine_inspiration_checks doesn't shorten the other modes' blocks."""
    options = {"divine_inspiration_mode": "checks_and_techs",
               "divine_inspiration_checks": 38}

    def test_still_sixty_nine(self):
        self.assert_locations_exist()
        self.assertEqual(
            self.world.fill_slot_data()["divineInspirationLocationCount"],
            DIVINE_INSPIRATION_COUNT)
        # The curated-only slot data stays empty.
        slot_data = self.world.fill_slot_data()
        self.assertEqual(slot_data["divineInspirationBundles"], {})
        self.assertEqual(slot_data["divineInspirationProgressive"], {})
        # Both granting modes free the same five. Not curated-only
        self.assertEqual(sorted(slot_data["divineInspirationFreeUpgrades"]),
                         sorted(DI_FREE_UPGRADES))
