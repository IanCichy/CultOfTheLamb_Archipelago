"""Tests for building checks gated on the tech that unlocks each building.

The failure this defends against is the tracker saying "in logic" for a building the player
cannot place yet, because the rule asked for region progress rather than for the tech.
"""

from BaseClasses import CollectionState
from test.bases import WorldTestBase

from ..items import BUILDINGS, DI_FREE_UPGRADES, di_tech_item


class BuildingTechTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    def tech_for(self, display):
        upgrade = next(b.upgrade for b in BUILDINGS if b.display == display)
        return di_tech_item(upgrade, self.curated)


class _TechGateMixin:
    """Shared by both modes that hand out techs as items."""

    def test_every_gated_building_has_a_tech_item(self):
        world = self.multiworld.worlds[1]
        gated = {b.display for b in BUILDINGS if b.upgrade not in DI_FREE_UPGRADES}
        self.assertEqual(
            set(world.building_tech_requirements),
            {f"Build - {name}" for name in gated})

    def test_tech_items_are_progression(self):
        world = self.multiworld.worlds[1]
        for item in self.multiworld.itempool:
            if item.name in world.building_tech_items:
                self.assertTrue(item.advancement, f"{item.name} is not progression")

    def test_kitchen_needs_its_tech_and_the_refinery(self):
        """Its cost is all refined materials, which only a Refinery makes."""
        location = "Build - Kitchen"
        item, count = self.tech_for("Kitchen")
        refinery, refinery_count = self.tech_for("Refinery")
        self.collect(self.get_items_by_name(item)[:count])
        self.assertFalse(self.can_reach_location(location))
        self.collect(self.get_items_by_name(refinery)[:refinery_count])
        self.assertTrue(self.can_reach_location(location))

    def test_every_refined_building_needs_the_refinery(self):
        refinery, _ = self.tech_for("Refinery")
        refined = [b for b in BUILDINGS if b.needs_refinery]
        self.assertEqual(len(refined), 9)
        for building in refined:
            location = f"Build - {building.display}"
            everything_but = [i for i in self.multiworld.itempool if i.name != refinery]
            state = CollectionState(self.multiworld)
            for i in everything_but:
                state.collect(i, True)
            state.sweep_for_advancements()
            self.assertFalse(state.can_reach_location(location, 1),
                             f"{location} is in logic without the Refinery")

    def test_tier_1_buildings_are_free(self):
        self.assertTrue(self.can_reach_location("Build - Farm Plot"))


class TestChecksAndTechs(_TechGateMixin, BuildingTechTestBase):
    curated = False
    options = {
        "building_checks": True,
        "divine_inspiration_mode": "checks_and_techs",
        "region_access_order": "all_unlocked",
    }


class TestCurated(_TechGateMixin, BuildingTechTestBase):
    curated = True
    options = {
        "building_checks": True,
        "divine_inspiration_mode": "curated_checks",
        "region_access_order": "all_unlocked",
    }

    def test_bundle_member_needs_the_bundle(self):
        """Janitor Station is in the Sanitation bundle, not an item of its own."""
        item, _ = self.tech_for("Janitor Station")
        self.assertEqual(item, self.tech_for("Outhouse")[0])


class TestPlayerPicksTechs(BuildingTechTestBase):
    """checks_only: no tech items exist, so the depth bands stay and nothing is reclassified."""
    curated = False
    options = {"building_checks": True, "divine_inspiration_mode": "checks_only"}

    def test_no_tech_rules(self):
        self.assertEqual(self.multiworld.worlds[1].building_tech_requirements, {})


class _MaterialRegionMixin:
    """A building that costs a material from one region's grass needs that region open."""

    def test_material_buildings_need_their_region(self):
        world = self.multiworld.worlds[1]
        domains = dict(zip(world.region_order[1:], world.domain_items()))
        tested = 0

        for building in BUILDINGS:
            region = building.material_region
            # The free region is always open, so there is nothing to withhold
            if not region or region == world.region_order[0]:
                continue

            location = f"Build - {building.display}"
            everything_but = [item for item in self.multiworld.itempool
                              if item.name != domains[region]]
            state = CollectionState(self.multiworld)
            for item in everything_but:
                state.collect(item, True)
            state.sweep_for_advancements()
            self.assertFalse(state.can_reach_location(location, 1),
                             f"{location} is in logic without {region}")
            tested += 1

        self.assertGreater(tested, 0)


class TestMaterialsWithTechs(_MaterialRegionMixin, BuildingTechTestBase):
    """vanilla_order keeps Silk Cradle locked, so the silk buildings are always tested."""
    curated = False
    options = {
        "building_checks": True,
        "divine_inspiration_mode": "checks_and_techs",
        "region_access_order": "vanilla_order",
    }


class TestMaterialsWithBands(_MaterialRegionMixin, BuildingTechTestBase):
    """checks_only bands by tier. Healing Bay's band needs two regions, not Darkwood.

    Seed 2 starts in Anchordeep with Darkwood locked. vanilla_order would start in Darkwood,
    where the Healing Bay has nothing to withhold.
    """
    curated = False
    seed = 2
    options = {
        "building_checks": True,
        "divine_inspiration_mode": "checks_only",
        "region_access_order": "randomized",
    }

    # WorldTestBase ignores a seed attribute, so it has to be passed in here
    def world_setup(self, seed=None):
        super().world_setup(self.seed)

    def test_darkwood_starts_locked(self):
        self.assertNotEqual(self.multiworld.worlds[1].region_order[0], "Darkwood")
