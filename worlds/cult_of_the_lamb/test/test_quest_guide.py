"""The Archipelago objective guide and the vanilla follower-quest trim.

Both are client-side. The guide adds no locations or items, and the two options are independent.
"""

import unittest

from test.bases import WorldTestBase

from ..items import item_table
from ..locations import location_table


class GuideTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    def guide(self):
        data = self.world.fill_slot_data()
        return (
            data["objectiveGuide"],
            data["objectiveGuidePinning"],
            data["vanillaFollowerQuests"],
        )

    @property
    def location_names(self):
        return {location.name for location in self.multiworld.get_locations(1)}


class TestDefaults(GuideTestBase):
    options = {}

    def test_defaults(self):
        # Guide on, win condition pinned only, vanilla quests trimmed to a thin trickle.
        self.assertEqual(self.guide(), (True, 1, 1))


class TestIndependentAxes(GuideTestBase):
    """The trim is not a sub-setting of the guide."""
    options = {
        "archipelago_objective_guide": False,
        "vanilla_follower_quests": "none",
    }

    def test_trim_survives_guide_off(self):
        self.assertEqual(self.guide(), (False, 1, 3))


class TestGuideWithVanillaQuestsIntact(GuideTestBase):
    """The guide with the game's own quests unchanged is a legal seed."""
    options = {
        "archipelago_objective_guide": True,
        "vanilla_follower_quests": "unchanged",
    }

    def test_both_sent(self):
        guide, _, trim = self.guide()
        self.assertTrue(guide)
        self.assertEqual(trim, 0)


class TestPinningPassesThrough(GuideTestBase):
    options = {"objective_guide_pinning": "everything"}

    def test_value(self):
        self.assertEqual(self.guide()[1], 2)


class TestGuideCreatesNothing(unittest.TestCase):
    """Neither the location nor the item table has a guide entry.

    A plain TestCase. Both tables are module-level."""

    def test_no_guide_locations(self):
        offenders = [
            name for name in location_table
            if "Objective" in name or "Guide" in name or name.startswith("Quest ")
        ]
        self.assertFalse(offenders)

    def test_no_guide_items(self):
        offenders = [name for name in item_table if "Objective" in name or "Guide" in name]
        self.assertFalse(offenders)


class TestGuideDoesNotChangeTheSeed(GuideTestBase):
    """The location set is the same with the guide on and off.

    Reuses the seed. A new one rolls a different region order and starting tarot, weapons and
    curses, which change the locations.
    """
    options = {"archipelago_objective_guide": True}

    def test_same_locations(self):
        with_guide = self.location_names

        self.options = {**self.options, "archipelago_objective_guide": False}
        self.world_setup(self.multiworld.seed)

        self.assertEqual(with_guide, self.location_names)
