"""Item names carry their category prefix, and every item name in slot data is a real item.

The client matches received items against slot-data keys by name. A mismatch raises nothing,
and that item never applies.
The prefixes tell a player in another game what they found.
"""

import unittest

from test.bases import WorldTestBase

from ..items import CATEGORY_PREFIXES, DI_POINT, PROGRESSIVE_REGION_ACCESS, item_table

# Slot-data maps keyed by Archipelago item names.
# The rest of slot data is keyed by the game's internal names, with no prefix.
ITEM_KEYED_SLOT_DATA = (
    "tarotCards",
    "weaponItems",
    "curseItems",
    "sermonUpgrades",
    "divineInspirationUpgrades",
    "divineInspirationBundles",
    "divineInspirationProgressive",
    "regionItems",
    "formItems",
    "decorationItems",
)


class TestItemNamePrefixes(unittest.TestCase):
    """Table tests, no world."""

    def test_every_prefixable_item_carries_its_prefix(self):
        for name, data in item_table.items():
            prefix = CATEGORY_PREFIXES.get(data.category)
            if prefix is None:
                continue
            self.assertTrue(
                name.startswith(f"{prefix} - "),
                f"{name!r} is category {data.category} but doesn't start with {prefix!r} - "
                "the rename was applied to some construction sites and not this one",
            )

    def test_unprefixed_items_stay_unprefixed(self):
        """Filler, traps, DI_POINT and PROGRESSIVE_REGION_ACCESS carry no prefix.

        Read from the table, so renaming a filler item can't leave this checking nothing.
        """
        for name in (DI_POINT, PROGRESSIVE_REGION_ACCESS):
            self.assertIn(name, item_table)
            self.assertNotIn(" - ", name)

        unprefixed = [
            name for name, data in item_table.items() if data.category in ("Filler", "Trap")
        ]
        self.assertTrue(unprefixed, "no filler or trap items found - the table moved")

        for name in unprefixed:
            self.assertNotIn(" - ", name, f"{name!r} is filler/trap and should carry no prefix")

    def test_no_double_prefix(self):
        """A name built by applying the helper twice, e.g. "Tarot Card - Tarot Card - X"."""
        for name in item_table:
            for prefix in CATEGORY_PREFIXES.values():
                self.assertNotIn(
                    f"{prefix} - {prefix} - ", name, f"{name!r} has a doubled prefix")


class TestSlotDataItemNames(WorldTestBase):
    """Every key in the item-keyed slot-data maps is a real item name."""
    game = "Cult of the Lamb"
    options = {
        "divine_inspiration_mode": "curated_checks",
        "randomize_weapons": True,
        "randomize_curses": True,
        "randomize_sermon_upgrades": True,
        "randomize_tarot_cards": True,
        "include_woolhaven": True,
        "region_access_order": "randomized_safe_start",
        "region_access_items": "named",
        "follower_forms": "checks",
        "decorations": "checks",
    }

    def test_keys_are_real_item_names(self):
        slot_data = self.world.fill_slot_data()

        for key in ITEM_KEYED_SLOT_DATA:
            self.assertIn(key, slot_data, f"{key} is missing from slot data")
            for item_name in slot_data[key]:
                self.assertIn(
                    item_name, item_table,
                    f"slot data {key!r} names {item_name!r}, which is not an item - the client "
                    "will never match it against anything it receives",
                )


class TestSlotDataItemNamesOtherModes(TestSlotDataItemNames):
    """The same check for checks_and_techs, which uses per-upgrade items, not bundles."""
    options = dict(TestSlotDataItemNames.options, divine_inspiration_mode="checks_and_techs")
