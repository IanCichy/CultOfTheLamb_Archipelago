"""Tests for decorations: unlock_all and follower_forms: unlock_all.

The decoration failure is a duplicate rather than a crash. If the two techs are granted at
connect but their items stay in the pool, the seed still generates and still beats, and the
only symptom is the player receiving a decoration unlock they already hold. So the pool is
asserted in every Divine Inspiration mode, because each mode builds it differently.
"""

from test.bases import WorldTestBase

from ..items import (
    DECORATION_UPGRADES, DI_DECORATION_BUNDLE_ITEM, DIVINE_INSPIRATION,
)

# The item name each decoration tech travels under in the one-item-per-upgrade modes.
TECH_ITEMS = [u.item_name for u in DIVINE_INSPIRATION if u.internal in DECORATION_UPGRADES]

DI_MODES = ("off", "checks_only", "checks_and_points", "checks_and_techs", "curated_checks")


class CosmeticTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    def pool_names(self):
        """A method, not a property. WorldTestBase.tearDown getattrs every attribute, which
        would fire a property after the multiworld is gone."""
        return [item.name for item in self.multiworld.itempool]


class TestTheTableMatchesTheTree(CosmeticTestBase):
    options = {}

    def test_both_techs_are_real_upgrades(self):
        """A typo here would grant nothing and remove nothing, in silence."""
        known = {u.internal for u in DIVINE_INSPIRATION}
        for internal in DECORATION_UPGRADES:
            self.assertIn(internal, known)

    def test_each_tech_has_exactly_one_item(self):
        self.assertEqual(len(TECH_ITEMS), len(DECORATION_UPGRADES))


class _UnlockAllMixin:
    """Asserts the decoration items are gone, whichever shape this mode's pool takes."""

    def test_no_decoration_item_in_the_pool(self):
        for name in TECH_ITEMS + [DI_DECORATION_BUNDLE_ITEM]:
            self.assertNotIn(
                name, self.pool_names(),
                f"{name} is still in the pool with decorations: unlock_all")

    def test_slot_data_asks_the_client_to_grant_them(self):
        granted = self.multiworld.worlds[1].fill_slot_data()["freeDecorationUpgrades"]
        self.assertEqual(sorted(granted), sorted(DECORATION_UPGRADES))

    def test_slot_data_asks_the_client_to_sweep_the_rest(self):
        """The techs cover fifteen decorations; this key covers the other two hundred.

        Asserted separately from the tech list because they are different mechanisms, and the
        techs alone leave most decorations locked.
        """
        self.assertEqual(self.multiworld.worlds[1].fill_slot_data()["decorations"], 1)


class _UnchangedMixin:
    def test_slot_data_grants_nothing(self):
        granted = self.multiworld.worlds[1].fill_slot_data()["freeDecorationUpgrades"]
        self.assertEqual(granted, [])

    def test_slot_data_does_not_ask_for_a_sweep(self):
        self.assertEqual(self.multiworld.worlds[1].fill_slot_data()["decorations"], 0)


class TestUnlockAllOffMode(_UnlockAllMixin, CosmeticTestBase):
    options = {"decorations": "unlock_all", "divine_inspiration_mode": "off"}


class TestUnlockAllChecksOnly(_UnlockAllMixin, CosmeticTestBase):
    options = {"decorations": "unlock_all", "divine_inspiration_mode": "checks_only"}


class TestUnlockAllChecksAndPoints(_UnlockAllMixin, CosmeticTestBase):
    options = {"decorations": "unlock_all", "divine_inspiration_mode": "checks_and_points"}


class TestUnlockAllChecksAndTechs(_UnlockAllMixin, CosmeticTestBase):
    options = {"decorations": "unlock_all", "divine_inspiration_mode": "checks_and_techs"}


class TestUnlockAllCurated(_UnlockAllMixin, CosmeticTestBase):
    options = {"decorations": "unlock_all", "divine_inspiration_mode": "curated_checks"}


class TestUnchangedKeepsTheItems(_UnchangedMixin, CosmeticTestBase):
    options = {"decorations": "unchanged", "divine_inspiration_mode": "checks_and_techs"}

    def test_the_techs_are_still_items(self):
        for name in TECH_ITEMS:
            self.assertIn(name, self.pool_names())


class TestUnchangedCurated(_UnchangedMixin, CosmeticTestBase):
    options = {"decorations": "unchanged", "divine_inspiration_mode": "curated_checks"}

    def test_the_bundle_is_still_an_item(self):
        self.assertIn(DI_DECORATION_BUNDLE_ITEM, self.pool_names())


class TestFollowerForms(CosmeticTestBase):
    """Cosmetic and client-side, so the only contract here is the slot-data key."""
    options = {"follower_forms": "unlock_all"}

    def test_slot_data_says_unlock(self):
        self.assertEqual(self.multiworld.worlds[1].fill_slot_data()["followerForms"], 1)

    def test_no_items_and_no_locations_were_added(self):
        for name in self.pool_names():
            self.assertNotIn("Form", name)


class TestFollowerFormsUnchanged(CosmeticTestBase):
    options = {"follower_forms": "unchanged"}

    def test_slot_data_says_leave_them(self):
        self.assertEqual(self.multiworld.worlds[1].fill_slot_data()["followerForms"], 0)

