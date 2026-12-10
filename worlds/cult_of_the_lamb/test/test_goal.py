"""Tests for the win conditions, and for the Narinder goal in particular.

The Narinder goal is shaped differently from the other two: it is one encounter rather than N
of four, so `required_count` must not touch it, and the Gateway only opens once every Bishop
is dead - which is the whole of its logic. A completion condition that quietly ignored either
of those would still generate, and would still look right in a spoiler header.
"""

from BaseClasses import CollectionState

from ..rules import BISHOP_LOCATIONS, WITNESS_LOCATIONS
from . import CultOfTheLambTestBase


class GoalTestBase(CultOfTheLambTestBase):
    def empty_state(self):
        """A state holding nothing, so `completion_condition` is judged on its own terms."""
        state = CollectionState(self.multiworld)
        state.update_reachable_regions(1)
        return state

    @property
    def completion(self):
        return self.multiworld.completion_condition[1]


class TestNarinderGoal(GoalTestBase):
    options = {
        "goal": 2,  # narinder
        "region_access_order": 1,  # randomized, so access items exist to gate on
    }

    def test_not_complete_with_nothing(self):
        self.assertFalse(self.completion(self.empty_state()))

    def test_needs_every_region(self):
        """All four Bishops, so every region access item. One short must fail."""
        state = self.empty_state()

        # One fewer than the three copies a gated seed carries.
        for name in self.world.domain_items()[:len(BISHOP_LOCATIONS) - 2]:
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertFalse(
            self.completion(state), "the Gateway must not open with a region still shut"
        )

    def test_complete_with_all_regions(self):
        state = self.empty_state()
        for name in self.world.domain_items():
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(self.completion(state))

    def test_all_bishop_locations_exist(self):
        """The condition names these directly, and a rule naming a location that doesn't exist
        would raise rather than quietly pass - but only at completion time."""
        for name in BISHOP_LOCATIONS.values():
            self.assertIn(name, self.location_names)


class TestNarinderIgnoresRequiredCount(GoalTestBase):
    """`required_count` applies to the other two goals only. At 1 a Bishops seed would be won
    by one Bishop; Narinder must still want all four."""

    options = {
        "goal": 2,
        "required_count": 1,
        "region_access_order": 1,
    }

    def test_one_region_is_not_enough(self):
        state = self.empty_state()
        state.collect(self.get_item_by_name(self.world.domain_items()[0]), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertFalse(self.completion(state))

    def test_all_regions_still_required(self):
        state = self.empty_state()
        for name in self.world.domain_items():
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(self.completion(state))


class TestNarinderUngated(GoalTestBase):
    """all_unlocked has no access items at all, so the condition has to hold without them -
    otherwise a narinder seed on that setting would be unwinnable."""

    options = {"goal": 2, "region_access_order": 3}

    def test_complete_immediately(self):
        self.assertTrue(self.completion(self.empty_state()))


class TestNarinderVanillaOrder(GoalTestBase):
    """vanilla_order is still gated - only the sequence is fixed - so this behaves like the
    randomized case rather than like all_unlocked."""

    options = {"goal": 2, "region_access_order": 0}

    def test_not_complete_with_nothing(self):
        self.assertFalse(self.completion(self.empty_state()))

    def test_complete_with_all_regions(self):
        state = self.empty_state()
        for name in self.world.domain_items():
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(self.completion(state))


class TestNarinderSlotData(GoalTestBase):
    options = {"goal": 2}

    def test_goal_value_reaches_the_client(self):
        """The client switches on this int; GoalService.GoalNarinder is 2."""
        self.assertEqual(self.world.fill_slot_data()["goal"], 2)

    def test_no_narinder_location(self):
        """He is the win condition, not a check - a location that only fires at victory pays
        nothing, and the four Bishop locations are the logic anchor instead."""
        self.assertEqual(
            [name for name in self.location_names if "Narinder" in name], []
        )


class TestBishopsGoalUnchanged(GoalTestBase):
    options = {"goal": 0, "required_count": 2, "region_access_order": 1}

    def test_two_bishops_is_enough(self):
        state = self.empty_state()
        state.collect(self.get_item_by_name(self.world.domain_items()[0]), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(
            self.completion(state), "two regions open should satisfy a required_count of 2"
        )


class TestWitnessesGoalUnchanged(GoalTestBase):
    options = {"goal": 1, "required_count": 4, "region_access_order": 1}

    def test_needs_all_four(self):
        self.assertFalse(self.completion(self.empty_state()))

    def test_witness_locations_exist(self):
        for name in WITNESS_LOCATIONS.values():
            self.assertIn(name, self.location_names)


class TestNarinderGoalProgressive(TestNarinderGoal):
    """The same gate when one item name opens every region."""
    options = dict(TestNarinderGoal.options, region_access_items="progressive")


class TestDuplicateRegionItemCountsOnce(GoalTestBase):
    """Two copies of one region's item (start inventory, plando) still open one region."""
    options = {"region_access_order": "randomized", "region_access_items": "named"}

    def test_counts_distinct_regions(self):
        state = self.empty_state()
        name = self.world.domain_items()[0]
        for _ in range(2):
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        self.assertTrue(self.world.has_domains(state, 1))
        self.assertFalse(self.world.has_domains(state, 2))



class TestEarlyNarinderGoal(GoalTestBase):
    """Goal 3. The client opens the Gateway once required_count Bishops are dead, and Narinder
    needs no item, so the logic is the Bishops goal's count with the same required_count."""

    options = {
        "goal": "early_narinder",
        "required_count": 2,
        "region_access_order": "randomized",
    }

    def test_not_complete_with_nothing(self):
        """The free first region gives one Bishop, which is short of two."""
        self.assertFalse(self.completion(self.empty_state()))

    def test_complete_with_required_count_regions(self):
        state = self.empty_state()
        state.collect(self.get_item_by_name(self.world.domain_items()[0]), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(self.completion(state))

    def test_slot_data_carries_goal_and_count(self):
        """The client switches on goal 3 and reads requiredCount as the Gateway threshold."""
        slot_data = self.world.fill_slot_data()
        self.assertEqual(slot_data["goal"], 3)
        self.assertEqual(slot_data["requiredCount"], 2)

    def test_no_narinder_location(self):
        self.assertEqual(
            [name for name in self.location_names if "Narinder" in name], []
        )

    def test_does_not_reach_all_bishops(self):
        """Two real kills never open Woolhaven, since the skipped Bishops are not recorded."""
        self.assertFalse(self.world.goal_reaches_all_bishops)


class TestEarlyNarinderOneBishop(GoalTestBase):
    options = {
        "goal": "early_narinder",
        "required_count": 1,
        "region_access_order": "randomized",
    }

    def test_complete_with_the_free_region(self):
        self.assertTrue(self.completion(self.empty_state()))


class TestEarlyNarinderAllFour(GoalTestBase):
    """At 4 it is the Narinder goal in all but name, Woolhaven included."""

    options = {
        "goal": "early_narinder",
        "required_count": 4,
        "region_access_order": "randomized",
    }

    def test_three_regions_is_not_enough(self):
        state = self.empty_state()
        for name in self.world.domain_items()[:len(BISHOP_LOCATIONS) - 2]:
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertFalse(self.completion(state))

    def test_complete_with_all_regions(self):
        state = self.empty_state()
        for name in self.world.domain_items():
            state.collect(self.get_item_by_name(name), prevent_sweep=True)
        state.update_reachable_regions(1)
        self.assertTrue(self.completion(state))

    def test_reaches_all_bishops(self):
        self.assertTrue(self.world.goal_reaches_all_bishops)


class TestEarlyNarinderWoolhaven(GoalTestBase):
    """Woolhaven's cards drop below four Bishops, exactly as on the Bishops goal."""

    options = {
        "goal": "early_narinder",
        "required_count": 3,
        "include_woolhaven": True,
    }

    def test_generates_without_woolhaven_cards(self):
        self.assertFalse(self.world.goal_reaches_all_bishops)


class TestEarlyNarinderUngated(GoalTestBase):
    options = {"goal": "early_narinder", "required_count": 4, "region_access_order": "all_unlocked"}

    def test_complete_immediately(self):
        self.assertTrue(self.completion(self.empty_state()))


class TestEarlyNarinderProgressive(TestEarlyNarinderGoal):
    options = dict(TestEarlyNarinderGoal.options, region_access_items="progressive")


class TestGoalValuesUnchanged(GoalTestBase):
    """Saved YAMLs and the client both use these numbers, so they must never move."""

    def test_values(self):
        from ..options import Goal
        self.assertEqual(Goal.option_bishops, 0)
        self.assertEqual(Goal.option_witnesses, 1)
        self.assertEqual(Goal.option_narinder, 2)
        self.assertEqual(Goal.option_early_narinder, 3)


class TestNarinderRitualFollowersDefault(CultOfTheLambTestBase):
    options = {"goal": "narinder"}

    def test_ritual_halves_the_followers_by_default(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        self.assertEqual(slot_data["narinderRitualFollowers"], 10)


class TestNarinderRitualFollowersVanilla(CultOfTheLambTestBase):
    options = {"goal": "early_narinder", "narinder_ritual_followers": 20}

    def test_vanilla_count_reaches_the_client(self):
        slot_data = self.multiworld.worlds[1].fill_slot_data()
        self.assertEqual(slot_data["narinderRitualFollowers"], 20)
