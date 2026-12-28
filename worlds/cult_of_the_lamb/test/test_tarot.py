"""Tarot cards.

Every card this seed manages has exactly one location, and slot data names only real locations.
"""

from BaseClasses import LocationProgressType
from test.bases import WorldTestBase

from ..items import POSTGAME_TAROT_CARDS, REGION_TAROT_CARDS, TAROT_CARDS
from ..locations import TAROT_SHOP_CARDS, TAROT_SHOP_HUBS, TAROT_SHOP_INTERNALS, location_table
from ..items import HUB_MAP_LOCATIONS, hub_found_item_name


def shop_location_by_internal():
    """Card enum name -> the shop-slot location name it would have, if that block is on."""
    return {
        internal: f"{TAROT_SHOP_HUBS[region]} - {display}"
        for region, cards in TAROT_SHOP_CARDS.items()
        for display, internal in cards
    }


class TarotTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    # `self.world` is set for us by WorldTestBase.world_setup.

    @property
    def location_names(self):
        return {location.name for location in self.multiworld.get_locations(1)}

    def assert_one_location_per_managed_card(self):
        """Every managed card has exactly one created location, card or shop.
        Starting cards keep their location but are never pooled.

        A managed card is one the client withholds.
        Checked against the created locations.
        ``tarotShopLocations`` is built even with shop checks off.
        """
        slot_data = self.world.fill_slot_data()
        names = self.location_names
        starting = {card.internal for card in self.world.starting_tarot_cards}
        shop_locations = shop_location_by_internal()

        # Location names come from the card's in-game name, not the item-name key.
        location_by_internal = {c.internal: f"Tarot Card - {c.display}" for c in TAROT_CARDS}
        card_by_internal = {c.internal: c for c in TAROT_CARDS}
        pooled = {item.name for item in self.multiworld.itempool}

        for item_name, internal in slot_data["tarotCards"].items():
            if internal in starting:
                self.assertNotIn(item_name, pooled, f"{item_name} starts owned but is pooled")

            has_card_location = location_by_internal[internal] in names
            has_shop_location = shop_locations.get(internal) in names

            # A starting-hand seed pools these as items with no check: nothing unlocks a free
            # card, and Woolhaven card checks are left out entirely.
            card = card_by_internal[internal]
            if slot_data["tarotStartingHand"] and (card.default or card.dlc):
                self.assertFalse(has_card_location or has_shop_location,
                                 f"{item_name} is item-only but has a location")
                if internal not in starting:
                    self.assertIn(item_name, pooled, f"{item_name} is item-only but not pooled")
                continue

            self.assertTrue(
                has_card_location or has_shop_location,
                f"{item_name} ({internal}) is managed but has no location - the client will "
                f"withhold it and send nothing",
            )
            self.assertFalse(
                has_card_location and has_shop_location,
                f"{item_name} ({internal}) has both a card and a shop location",
            )

    def assert_slot_data_ids_exist(self):
        """Every slot-data id the client acts on is a created location.

        ``tarotShopLocations`` only counts when the ``tarotShopChecks`` flag is on
        (ArchipelagoClient.Connection (:318)).
        """
        slot_data = self.world.fill_slot_data()
        real = {
            self.world.location_name_to_id[name]
            for name in self.location_names
            if name in self.world.location_name_to_id
        }

        keys = ["tarotCardLocations"]
        if slot_data["tarotShopChecks"]:
            keys.append("tarotShopLocations")

        for key in keys:
            self.assertEqual(
                set(slot_data[key].values()) - real,
                set(),
                f"{key} points at locations that don't exist in this seed",
            )


class TestTarotDefaults(TarotTestBase):
    options = {"randomize_tarot_cards": 1, "tarot_shop_checks": 1}

    def test_one_location_per_managed_card(self):
        self.assert_one_location_per_managed_card()

    def test_postgame_cards_are_left_to_the_game(self):
        """Post-game cards stay unmanaged when the goal doesn't reach the post-game.

        An unreachable location would fail generation."""
        managed = set(self.world.fill_slot_data()["tarotCards"].values())
        self.assertEqual(
            managed & POSTGAME_TAROT_CARDS,
            set(),
            "post-game cards must not be managed unless the goal reaches the post-game",
        )
        self.assertFalse(self.world.goal_reaches_postgame)

    def test_region_cards_live_in_their_region(self):
        """Region cards sit in their region. The knucklebones opponents and Helob need it open."""
        for internal, region in REGION_TAROT_CARDS.items():
            card = next(c for c in TAROT_CARDS if c.internal == internal)
            name = f"Tarot Card - {card.display}"
            if name not in self.location_names:
                continue  # drawn as a starting card this seed
            self.assertEqual(
                self.multiworld.get_location(name, 1).parent_region.name,
                region,
                f"{card.display} should be gated behind {region}",
            )

    def test_slot_data_ids_exist(self):
        self.assert_slot_data_ids_exist()

    def test_starting_cards_have_no_item(self):
        starting = {card.display for card in self.world.starting_tarot_cards}
        received = [
            item.name for item in self.multiworld.itempool if item.name in starting
        ]
        self.assertEqual(received, [], "starting cards must not also be in the item pool")


class TestTarotShopChecksOff(TarotTestBase):
    """With shop checks off, shop cards are left to the game."""

    options = {"randomize_tarot_cards": 1, "tarot_shop_checks": 0}

    def test_one_location_per_managed_card(self):
        self.assert_one_location_per_managed_card()

    def test_slot_data_ids_exist(self):
        self.assert_slot_data_ids_exist()

    def test_shop_cards_are_left_to_the_game(self):
        managed = set(self.world.fill_slot_data()["tarotCards"].values())
        self.assertEqual(
            managed & TAROT_SHOP_INTERNALS,
            set(),
            "with shop checks off, shop cards must be unmanaged - otherwise buying one "
            "costs gold, grants nothing and sends nothing, repeatably",
        )

    def test_no_shop_locations_exist(self):
        hubs = tuple(TAROT_SHOP_HUBS.values())
        self.assertEqual(
            [name for name in self.location_names
             if name.startswith(hubs) and not name.endswith(" - Discovered")], []
        )


class TestTarotWithWoolhaven(TarotTestBase):
    options = {
        "randomize_tarot_cards": 1,
        "tarot_shop_checks": 1,
        "include_woolhaven": 1,
        "tarot_starting_hand": "vanilla",
    }

    def test_one_location_per_managed_card(self):
        self.assert_one_location_per_managed_card()

    def test_slot_data_ids_exist(self):
        self.assert_slot_data_ids_exist()

    def test_woolhaven_cards_are_excluded(self):
        """Woolhaven card locations are excluded. The logic doesn't model their chains."""
        woolhaven = [
            location for location in self.multiworld.get_locations(1)
            if location_table[location.name].dlc
            and location_table[location.name].category == "TarotCard"
        ]
        self.assertGreater(len(woolhaven), 0)
        for location in woolhaven:
            self.assertEqual(location.progress_type, LocationProgressType.EXCLUDED, location.name)


class TestTarotHeavyWoolhavenSeed(TarotTestBase):
    """A tarot-only seed still has enough filler and traps for its excluded checks."""
    options = {
        "region_access_order": "vanilla_order",
        "include_woolhaven": 1,
        "goal": "bishops",
        "required_count": 4,
        "randomize_tarot_cards": 1,
        "tarot_shop_checks": 0,
        "divine_inspiration_mode": "off",
        "randomize_sermon_upgrades": 0,
        "follower_milestone_checks": 0,
        "building_checks": 0,
        "broom_checks": 0,
        "snail_shrine_checks": 0,
        "randomize_weapons": 0,
        "randomize_curses": 0,
        "tarot_starting_hand": "vanilla",
    }

    def test_enough_filler_for_the_excluded_checks(self):
        excluded = [location for location in self.multiworld.get_locations(1)
                    if location.progress_type == LocationProgressType.EXCLUDED]
        fillable = [item for item in self.multiworld.itempool
                    if not item.advancement and not item.useful]
        self.assertGreaterEqual(len(fillable), len(excluded))


class TestTarotWoolhavenPastTheGoal(TarotTestBase):
    # Two Bishops never opens Woolhaven. Its cards get no location and must not be sent.
    options = {
        "randomize_tarot_cards": 1,
        "tarot_shop_checks": 1,
        "include_woolhaven": 1,
        "goal": "bishops",
        "required_count": 2,
    }

    def test_slot_data_ids_exist(self):
        self.assert_slot_data_ids_exist()


class TestTarotStartingPoolAny(TarotTestBase):
    """random_any can deal a shop card as a starting card."""

    options = {
        "randomize_tarot_cards": 1,
        "tarot_shop_checks": 1,
        "tarot_starting_hand": "random_any",
        "tarot_hand_size": 20,
    }

    def test_one_location_per_managed_card(self):
        self.assert_one_location_per_managed_card()

    def test_slot_data_ids_exist(self):
        self.assert_slot_data_ids_exist()


class TestTarotVanillaDealsNothing(TarotTestBase):
    """vanilla keeps the game's 15 free cards, so nothing is dealt and no free card is managed."""

    options = {
        "randomize_tarot_cards": 1,
        "tarot_starting_hand": "vanilla",
    }

    def test_no_starting_cards_are_dealt(self):
        self.assertEqual(self.world.starting_tarot_cards, [])

    def test_no_default_card_is_managed(self):
        self.assertFalse([card for card in self.world.tarot_cards if card.default])

    def test_one_location_per_managed_card(self):
        self.assert_one_location_per_managed_card()


class TestTarotDisabled(TarotTestBase):
    options = {"randomize_tarot_cards": 0}

    def test_nothing_is_managed(self):
        slot_data = self.world.fill_slot_data()
        self.assertEqual(slot_data["tarotCards"], {})
        self.assertEqual(slot_data["tarotCardLocations"], {})
        self.assertEqual(
            [name for name in self.location_names if name.startswith("Tarot Card - ")], []
        )
        self.assertFalse(slot_data["tarotStartingHand"])
        self.assertEqual(self.world.starting_tarot_cards, [])


class TestNeptunesCurseNeedsOnlyPilgrimsPassage(TarotTestBase):
    """Neptune's Curse is one fish caught in Pilgrim's Passage, Darkwood's hub. It opens with
    Darkwood and the hub found, which Darkwood alone can do."""
    options = {
        "randomize_tarot_cards": 1,
        "region_access_order": "vanilla_order",
    }

    def test_reachable_with_no_items(self):
        from BaseClasses import CollectionState
        location = self.multiworld.get_location("Tarot Card - Neptune’s Curse", 1)
        self.assertEqual(location.parent_region.name, "Darkwood")
        state = CollectionState(self.multiworld)
        # Picks up Pilgrim's Passage Found from its Discovered check in Darkwood
        state.sweep_for_advancements()
        self.assertTrue(location.can_reach(state))


# The classes above run in the default randomized mode, except where they pin vanilla.
# These re-run the general ones on the old model, which seeds from before the hand still use.
class TestTarotDefaultsKeepFreeCards(TestTarotDefaults):
    options = {**TestTarotDefaults.options, "tarot_starting_hand": "vanilla"}

    def test_flag_is_off_and_defaults_unmanaged(self):
        slot_data = self.world.fill_slot_data()
        self.assertFalse(slot_data["tarotStartingHand"])
        self.assertFalse(
            {c.internal for c in TAROT_CARDS if c.default} & set(slot_data["tarotCards"].values()))


class TestTarotShopChecksOffKeepFreeCards(TestTarotShopChecksOff):
    options = {**TestTarotShopChecksOff.options, "tarot_starting_hand": "vanilla"}


class TestHubDiscovery(TarotTestBase):
    """Each hub's shop slots wait for its Discovered check, which holds the hub's Found item."""
    options = {"randomize_tarot_cards": True, "tarot_shop_checks": True}

    def test_discovered_checks_hold_their_found_item(self):
        for hub in TAROT_SHOP_HUBS.values():
            location = self.multiworld.get_location(f"{hub} - Discovered", self.player)
            self.assertIsNotNone(location.item, f"{hub} - Discovered is empty")
            self.assertEqual(location.item.name, hub_found_item_name(hub))
            self.assertTrue(location.locked, f"{hub} - Discovered can be refilled")

    def test_shop_slots_need_the_hub_found(self):
        state = self.multiworld.get_all_state(False)
        for region, hub in TAROT_SHOP_HUBS.items():
            found = self.multiworld.find_item(hub_found_item_name(hub), self.player)
            state.remove(found.item)
            for display, _ in TAROT_SHOP_CARDS[region]:
                slot = self.multiworld.get_location(f"{hub} - {display}", self.player)
                self.assertFalse(slot.can_reach(state), f"{slot.name} is reachable before {hub} is found")
            state.collect(found.item, True)

    def test_slot_data_maps_each_hub(self):
        mapping = self.world.fill_slot_data()["hubDiscoveryLocations"]
        self.assertEqual(set(mapping), set(HUB_MAP_LOCATIONS.values()))


class TestHubDiscoveryWithShopChecksOff(TarotTestBase):
    """The Discovered checks exist on every seed, shop checks or not."""
    options = {"randomize_tarot_cards": True, "tarot_shop_checks": False}

    def test_discovered_checks_still_exist(self):
        for hub in TAROT_SHOP_HUBS.values():
            self.assertIn(f"{hub} - Discovered", self.location_names)
        self.assertEqual(set(self.world.fill_slot_data()["hubDiscoveryLocations"]),
                         set(HUB_MAP_LOCATIONS.values()))


class TestNeptunesCurseNeedsPilgrimsPassageFound(TarotTestBase):
    """The fisherman lives in Pilgrim's Passage, so his card waits for the hub."""
    options = {"randomize_tarot_cards": True, "tarot_starting_hand": "vanilla"}

    def test_needs_the_hub(self):
        location = self.multiworld.get_location("Tarot Card - Neptune’s Curse", self.player)
        state = self.multiworld.get_all_state(False)
        found = self.multiworld.find_item(hub_found_item_name("Pilgrim's Passage"), self.player)
        state.remove(found.item)
        self.assertFalse(location.can_reach(state))
        state.collect(found.item, True)
        self.assertTrue(location.can_reach(state))
