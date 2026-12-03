"""Follower form and decoration checks.

Each region's pool becomes numbered checks, paid for by cosmetic items. The things that can go
wrong without a crash: a check in the wrong region (wrong logic), slot data naming an id the seed
never made (a check the client sends into nothing), and checks_plus_free handing out what the
checks count (every check fires at connect).
"""

import unittest

from test.bases import WorldTestBase

from ..cosmetics import (
    DECORATION_CHECKS, DECORATION_ITEMS, FORM_CHECKS, FORM_ITEMS, NAMED_FORM_CHECKS,
    REGION_DECORATION_SETS,
    REGION_FORM_POOLS, decoration_location_names, form_location_names,
)
from ..items import item_table
from ..locations import location_name_to_id
from .test_universal_tracker import ROLLING_OPTIONS, build, world_of


class CosmeticChecksBase(WorldTestBase):
    game = "Cult of the Lamb"

    def created(self):
        return {location.name: location for location in self.multiworld.get_locations(1)}

    def pool_names(self):
        return [item.name for item in self.multiworld.itempool]


class TestBothOn(CosmeticChecksBase):
    options = {"follower_forms": "checks", "decorations": "checks"}

    def test_every_check_is_in_its_region(self):
        created = self.created()
        for region in FORM_CHECKS:
            for name in form_location_names(region):
                self.assertEqual(created[name].parent_region.name, region, name)
        for region in DECORATION_CHECKS:
            for name in decoration_location_names(region):
                self.assertEqual(created[name].parent_region.name, region, name)

    def test_one_cosmetic_item_per_check_up_to_the_list(self):
        pool = self.pool_names()
        forms = [n for n in pool if item_table[n].category == "FollowerForm"]
        decorations = [n for n in pool if item_table[n].category == "Decoration"]
        self.assertEqual(len(forms), min(len(FORM_ITEMS), sum(FORM_CHECKS.values())))
        self.assertEqual(len(decorations),
                         min(len(DECORATION_ITEMS), sum(DECORATION_CHECKS.values())))
        self.assertEqual(len(set(forms)), len(forms), "a cosmetic item was pooled twice")

    def test_slot_data_ids_are_this_seeds_locations(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        created_ids = {location.address for location in self.created().values()}
        for key in ("formLocations", "decorationLocations"):
            for pool, ids in slot_data[key].items():
                self.assertTrue(set(ids) <= created_ids, f"{key}[{pool}]")

    def test_slot_data_keys_are_the_games_pool_names(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        self.assertEqual(set(slot_data["formLocations"]), set(REGION_FORM_POOLS.values()))
        self.assertEqual(set(slot_data["decorationLocations"]),
                         set(REGION_DECORATION_SETS.values()))

    def test_ids_run_lowest_first(self):
        """The client sends ids[0..count-1], so the first id has to be check 1."""
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        for region, pool in REGION_FORM_POOLS.items():
            self.assertEqual(slot_data["formLocations"][pool],
                             [location_name_to_id[n] for n in form_location_names(region)])

    def test_named_forms_have_their_own_check(self):
        """A fixed-source form is a check of its own, in its region, and named in slot data."""
        created = self.created()
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        for form in NAMED_FORM_CHECKS:
            self.assertEqual(created[form.location].parent_region.name, form.region)
            self.assertEqual(slot_data["namedFormLocations"][form.skin],
                             location_name_to_id[form.location])

    def test_pooled_forms_are_reported(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        pooled = {c.internal for c in FORM_ITEMS if c.form_item_name in set(self.pool_names())}
        self.assertTrue(pooled, "no form items in the pool, so this checks nothing")
        self.assertEqual(set(slot_data["pooledForms"]), pooled)


class TestOffByDefault(CosmeticChecksBase):
    options = {}

    def test_no_cosmetic_locations_or_items(self):
        names = set(self.created())
        for region in FORM_CHECKS:
            self.assertFalse(set(form_location_names(region)) & names)
        for region in DECORATION_CHECKS:
            self.assertFalse(set(decoration_location_names(region)) & names)
        self.assertFalse({form.location for form in NAMED_FORM_CHECKS} & names)
        self.assertFalse([n for n in self.pool_names()
                          if item_table[n].category in ("FollowerForm", "Decoration")])

    def test_slot_data_has_no_checks(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        self.assertEqual(slot_data["formLocations"], {})
        self.assertEqual(slot_data["decorationLocations"], {})


class TestPlusFree(CosmeticChecksBase):
    options = {"follower_forms": "checks_plus_free", "decorations": "checks_plus_free"}

    def test_checks_still_exist(self):
        names = set(self.created())
        self.assertIn("Silk Cradle - Follower Form 5", names)
        self.assertIn("Anura - Decoration 5", names)

    def test_decoration_techs_are_free(self):
        self.assertTrue(self.multiworld.worlds[1].decorations_are_free)


class TestPlainChecksKeepTheTechs(CosmeticChecksBase):
    options = {"decorations": "checks"}

    def test_decoration_techs_are_not_free(self):
        self.assertFalse(self.multiworld.worlds[1].decorations_are_free)


class TestTrackerRestoresTheOptions(unittest.TestCase):
    """The options decide which locations exist, so UT has to bring them back from slot data."""

    def test_locations_match(self):
        options = dict(ROLLING_OPTIONS, follower_forms="checks", decorations="checks_plus_free")
        original = build(options, seed=4)
        # Built from defaults, so only slot data can put the checks back.
        tracker = build(ROLLING_OPTIONS, seed=666, passthrough=world_of(original).fill_slot_data())
        self.assertEqual({location.name for location in tracker.get_locations(1)},
                         {location.name for location in original.get_locations(1)})


class TestAxolotlNeedsAnchordeep(CosmeticChecksBase):
    """Darkwood is free in vanilla order, but the Axolotl also needs Anchordeep's crystals."""
    options = {"follower_forms": "checks", "region_access_order": "vanilla_order"}

    def test_needs_anchordeep_specifically(self):
        from BaseClasses import CollectionState
        from ..items import domain_item_name
        world = self.multiworld.worlds[1]
        location = self.multiworld.get_location("Pilgrim's Passage - Axolotl Form", 1)
        cases = (
            ((), False),
            (("Anura",), False),
            (("Anura", "Silk Cradle"), False),  # two regions, but not Anchordeep
            (("Anchordeep",), True),
        )
        for regions, reachable in cases:
            with self.subTest(regions=regions):
                state = CollectionState(self.multiworld)
                for region in regions:
                    state.collect(world.create_item(domain_item_name(region)), True)
                self.assertEqual(location.can_reach(state), reachable)
