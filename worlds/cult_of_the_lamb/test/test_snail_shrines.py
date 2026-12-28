"""Snail Shrine N is the Nth shrine lit, so it needs Anura for Shells and N reachable shrines.

One shrine sits at the Lonely Shack and one in each hub. A hub counts once it's found, and each
open region lets you find its hub. These walk seeds through their region unlocks, pick up the
hubs that become findable, and check the reachable count at each step.
"""

from BaseClasses import CollectionState
from test.bases import WorldTestBase



class SnailTestBase(WorldTestBase):
    game = "Cult of the Lamb"
    options = {"snail_shrine_checks": True, "region_access_order": "randomized"}

    def reachable_shrines(self, copies):
        world = self.multiworld.worlds[1]
        state = CollectionState(self.multiworld)
        for name in world.domain_items()[:copies]:
            state.collect(world.create_item(name), True)
        # Picks up the Found items locked on the Discovered checks of the open regions
        state.sweep_for_advancements()
        return sum(
            self.multiworld.get_location(f"Snail Shrine {n}", 1).can_reach(state)
            for n in range(1, 6)
        )

    def expected(self, copies):
        order = self.multiworld.worlds[1].region_order
        open_regions = order[:copies + 1]
        if "Anura" not in open_regions:
            return 0
        return min(5, 1 + len(open_regions))

    def test_count_follows_open_regions(self):
        for copies in range(4):
            with self.subTest(copies=copies):
                self.assertEqual(self.reachable_shrines(copies), self.expected(copies))


class TestSnailAnuraFirst(SnailTestBase):
    options = {"snail_shrine_checks": True, "region_access_order": "vanilla_order"}

    def test_anura_position_is_covered(self):
        # Covers whichever position vanilla_order puts Anura in. The randomized class covers others.
        self.assertIn("Anura", self.multiworld.worlds[1].region_order)


class TestSnailRandomized(SnailTestBase):
    pass


class TestSnailAllUnlocked(SnailTestBase):
    options = {"snail_shrine_checks": True, "region_access_order": "all_unlocked"}

    def test_count_follows_open_regions(self):
        self.assertEqual(self.reachable_shrines(0), 5)


class TestSnailProgressive(SnailTestBase):
    # The same walk with the progressive item. Covers both kinds of region access.
    options = {"snail_shrine_checks": True, "region_access_order": "randomized",
               "region_access_items": "progressive"}


class TestNamedDomainPool(SnailTestBase):
    def test_one_item_per_locked_region(self):
        world = self.multiworld.worlds[1]
        pool = [item.name for item in self.multiworld.itempool
                if item.name.startswith("Bishop's Domain") or item.name.startswith("Progressive")]
        self.assertEqual(sorted(pool),
                         sorted(f"Bishop's Domain - {region}" for region in world.region_order[1:]))
