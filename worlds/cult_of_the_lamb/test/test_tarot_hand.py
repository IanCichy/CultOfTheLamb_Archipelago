"""Generation tests for the random starting Tarot hand (tarot_starting_hand: random_free or random_any).

The hand replaces the game's 15 free cards. Dealt cards have no item but keep their location, every
undealt free card is an item with no location, and Woolhaven cards are items with no location.
Those items have no check to pair with, so each takes a filler slot, and a seed that runs out of
filler must say so with an OptionError rather than fail later in the fill.
"""
import unittest

from BaseClasses import ItemClassification
from Options import OptionError

from . import CultOfTheLambTestBase
from .test_universal_tracker import build
from ..items import DEFAULT_TAROT_CARDS, TAROT_CARDS, item_table
from ..locations import TAROT_SHOP_INTERNALS

DEFAULT_NAMES = {c.internal for c in DEFAULT_TAROT_CARDS}


class HandTestBase:
    # Mixed into each hand setup below. Not a TestCase itself, so it never runs on its own.
    def test_hand_items_and_locations(self):
        pooled = self.item_names
        dealt = {c.internal for c in self.world.starting_tarot_cards}
        for card in self.world.starting_tarot_cards:
            self.assertNotIn(card.item_name, pooled, f"{card.display} was dealt and pooled")
            # A dealt card with a source in the game is still a check there
            if not card.default and not card.dlc and card.internal not in TAROT_SHOP_INTERNALS:
                self.assertIn(f"Tarot Card - {card.display}", self.location_names,
                              f"{card.display} was dealt and lost its check")
        for card in DEFAULT_TAROT_CARDS:
            self.assertNotIn(f"Tarot Card - {card.display}", self.location_names)
            if card.internal not in dealt:
                self.assertEqual(pooled.count(card.item_name), 1,
                                 f"undealt free card {card.display} should be exactly one item")


class TestHandDefaults(HandTestBase, CultOfTheLambTestBase):
    options = {"randomize_tarot_cards": 1}

    def test_mode_is_on_by_default(self):
        self.assertTrue(self.world.tarot_hand_on)
        self.assertTrue(self.world.fill_slot_data()["tarotStartingHand"])

    def test_hand_size_and_pool(self):
        hand = self.world.starting_tarot_cards
        self.assertEqual(len(hand), 10)
        self.assertEqual(len({c.internal for c in hand}), 10)
        self.assertTrue({c.internal for c in hand} <= DEFAULT_NAMES,
                        "free must only deal the game's 15 free cards")

    def test_defaults_are_managed(self):
        managed = set(self.world.fill_slot_data()["tarotCards"].values())
        self.assertTrue(DEFAULT_NAMES <= managed)

    def test_slot_data_hand_is_the_dealt_hand(self):
        slot_data = self.world.fill_slot_data()
        self.assertEqual(slot_data["startingTarotCards"],
                         [c.internal for c in self.world.starting_tarot_cards])
        for internal in slot_data["startingTarotCards"]:
            self.assertNotIn(internal, slot_data["tarotCardLocations"])


class TestHandSizeSmall(HandTestBase, CultOfTheLambTestBase):
    options = {"randomize_tarot_cards": 1, "tarot_hand_size": 5}

    def test_hand_size(self):
        self.assertEqual(len(self.world.starting_tarot_cards), 5)


class TestHandSizeClampsToFreeCards(HandTestBase, CultOfTheLambTestBase):
    # 20 asked for, but the free pool only has 15.
    options = {"randomize_tarot_cards": 1, "tarot_hand_size": 20, "tarot_starting_hand": "random_free"}

    def test_hand_is_every_free_card(self):
        self.assertEqual({c.internal for c in self.world.starting_tarot_cards}, DEFAULT_NAMES)

    def test_no_default_is_pooled(self):
        pooled = set(self.item_names)
        self.assertFalse({c.item_name for c in DEFAULT_TAROT_CARDS} & pooled)


class TestHandAnyCard(HandTestBase, CultOfTheLambTestBase):
    options = {"randomize_tarot_cards": 1, "tarot_hand_size": 20, "tarot_starting_hand": "random_any"}

    def test_hand_size_and_pool(self):
        hand = self.world.starting_tarot_cards
        self.assertEqual(len(hand), 20)
        managed = {c.internal for c in self.world.tarot_cards}
        self.assertTrue({c.internal for c in hand} <= managed)
        # 20 cards can't all come from the free 15
        self.assertTrue({c.internal for c in hand} - DEFAULT_NAMES)


class TestHandWithWoolhaven(HandTestBase, CultOfTheLambTestBase):
    # Goal reaches all four Bishops, so the old model would have created excluded checks.
    options = {
        "randomize_tarot_cards": 1,
        "include_woolhaven": 1,
        "goal": "bishops",
        "required_count": 4,
    }

    def test_no_woolhaven_card_locations(self):
        dlc = {f"Tarot Card - {c.display}" for c in TAROT_CARDS if c.dlc}
        self.assertFalse(dlc & self.location_names)

    def test_woolhaven_cards_are_useful_items(self):
        dealt = {c.internal for c in self.world.starting_tarot_cards}
        by_name = {item.name: item for item in self.multiworld.itempool}
        for card in TAROT_CARDS:
            if not card.dlc or card.internal in dealt:
                continue
            self.assertIn(card.item_name, by_name, f"{card.display} should be pooled")
            self.assertEqual(by_name[card.item_name].classification,
                             ItemClassification.useful, card.display)


class TestWoolhavenTableClassification(unittest.TestCase):
    def test_table_still_says_filler(self):
        # vanilla seeds still need them as filler, so only create_item changes it.
        card = next(c for c in TAROT_CARDS if c.dlc)
        self.assertEqual(item_table[card.item_name].classification, ItemClassification.filler)


class TestHandFillerBudget(unittest.TestCase):
    # Almost nothing but tarot: 28 locations, but 5 undealt free cards and 19 Woolhaven cards
    # with no check, so the pool can't fit.
    HEAVY = {
        "region_access_order": "vanilla_order",
        "include_woolhaven": True,
        "goal": "bishops",
        "required_count": 4,
        "randomize_tarot_cards": True,
        "tarot_shop_checks": False,
        "divine_inspiration_mode": "off",
        "randomize_sermon_upgrades": False,
        "follower_milestone_checks": False,
        "building_checks": False,
        "broom_checks": False,
        "snail_shrine_checks": False,
        "randomize_weapons": False,
        "randomize_curses": False,
    }

    def test_too_little_filler_is_an_option_error(self):
        with self.assertRaises(OptionError) as raised:
            build(self.HEAVY, seed=1)
        self.assertIn("tarot_hand_size", str(raised.exception))

    def test_vanilla_still_generates(self):
        build(dict(self.HEAVY, tarot_starting_hand="vanilla"), seed=1)


class TestHandUniversalTracker(unittest.TestCase):
    OPTIONS = {
        "randomize_tarot_cards": True,
        "include_woolhaven": True,
        "tarot_hand_size": 12,
        "tarot_starting_hand": "random_any",
    }

    def test_round_trip_restores_the_hand(self):
        original = build(self.OPTIONS, seed=5)
        slot_data = original.worlds[1].fill_slot_data()
        # Rolled with vanilla and a different hand size, so only slot data can agree.
        tracker = build(dict(self.OPTIONS, tarot_starting_hand="vanilla", tarot_hand_size=5),
                        seed=777, passthrough=slot_data)
        a, b = original.worlds[1], tracker.worlds[1]
        self.assertTrue(b.tarot_hand_on)
        self.assertEqual(a.starting_tarot_cards, b.starting_tarot_cards)
        self.assertEqual(a.tarot_cards, b.tarot_cards)
        self.assertEqual({loc.name for loc in original.get_locations(1)},
                         {loc.name for loc in tracker.get_locations(1)})
        # Filler is rolled per item, so only the cards are compared.
        self.assertEqual(sorted(i.name for i in original.itempool if i.name.startswith("Tarot")),
                         sorted(i.name for i in tracker.itempool if i.name.startswith("Tarot")))

    def test_old_seed_comes_back_keeping_the_free_cards(self):
        options = dict(self.OPTIONS, tarot_starting_hand="vanilla")
        original = build(options, seed=6)
        slot_data = original.worlds[1].fill_slot_data()
        slot_data.pop("tarotStartingHand")
        tracker = build(self.OPTIONS, seed=888, passthrough=slot_data)
        self.assertFalse(tracker.worlds[1].tarot_hand_on)
        self.assertEqual({loc.name for loc in original.get_locations(1)},
                         {loc.name for loc in tracker.get_locations(1)})
