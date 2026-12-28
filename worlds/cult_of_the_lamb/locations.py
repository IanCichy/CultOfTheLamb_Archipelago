from typing import Dict, List, NamedTuple, Optional, Set

from BaseClasses import Location

from .cosmetics import (
    DECORATION_CHECKS, FORM_CHECKS, NAMED_FORM_CHECKS, decoration_location_names,
    form_location_names,
)
from .items import (
    BROOM_LEVEL_COUNT, BUILDINGS, CURSES, DIVINE_INSPIRATION, SERMON_UPGRADES, TAROT_CARDS,
    TAROT_SHOP_HUBS, WEAPONS, location_offset, tarot_tier,
)


class CultOfTheLambLocation(Location):
    game: str = "Cult of the Lamb"


class LocationData(NamedTuple):
    region: str
    category: str
    # Only created with include_woolhaven on
    dlc: bool = False


# Each region has three minibosses, the Bishop, and a Witness that appears once the Bishop is dead.
# Names and groupings match the FollowerLocation enum and the game wiki's boss rosters.
# Witnesses are from the free "Relics of the Old Faith" update. Always included.
location_table: Dict[str, LocationData] = {
    "Darkwood - Amdusias": LocationData("Darkwood", "Miniboss"),
    "Darkwood - Valefar": LocationData("Darkwood", "Miniboss"),
    "Darkwood - Barbatos": LocationData("Darkwood", "Miniboss"),
    "Darkwood - Leshy": LocationData("Darkwood", "Bishop"),
    "Darkwood - Witness Agares": LocationData("Darkwood", "Witness"),

    "Anura - Gusion": LocationData("Anura", "Miniboss"),
    "Anura - Eligos": LocationData("Anura", "Miniboss"),
    "Anura - Zepar": LocationData("Anura", "Miniboss"),
    "Anura - Heket": LocationData("Anura", "Bishop"),
    "Anura - Witness Bathin": LocationData("Anura", "Witness"),

    "Anchordeep - Saleos": LocationData("Anchordeep", "Miniboss"),
    "Anchordeep - Haborym": LocationData("Anchordeep", "Miniboss"),
    "Anchordeep - Baalzebub": LocationData("Anchordeep", "Miniboss"),
    "Anchordeep - Kallamar": LocationData("Anchordeep", "Bishop"),
    "Anchordeep - Witness Astaroth": LocationData("Anchordeep", "Witness"),

    "Silk Cradle - Focalor": LocationData("Silk Cradle", "Miniboss"),
    "Silk Cradle - Vephar": LocationData("Silk Cradle", "Miniboss"),
    "Silk Cradle - Hauras": LocationData("Silk Cradle", "Miniboss"),
    "Silk Cradle - Shamura": LocationData("Silk Cradle", "Bishop"),
    "Silk Cradle - Witness Allocer": LocationData("Silk Cradle", "Witness"),
}

# The game's own id for each miniboss and Witness, sent in slot data.
# MiniBossController.name, which DataManager.KilledBosses stores (DcplIdx 3a).
MINIBOSS_AND_WITNESS_KEYS: Dict[str, str] = {
    "Darkwood - Amdusias": "Boss Mama Worm",
    "Darkwood - Valefar": "Boss Mama Maggot",
    "Darkwood - Barbatos": "Boss Burrow Worm",
    "Darkwood - Witness Agares": "Boss Beholder 1",

    "Anura - Gusion": "Boss Egg Hopper",
    "Anura - Eligos": "Boss Flying Burp Frog",
    "Anura - Zepar": "Boss Mortar Hopper",
    "Anura - Witness Bathin": "Boss Beholder 2",

    "Anchordeep - Saleos": "Boss Spiker",
    "Anchordeep - Haborym": "Boss Charger",
    "Anchordeep - Baalzebub": "Boss Scuttle Turret",
    "Anchordeep - Witness Astaroth": "Boss Beholder 3",

    "Silk Cradle - Focalor": "Boss Spider Jump",
    "Silk Cradle - Vephar": "Boss Millipede Poisoner",
    "Silk Cradle - Hauras": "Boss Scorpion",
    "Silk Cradle - Witness Allocer": "Boss Beholder 4",
}

# Bishops go into DataManager.BossesCompleted as a FollowerLocation, keyed by its member name
BISHOP_DUNGEON_LOCATIONS: Dict[str, str] = {
    "Darkwood - Leshy": "Dungeon1_1",
    "Anura - Heket": "Dungeon1_2",
    "Anchordeep - Kallamar": "Dungeon1_3",
    "Silk Cradle - Shamura": "Dungeon1_4",
}

# The boss key tables cover exactly location_table's boss rows
assert set(MINIBOSS_AND_WITNESS_KEYS) | set(BISHOP_DUNGEON_LOCATIONS) == {
    name for name, data in location_table.items()
    if data.category in ("Miniboss", "Bishop", "Witness")
}, "the boss key tables and location_table's boss rows have drifted apart"

# Sermon upgrade checks, numbered: the Nth bar fill is the Nth check.
# The named upgrades are the items. The last 6 need Woolhaven: the base game has 32.
# In "Cult": sermons depend on followers and time, not on open regions.
for _i, (_name, _internal, _dlc) in enumerate(SERMON_UPGRADES):
    location_table[f"Sermon Upgrade {_i + 1}"] = LocationData("Cult", "Sermon", _dlc)

# Follower recruitment milestones, counted as ever recruited (living + dead), not flock size.
# A death can't undo a milestone.
FOLLOWER_MILESTONE_COUNT = 20

for _n in range(1, FOLLOWER_MILESTONE_COUNT + 1):
    location_table[f"Followers Recruited {_n}"] = LocationData("Cult", "Follower")

# Region -> its hub shop's fixed cards, as (display name, TarotCards.Card enum name).
# Each hub opens through its region's progression (Midas's Cave after Silk Cradle's golden tree,
# Pilgrim's Passage's shops once the Lighthouse is lit).
TAROT_SHOP_CARDS = {
    "Darkwood": [            # Pilgrim's Passage
        ("Hands of Rage", "HandsOfRage"),
        ("Nature's Boon", "NaturesGift"),
        ("All Seeing Sun", "Sun"),
        ("Retribution", "BombOnDamaged"),
    ],
    "Anura": [               # Spore Grotto
        ("Blazing Trail", "DamageOnRoll"),
        ("Weeping Moon", "Moon"),
        ("Kin of Turua", "TentacleOnDamaged"),
        ("The Path", "MovementSpeed"),
    ],
    "Anchordeep": [          # Smuggler's Sanctuary
        ("The Bomb", "BombOnRoll"),
        ("Ichor Lingered", "GoopOnRoll"),
        ("Soul Snatcher", "HealChance"),
        ("Wraith's Will", "WalkThroughBlocks"),
    ],
    "Silk Cradle": [         # Midas's Cave
        ("The Burning Dead", "Skull"),
        ("The Deal", "TheDeal"),
        ("Ichor Earned", "GoopOnDamaged"),
        ("Godly Moment", "InvincibilityPerRoom"),
    ],
}


# Snail shrines: one in each of the four hubs plus one at the Lonely Shack, one Shell each.
# Tracked as DataManager.ShellsGifted_0.._4. All five unlock the Snail Follower form.
SNAIL_SHRINE_COUNT = 5

# Snail Shrine N is the Nth shrine lit, in any order.
# In "Cult". rules.py gates each on Anura plus enough other open regions.
for _n in range(1, SNAIL_SHRINE_COUNT + 1):
    location_table[f"Snail Shrine {_n}"] = LocationData("Cult", "Snail")


for _region, _cards in TAROT_SHOP_CARDS.items():
    for _display, _internal in _cards:
        location_table[f"{TAROT_SHOP_HUBS[_region]} - {_display}"] = \
            LocationData(_region, "TarotShop")

# TarotCards.Card enum names of every shop card
TAROT_SHOP_INTERNALS = {_internal for _cards in TAROT_SHOP_CARDS.values() for _, _internal in _cards}

# Unlocking a Tarot Card, by any route. Every route ends at the same two unlock methods.
_SHOP_CARD_NAMES = {_display for _cards in TAROT_SHOP_CARDS.values() for _display, _ in _cards}

# No shop cards: their shop slot is their check.
# No post-game cards: they'd sit past the win condition.
_card_locations = [
    _card for _card in TAROT_CARDS
    if not _card.coop and not _card.postgame and _card.display not in _SHOP_CARD_NAMES
]

# Sorted by how hard they are to earn. A card's depth band is its position here.
# Region-tied cards get their own category in their region, with no depth band.
for _card in sorted(_card_locations, key=tarot_tier):
    location_table[f"Tarot Card - {_card.display}"] = LocationData(
        _card.region or "Cult",
        "TarotCardRegion" if _card.region else "TarotCard",
        _card.dlc,
    )

# First equip of each family this seed, not "added to the pool".
# An established save's pool already holds every weapon.
# No depth bands: rules.py gates each on its own item.
for _weapon in WEAPONS:
    location_table[f"Weapon - {_weapon.display}"] = LocationData("Cult", "Weapon", _weapon.dlc)

for _curse in CURSES:
    location_table[f"Curse - {_curse.display}"] = LocationData("Cult", "Curse", _curse.dlc)

# Divine Inspiration unlocks, numbered: the Nth upgrade unlocked is the Nth check.
# Not named: in checks_and_techs the player picks nothing.
# 11 of the 69 sit behind other systems (PleasureSystem, TailorSystem, DiscipleSystem,
# System_PlayerTent).
DIVINE_INSPIRATION_COUNT = len(DIVINE_INSPIRATION)

for _n in range(1, DIVINE_INSPIRATION_COUNT + 1):
    location_table[f"Divine Inspiration {_n}"] = LocationData("Cult", "DivineInspiration")

# First construction of each curated building, named.
# The client maps Data.ToBuildType straight to an id.
# Sorted by the tier of the Divine Inspiration upgrade that unlocks each one.
for _building in sorted(BUILDINGS, key=lambda b: b.tier):
    location_table[f"Build - {_building.display}"] = LocationData("Cult", "Building")

# Broom levels from sweeping, numbered from DataManager.ChoreXPLevel.
# Only BROOM_REACHABLE_LEVELS can be reached. regions.py never creates the rest.
for _n in range(1, BROOM_LEVEL_COUNT + 1):
    location_table[f"Broom Level {_n}"] = LocationData("Cult", "Broom")

# Follower forms and decorations, numbered per region. The game picks which one drops.
# See cosmetics.py.
for _region in FORM_CHECKS:
    for _name in form_location_names(_region):
        location_table[_name] = LocationData(_region, "FollowerForm")

for _region in DECORATION_CHECKS:
    for _name in decoration_location_names(_region):
        location_table[_name] = LocationData(_region, "Decoration")

for _form in NAMED_FORM_CHECKS:
    location_table[_form.location] = LocationData(_form.region, "FollowerForm")

# Finding each hub, sent when it appears on the world map. Always created.
for _region, _hub in TAROT_SHOP_HUBS.items():
    location_table[f"{_hub} - Discovered"] = LocationData(_region, "HubDiscovery")

# Ids come from table order: append only. Reordering repoints every id after the change.
# The client gets location ids from slot data, not hardcoded offsets.
location_name_to_id: Dict[str, int] = {
    name: location_offset + i for i, name in enumerate(location_table)
}


def get_locations_for_region(
    region: str, include_dlc: bool = True, categories: Optional[Set[str]] = None
) -> List[str]:
    """Locations in a region, optionally narrowed to categories.
    A disabled block must not create locations."""
    return [
        name for name, data in location_table.items()
        if data.region == region
        and (include_dlc or not data.dlc)
        and (categories is None or data.category in categories)
    ]
