"""Building and broom check blocks.

No building check may sit behind PleasureSystem, TailorSystem or DiscipleSystem.
PleasureSystem comes from a doctrine branch, so its buildings can stay unbuildable all seed.
"""

from test.bases import WorldTestBase

from ..items import BROOM_LEVEL_COUNT, BROOM_REACHABLE_LEVELS, BUILDINGS, DIVINE_INSPIRATION

# Structures whose upgrade sits behind a system the player may never unlock.
# Read from the F4 prerequisite dump.
EXTERNALLY_GATED_STRUCTURES = {
    "PUB", "PUB_2", "MATING_TENT", "HATCHERY_2", "DRUM_CIRCLE", "DAYCARE",
    "SHRINE",              # Re-Indoctrination Stone, behind PleasureSystem
    "TAILOR",              # behind TailorSystem
    "SHRINE_DISCIPLE_BOOST", "SHRINE_DISCIPLE_COLLECTION",  # behind DiscipleSystem
}


class BuildingTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    @property
    def location_names(self):
        return {location.name for location in self.multiworld.get_locations(1)}


class TestBuildingsOn(BuildingTestBase):
    options = {"building_checks": True}

    def test_every_building_has_a_location(self):
        names = self.location_names
        for building in BUILDINGS:
            self.assertIn(f"Build - {building.display}", names)

    def test_none_are_externally_gated(self):
        """No building check sits behind a system the player may never unlock."""
        for building in BUILDINGS:
            self.assertNotIn(
                building.internal, EXTERNALLY_GATED_STRUCTURES,
                f"{building.display} is gated behind a system the player may never unlock, so "
                "its check could be dead for the whole seed",
            )

    def test_tiers_are_real(self):
        """Each building's tier matches its Divine Inspiration upgrade.

        locations.py sorts buildings by tier, and the depth bands follow that order."""
        di_tiers = {u.display: u.tier for u in DIVINE_INSPIRATION}

        # Only buildings whose display name matches an upgrade are compared.
        checked = 0
        for building in BUILDINGS:
            if building.display in di_tiers:
                self.assertEqual(
                    building.tier, di_tiers[building.display],
                    f"{building.display} is tier {building.tier} here but "
                    f"{di_tiers[building.display]} in the Divine Inspiration table",
                )
                checked += 1

        self.assertGreater(checked, 5, "name alignment broke; this test stopped checking anything")

    def test_no_upgrade_tiers_except_shelter(self):
        """No building check is an upgrade tier, except Shelter."""
        for building in BUILDINGS:
            if building.display == "Shelter":
                continue
            self.assertFalse(
                building.internal.endswith(("_2", "_3", "_II", "_III")),
                f"{building.display} is an upgrade tier",
            )

    def test_slot_data_matches_locations(self):
        slot_data = self.world.fill_slot_data()
        names = self.location_names

        by_internal = {b.internal: b for b in BUILDINGS}
        self.assertEqual(len(slot_data["buildingLocations"]), len(BUILDINGS))

        for internal, location_id in slot_data["buildingLocations"].items():
            location = f"Build - {by_internal[internal].display}"
            self.assertIn(location, names)
            self.assertEqual(
                location_id, self.multiworld.get_location(location, 1).address)


class TestBuildingsOff(BuildingTestBase):
    options = {"building_checks": False}

    def test_no_locations(self):
        self.assertFalse([n for n in self.location_names if n.startswith("Build - ")])


class TestBroomOn(BuildingTestBase):
    options = {"broom_checks": True}

    def test_locations_and_contiguity(self):
        # Level 10 is in the table but never created: the game stops at 9.
        self.assertNotIn(
            f"Broom Level {BROOM_LEVEL_COUNT}",
            {location.name for location in self.multiworld.get_locations(1)})
        names = self.location_names
        for n in range(1, BROOM_REACHABLE_LEVELS + 1):
            self.assertIn(f"Broom Level {n}", names)

        slot_data = self.world.fill_slot_data()
        self.assertEqual(slot_data["broomLocationCount"], BROOM_REACHABLE_LEVELS)
        self.assertEqual(
            slot_data["broomLocationBaseId"],
            self.multiworld.get_location("Broom Level 1", 1).address,
        )

        # Ids are contiguous. The client sends base + ChoreXPLevel - 1.
        last = self.multiworld.get_location(f"Broom Level {BROOM_REACHABLE_LEVELS}", 1).address
        self.assertEqual(last, slot_data["broomLocationBaseId"] + BROOM_REACHABLE_LEVELS - 1)


class TestBroomOff(BuildingTestBase):
    options = {"broom_checks": False}

    def test_no_locations(self):
        self.assertFalse([n for n in self.location_names if n.startswith("Broom Level ")])


class TestBothOffWithEverythingElseOn(BuildingTestBase):
    """Both blocks off still generates the rest of the seed."""
    options = {"building_checks": False, "broom_checks": False}

    def test_generates(self):
        self.assertFalse([n for n in self.location_names if n.startswith("Build - ")])
        self.assertFalse([n for n in self.location_names if n.startswith("Broom Level ")])
        self.assertIn("Darkwood - Leshy", self.location_names)
