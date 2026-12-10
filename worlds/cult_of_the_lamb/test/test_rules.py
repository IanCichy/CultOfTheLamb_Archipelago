"""Depth bands and the excluded tail.

Keeps region access items off deep checks like "Sermon Upgrade 32".
"""

from BaseClasses import CollectionState, ItemClassification, LocationProgressType
from test.bases import WorldTestBase
from worlds.AutoWorld import call_all

from ..items import item_table
from ..locations import location_table
from ..regions import REGION_NAMES

# Blocks in the "Cult" region that get depth bands.
# Everything else gets its depth from the region graph.
BANDED_CATEGORIES = ("Sermon", "Follower", "TarotCard")


class RulesTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    def fill(self):
        """Places items. `world_setup` stops before the fill, leaving every `location.item` None."""
        from Fill import distribute_items_restrictive

        distribute_items_restrictive(self.multiworld)
        call_all(self.multiworld, "post_fill")

    @property
    def banded_locations(self):
        return [
            location
            for location in self.multiworld.get_locations(1)
            if location.name in location_table
            and location_table[location.name].category in BANDED_CATEGORIES
        ]


class TestDepthBands(RulesTestBase):
    options = {
        "randomize_tarot_cards": 1,
        "randomize_sermon_upgrades": 1,
        "follower_milestone_checks": 1,
        "snail_shrine_checks": 1,
        "region_access_order": 1,  # randomized, so progression items exist
    }

    def test_progression_never_lands_in_an_excluded_location(self):
        """Excluded locations hold no progression."""
        self.fill()

        for location in self.multiworld.get_locations(1):
            if location.progress_type != LocationProgressType.EXCLUDED:
                continue
            if location.item is None:
                continue
            self.assertNotEqual(
                location.item.classification & ItemClassification.progression,
                ItemClassification.progression,
                f"{location.item.name} is progression and landed on excluded "
                f"{location.name}",
            )

    def test_every_door_key_is_placed_outside_the_deep_tail(self):
        self.fill()

        keys = [
            location
            for location in self.multiworld.get_locations(1)
            if location.item is not None
            and location.item.name in self.multiworld.worlds[1].domain_items()
        ]
        self.assertEqual(len(keys), len(REGION_NAMES) - 1)

        for location in keys:
            self.assertNotEqual(
                location.progress_type,
                LocationProgressType.EXCLUDED,
                f"a region key landed on excluded {location.name}",
            )

    def test_tarot_cards_are_banded(self):
        """Tarot card locations get depth bands too."""
        tarot = [
            location
            for location in self.banded_locations
            if location_table[location.name].category == "TarotCard"
        ]
        self.assertGreater(len(tarot), 0)

        excluded = [
            location
            for location in tarot
            if location.progress_type == LocationProgressType.EXCLUDED
        ]
        self.assertGreater(
            len(excluded), 0, "tarot cards were never added to set_depth_rules"
        )

    def test_exclusion_stays_a_minority(self):
        """Under 30% of locations are excluded. They can't hold useful items either."""
        everything = self.multiworld.get_locations(1)
        excluded = [
            location
            for location in everything
            if location.progress_type == LocationProgressType.EXCLUDED
        ]

        self.assertGreater(len(excluded), 0)
        self.assertLess(
            len(excluded) / len(everything),
            0.30,
            "too much of the seed is filler-only",
        )

    def test_every_banded_block_still_has_reachable_shallow_locations(self):
        """Every banded block keeps some locations outside the excluded tail."""
        for category in BANDED_CATEGORIES:
            block = [
                location
                for location in self.banded_locations
                if location_table[location.name].category == category
            ]
            if not block:
                continue

            shallow = [
                location
                for location in block
                if location.progress_type != LocationProgressType.EXCLUDED
            ]
            self.assertGreater(
                len(shallow), 0, f"every {category} location ended up excluded"
            )


class TestWoolhavenLeavesBaseBandsAlone(RulesTestBase):
    """Turning Woolhaven on doesn't move any base-game location to a different band."""

    options = {
        "randomize_tarot_cards": 1,
        "randomize_sermon_upgrades": 1,
        "region_access_order": 1,  # randomized, so the bands exist
        "starting_tarot_cards": 0,  # so both seeds create the same card locations
        "goal": "narinder",
        "include_woolhaven": 1,
    }

    def band_profile(self):
        """Per base-game Sermon and TarotCard location: copies needed, and whether excluded."""
        world = self.multiworld.worlds[1]
        states = []
        for count in range(len(REGION_NAMES)):
            state = CollectionState(self.multiworld)
            for name in world.domain_items()[:count]:
                state.collect(world.create_item(name), True)
            states.append(state)

        profile = {}
        for location in self.multiworld.get_locations(1):
            data = location_table.get(location.name)
            if data is None or data.dlc or data.category not in ("Sermon", "TarotCard"):
                continue
            needed = next(
                (n for n, state in enumerate(states) if location.access_rule(state)), None)
            profile[location.name] = (needed, location.progress_type)
        return profile

    def test_base_bands_match_a_seed_without_woolhaven(self):
        with_dlc = self.band_profile()

        self.options = {**self.options, "include_woolhaven": 0}
        self.world_setup()
        without_dlc = self.band_profile()

        self.assertTrue(without_dlc)
        self.assertEqual(with_dlc, without_dlc)


class TestNoGatingMeansNoBands(RulesTestBase):
    """`all_unlocked` has no region access items, so set_depth_rules is skipped.

    Bands past the first would be unreachable."""

    options = {
        "randomize_tarot_cards": 1,
        "randomize_sermon_upgrades": 1,
        "region_access_order": 3,  # all_unlocked
    }

    def test_no_progression_items_exist(self):
        self.assertEqual(
            [
                item
                for item in self.multiworld.itempool
                if item_table[item.name].category == "Region"
            ],
            [],
        )

    def test_nothing_is_excluded(self):
        # Only the banded blocks.
        excluded = [
            location.name
            for location in self.multiworld.get_locations(1)
            if location.progress_type == LocationProgressType.EXCLUDED
            and location_table[location.name].category in ("Sermon", "TarotCard")
        ]
        self.assertEqual(excluded, [])


class TestDepthBandsProgressive(TestDepthBands):
    """The same bands when one item name opens every region."""
    options = dict(TestDepthBands.options, region_access_items="progressive")
