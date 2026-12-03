from collections import Counter
from typing import Dict, List, NamedTuple, Optional, Tuple

from BaseClasses import Item, ItemClassification

from .cosmetics import DECORATION_ITEM_OFFSET, DECORATION_ITEMS, FORM_ITEM_OFFSET, FORM_ITEMS

# Base ids for this world. Archipelago namespaces ids by game, so they only need to be unique
# within it, which the asserts at the bottom check. Moving them would break every existing seed.
offset = 3_050_000

# Locations start here, so item ids must stay below it. Kept beside the item offset so the two
# can't drift apart.
location_offset = 3_051_000


# Item names carry their category, so a player in another game who receives "Kitchen" can tell
# what it is. Filler, traps and region access are left bare, since their names already say.
CATEGORY_PREFIXES: Dict[str, str] = {
    "Tarot": "Tarot Card",
    "Weapon": "Weapon",
    "Curse": "Curse",
    "Sermon": "Sermon",
    "Relic": "Relic",
    # The game calls this system Divine Inspiration. "Tech" is short enough for a popup.
    "DivineInspiration": "Tech",
}


def ap_item_name(category: str, display: str) -> str:
    """The Archipelago item name for an in-game thing. The one place a prefix is added, since
    the client matches received items by name and a prefix missing anywhere would break that."""
    prefix = CATEGORY_PREFIXES.get(category)
    return f"{prefix} - {display}" if prefix else display


class ItemData(NamedTuple):
    """One row of `item_table`: its AP id, classification, and which block it belongs to."""
    code: Optional[int]
    classification: ItemClassification
    category: str
    # Woolhaven content, only pooled with include_woolhaven on.
    dlc: bool = False


class CultOfTheLambItem(Item):
    game: str = "Cult of the Lamb"


# Which region is free, and the order of the rest, is rolled per seed (region_order). The
# progressive item opens the next region in that order each time it arrives.
PROGRESSIVE_REGION_ACCESS = "Progressive Bishop's Domain"

# region_access_items: named instead gives each region its own item. The free region's item is
# left out of the pool.
DOMAIN_REGIONS = ["Darkwood", "Anura", "Anchordeep", "Silk Cradle"]


def domain_item_name(region: str) -> str:
    return f"Bishop's Domain - {region}"


DOMAIN_ITEMS = [domain_item_name(region) for region in DOMAIN_REGIONS]

# The Temple sermon upgrades in tier order, with the UpgradeSystem.Type the client unlocks. Order
# sets the item ids, so append only.
#
# The three numbered chains are progressive for pacing: the game doesn't enforce tier order, but
# Might of the Devout VI before I would be a power spike. Everything else is its own item.
SERMON_ITEM_OFFSET = 400

# (display name, UpgradeSystem.Type, is_woolhaven_dlc)
SERMON_UPGRADES = [
    # Tier 1
    ("Hearts of the Faithful", "PUpgrade_Heart_1", False),
    ("Bane Weapons", "PUpgrade_WeaponPoison", False),
    ("Curse of the Horde", "PUpgrade_CursePack2", False),
    # Tier 2
    ("Might of the Devout I", "PUpgrade_StartingWeapon_1", False),
    ("Kudaai's Blessing", "PUpgrade_ResummonWeapon", False),
    ("Vampiric Weapons", "PUpgrade_WeaponHeal", False),
    ("Curse of the Occultist", "PUpgrade_CursePack5", False),
    ("Fervour of the Righteous I", "PUpgrade_Ammo_1", False),
    # Tier 3
    ("Hearts of the Faithful II", "PUpgrade_Heart_2", False),
    ("Weapon Mastery", "PUpgrade_HeavyAttacks", False),
    ("Necromantic Weapons", "PUpgrade_WeaponNecromancy", False),
    ("Curse of the Tundra", "PUpgrade_CursePack1", False),
    # Tier 4
    ("Might of the Devout II", "PUpgrade_StartingWeapon_2", False),
    ("Zealous Weapons", "PUpgrade_WeaponFervor", False),
    ("Curse of the Necromancer", "PUpgrade_CursePack4", False),
    ("Fervour of the Righteous II", "PUpgrade_Ammo_2", False),
    # Tier 5
    ("Might of the Devout III", "PUpgrade_StartingWeapon_3", False),
    ("Merciless Weapons", "PUpgrade_WeaponCritHit", False),
    ("Curse of the Beguiler", "PUpgrade_CursePack3", False),
    # Tier 6
    ("Might of the Devout IV", "PUpgrade_StartingWeapon_4", False),
    ("Eyes of the Lost Relics", "Relic_Pack1", False),
    ("Blessings of the Relics", "Relics_Blessed_1", False),
    ("Damnation of the Relics", "Relics_Dammed_1", False),
    ("Sword Mastery", "PUpgrade_HA_Sword", False),
    ("Axe Mastery", "PUpgrade_HA_Axe", False),
    ("Dagger Mastery", "PUpgrade_HA_Dagger", False),
    ("Gauntlets Mastery", "PUpgrade_HA_Gauntlets", False),
    ("Hammer Mastery", "PUpgrade_HA_Hammer", False),
    ("Blunderbuss Mastery", "PUpgrade_HA_Blunderbuss", False),
    ("Godly Weapons", "PUpgrade_WeaponGodly", False),
    ("Might of the Devout V", "PUpgrade_StartingWeapon_5", False),
    ("Might of the Devout VI", "PUpgrade_StartingWeapon_6", False),
    # Woolhaven DLC tier
    ("Might of the Devout VII", "PUpgrade_StartingWeapon_7", True),
    ("Relics of the Freezing", "Relics_Ice", True),
    ("Relics of the Burning", "Relics_Fire", True),
    ("Flail Mastery", "PUpgrade_HA_Chain", True),
    ("Burning Curses", "Curses_Fire", True),
    ("Teleporting Curses", "Curses_Teleport", True),
]

BASE_SERMON_COUNT = sum(1 for _, _, dlc in SERMON_UPGRADES if not dlc)

# Display-name prefixes that collapse into one progressive item. Order within a chain is
# taken from SERMON_UPGRADES above, so the Nth copy received unlocks the Nth tier.
PROGRESSIVE_SERMON_CHAINS = {
    "Might of the Devout": "Progressive Might of the Devout",
    "Hearts of the Faithful": "Progressive Hearts of the Faithful",
    "Fervour of the Righteous": "Progressive Fervour of the Righteous",
}


def _chain_for(display_name: str):
    """The progressive item a given upgrade belongs to, or None if it stands alone."""
    for prefix, item_name in PROGRESSIVE_SERMON_CHAINS.items():
        # Every chain member is "<prefix> <numeral>", so a name that merely starts the same way
        # isn't caught.
        if display_name == prefix or display_name.startswith(prefix + " "):
            return item_name
    return None


def build_sermon_items() -> Dict[str, List[Tuple[str, bool]]]:
    """Sermon item name -> [(UpgradeSystem.Type, is_dlc), ...], where the Nth copy unlocks the
    Nth entry. The DLC flag is per tier because Might of the Devout's last tier is Woolhaven only."""
    items: Dict[str, List[Tuple[str, bool]]] = {}
    for display_name, internal, dlc in SERMON_UPGRADES:
        item_name = _chain_for(display_name) or display_name
        items.setdefault(item_name, []).append((internal, dlc))
    return items


SERMON_ITEM_UPGRADES = build_sermon_items()


def sermon_item_name(raw_name: str) -> str:
    """The AP item name for a sermon item. Keys of SERMON_ITEM_UPGRADES are the bare names."""
    return ap_item_name("Sermon", raw_name)


def sermon_item_counts(include_dlc: bool) -> Dict[str, int]:
    """How many copies of each sermon item this seed's pool needs. Zero means excluded."""
    return {
        name: sum(1 for _, dlc in tiers if include_dlc or not dlc)
        for name, tiers in SERMON_ITEM_UPGRADES.items()
    }


# The seven weapon families and five curse families. Base types only: a family's variants
# (_Poison, _Legendary and so on) can appear as soon as the family is granted. `internal` is the
# EquipmentType the client filters on.


class EquipmentData(NamedTuple):
    """One weapon or curse family, with its display name, the game's enum name and its AP id."""
    display: str
    internal: str
    code: int
    # Woolhaven DLC content. Only pooled when Include Woolhaven DLC is on.
    dlc: bool = False
    # "Weapon" or "Curse". The two share this type but not their item prefix.
    category: str = "Weapon"

    @property
    def item_name(self) -> str:
        return ap_item_name(self.category, self.display)


WEAPONS = [
    EquipmentData("Crusader's Blade", "Sword", offset + 110),
    EquipmentData("Apostate's Cleaver", "Axe", offset + 111),
    EquipmentData("Warmaker's Hammer", "Hammer", offset + 112),
    EquipmentData("Tempest's Gauntlets", "Gauntlet", offset + 113),
    EquipmentData("Traitor's Razor", "Dagger", offset + 114),
    EquipmentData("Mayhem's Cannon", "Blunderbuss", offset + 115),
    EquipmentData("Battler's Bludgeon", "Chain", offset + 116, dlc=True),
]

CURSES = [
    EquipmentData("Flaming Shot", "Fireball", offset + 120, category="Curse"),
    EquipmentData("Touch of Turua", "Tentacles", offset + 121, category="Curse"),
    EquipmentData("Divine Blast", "EnemyBlast", offset + 122, category="Curse"),
    EquipmentData("Ichor Thrown", "ProjectileAOE", offset + 123, category="Curse"),
    EquipmentData("Death's Sweep", "MegaSlash", offset + 124, category="Curse"),
]

# Left out on purpose: Sword_Ratau, a one-off story unlock the knucklebones game also reads as a
# flag; Teleport curses, which come from a Woolhaven sermon instead; and Barrier, which was cut
# before release and can't be granted.


def poolable_equipment(equipment: List[EquipmentData], include_woolhaven: bool):
    return [e for e in equipment if include_woolhaven or not e.dlc]


# The Divine Inspiration tree at the Shrine: 69 upgrades in 5 tiers, read from an F4 dump since
# they're data, not code. A tier opens on a count of unlocks, not on specific ones
# (UpgradeTreeNode.cs:296). Order sets the item ids, so append only.
DI_ITEM_OFFSET = 700

# Cumulative unlocks needed to reach each tier, from the same dump. Tier 1 is free.
DI_TIER_THRESHOLDS = [0, 4, 10, 20, 25]


class DivineInspirationData(NamedTuple):
    """One upgrade in the Shrine tree, with the tier that gates it."""
    display: str
    internal: str
    tier: int  # 1-5

    @property
    def item_name(self) -> str:
        return ap_item_name("DivineInspiration", self.display)


DIVINE_INSPIRATION = [
    # Tier 1 has 6 members and is free from the start.
    DivineInspirationData("Temple", "Building_Temple", 1),
    DivineInspirationData("Farming Bundle", "Building_FollowerFarming", 1),
    DivineInspirationData("Farm Plot", "Building_Farms", 1),
    DivineInspirationData("Sleeping Bags", "Building_Beds", 1),
    DivineInspirationData("Body Pit", "Building_BodyPit", 1),
    DivineInspirationData("Tailor", "Building_Tailor", 1),
    # Tier 2 has 11 members and opens at 4 unlocks.
    DivineInspirationData("Cult II", "Building_Temple2", 2),
    DivineInspirationData("Demonic Summoning Circle", "Building_DemonSummoner", 2),
    DivineInspirationData("Lumberyard", "Economy_Lumberyard", 2),
    DivineInspirationData("Stone Mine", "Economy_Mine", 2),
    DivineInspirationData("Scarecrow", "Building_AdvancedFarming", 2),
    DivineInspirationData("Missionary", "Building_Missionary", 2),
    DivineInspirationData("Basic Decorations", "Building_Decorations1", 2),
    DivineInspirationData("Shelter", "Building_BetterBeds", 2),
    DivineInspirationData("Prison", "Building_Prison", 2),
    DivineInspirationData("Offering Statue", "Shrine_OfferingStatue", 2),
    DivineInspirationData("Tabernacle", "Shrine_PassiveShrines", 2),
    # Tier 3 has 14 members and opens at 10.
    DivineInspirationData("Refinery", "Economy_Refinery", 3),
    DivineInspirationData("Demonic Summoning Circle II", "Building_DemonSummoner_2", 3),
    DivineInspirationData("Missionary II", "Building_MissionaryII", 3),
    DivineInspirationData("Harvest Totem", "Building_HarvestTotem", 3),
    DivineInspirationData("Fertiliser Silo", "Building_SiloFertiliser", 3),
    DivineInspirationData("Healing Bay", "Building_HealingBay", 3),
    DivineInspirationData("Outhouse", "Building_Outhouse", 3),
    DivineInspirationData("Janitor Station", "Building_JanitorStation", 3),
    DivineInspirationData("Confession Booth", "Building_ConfessionBooth", 3),
    DivineInspirationData("Propaganda Speakers", "Building_PropagandaSpeakers", 3),
    DivineInspirationData("Shrine Flame Bundle", "Shrine_Flame", 3),
    DivineInspirationData("Cheaper Rituals", "Temple_CheaperRituals", 3),
    DivineInspirationData("Crypt I", "Building_Crypt_1", 3),
    DivineInspirationData("Empowered Shrine of Disciples", "Building_Shrine_Disciple_Boost", 3),
    # Tier 4 has 18 members and opens at 20.
    DivineInspirationData("Cult III", "Temple_III", 4),
    DivineInspirationData("Bone Decorations", "Building_Decorations2", 4),
    DivineInspirationData("Refinery II", "Economy_Refinery_2", 4),
    DivineInspirationData("Trap Scarecrow", "Building_Scarecrow2", 4),
    DivineInspirationData("Compost", "Followers_Compost", 4),
    DivineInspirationData("Farmer Station II", "Building_FarmStationII", 4),
    DivineInspirationData("Grand Shelter", "Building_Beds3", 4),
    DivineInspirationData("Janitor Station II", "Building_JanitorStation_2", 4),
    DivineInspirationData("Tabernacle II", "Shrine_PassiveShrinesII", 4),
    DivineInspirationData("Shrine Flame II", "Shrine_FlameII", 4),
    DivineInspirationData("Ritual Cool Downs", "Temple_FasterCoolDowns", 4),
    DivineInspirationData("Crypt II", "Building_Crypt_2", 4),
    DivineInspirationData("Shared Shelter", "Building_Shared_House", 4),
    DivineInspirationData("Morgue I", "Building_Morgue_1", 4),
    DivineInspirationData(
        "Collected Shrine of Disciples", "Building_Shrine_Disciple_Collection", 4),
    DivineInspirationData("Drinkhouse", "Building_Pub", 4),
    DivineInspirationData("Mating Tent", "Building_MatingTent", 4),
    DivineInspirationData("Drum Circle", "Building_Drum", 4),
    # Tier 5 has 20 members and opens at 25.
    DivineInspirationData("Cult IV", "Temple_IV", 5),
    DivineInspirationData("Missionary III", "Building_MissionaryIII", 5),
    DivineInspirationData("Stone Mine II", "Economy_MineII", 5),
    DivineInspirationData("Lumberyard II", "Economy_LumberyardII", 5),
    DivineInspirationData("Devotion Harvest Totem", "Building_HarvestTotem2", 5),
    DivineInspirationData("Healing Bay II", "Building_HealingBay2", 5),
    DivineInspirationData("Outhouse II", "Building_Outhouse2", 5),
    DivineInspirationData("Tabernacle III", "Shrine_PassiveShrinesIII", 5),
    DivineInspirationData("Shrine Flame III", "Shrine_FlameIII", 5),
    DivineInspirationData("Demonic Summoning Circle III", "Building_DemonSummoner_3", 5),
    DivineInspirationData("Crypt III", "Building_Crypt_3", 5),
    DivineInspirationData("Kitchen", "Building_Kitchen", 5),
    DivineInspirationData("Morgue II", "Building_Morgue_2", 5),
    DivineInspirationData("Fertiliser Storage", "Building_PoopBucket", 5),
    DivineInspirationData("Seed Storage", "Building_SeedBucket", 5),
    DivineInspirationData("Hatchery II", "Building_Hatchery_2", 5),
    DivineInspirationData("Drinkhouse II", "Building_Pub_2", 5),
    DivineInspirationData("Re-Indoctrination Stone", "Building_UpgradedIndoctrination", 5),
    DivineInspirationData("Leader Tent", "Building_LeaderTent", 5),
    DivineInspirationData("Nursery", "Building_Daycare", 5),
]

# The item that carries an ability point in checks_and_points mode. One copy per location, so
# spending them all is exactly enough to clear the block.
DI_POINT = "Divine Inspiration Point"


# ---------------------------------------------------------------------------
# Curated Divine Inspiration, used by divine_inspiration_mode: curated_checks
# ---------------------------------------------------------------------------
#
# The same 69 upgrades regrouped into 38 items, since one per item was too long a grind. A
# building and its tiers are one item, except the two below that multiply Devotion, which would
# speed up the whole block if bundled.

DI_FREE_UPGRADES: Tuple[str, ...] = (
    "Building_Temple",
    "Building_FollowerFarming",
    "Building_Farms",
    "Building_Beds",
    "Building_BodyPit",
)
"""Granted on connect, with no item and no check: tier 1 minus the cosmetic Tailor. A fresh save
can't build a bed, a farm plot or the Temple without them."""


DECORATION_UPGRADES: Tuple[str, ...] = ("Building_Decorations1", "Building_Decorations2")
"""The two Divine Inspiration techs that gate decorations, fifteen of them. The rest unlock
through shops, so the client handles those itself. A seed that hands decorations out takes these
two out of the pool, or the player would receive an unlock they already hold."""


class DivineInspirationGroup(NamedTuple):
    """Several DI upgrades granted together as one item, used by curated_checks."""
    display: str
    upgrades: Tuple[str, ...]
    # Progression only when a rule names the item, kept here so it moves with the family.
    classification: ItemClassification = ItemClassification.useful
    # Forced into sphere 1 by create_items. See the local_early_items call there for why.
    early: bool = False

    @property
    def item_name(self) -> str:
        return ap_item_name("DivineInspiration", self.display)


# Shrine buffer 50 -> 70 -> 90 -> 175 Devotion, and 4 -> 10 followers praying. A rule names it,
# so it has to be progression.
DI_PROGRESSIVE_CULT = DivineInspirationGroup(
    "Progressive Cult", ("Building_Temple2", "Temple_III", "Temple_IV"),
    classification=ItemClassification.progression)

DI_CURATED_PROGRESSIVE: Tuple[DivineInspirationGroup, ...] = (
    DI_PROGRESSIVE_CULT,
    # Pray speed, then halved Shrine fuel at the third tier.
    DivineInspirationGroup(
        "Progressive Shrine Flame", ("Shrine_Flame", "Shrine_FlameII", "Shrine_FlameIII")),
)
"""Families where the Nth copy grants the Nth tier, rather than one item granting the lot."""


DI_CURATED_BUNDLES: Tuple[DivineInspirationGroup, ...] = (
    DivineInspirationGroup("Missionary Network", (
        "Building_Missionary", "Building_MissionaryII", "Building_MissionaryIII")),
    DivineInspirationGroup("Demonic Summoning", (
        "Building_DemonSummoner", "Building_DemonSummoner_2", "Building_DemonSummoner_3")),
    DivineInspirationGroup("Tabernacle Shrines", (
        "Shrine_PassiveShrines", "Shrine_PassiveShrinesII", "Shrine_PassiveShrinesIII")),
    DivineInspirationGroup("Follower Housing", ("Building_BetterBeds", "Building_Beds3")),
    DivineInspirationGroup("Infirmary", ("Building_HealingBay", "Building_HealingBay2")),
    DivineInspirationGroup("Brewery", ("Building_Pub", "Building_Pub_2")),
    DivineInspirationGroup("Refining", ("Economy_Refinery", "Economy_Refinery_2"), early=True),
    DivineInspirationGroup("Resource Production", (
        "Economy_Lumberyard", "Economy_Mine", "Economy_LumberyardII", "Economy_MineII"),
        early=True),
    DivineInspirationGroup("Sanitation", (
        "Building_Outhouse", "Building_JanitorStation",
        "Building_Outhouse2", "Building_JanitorStation_2")),
    DivineInspirationGroup("Mortuary", (
        "Building_Crypt_1", "Building_Crypt_2", "Building_Crypt_3",
        "Building_Morgue_1", "Building_Morgue_2")),
    DivineInspirationGroup("Storage", ("Building_PoopBucket", "Building_SeedBucket")),
    DivineInspirationGroup("Decorations", ("Building_Decorations1", "Building_Decorations2")),
    DivineInspirationGroup("Ritual Efficiency", (
        "Temple_CheaperRituals", "Temple_FasterCoolDowns")),
    DivineInspirationGroup("Shrine of Disciples", (
        "Building_Shrine_Disciple_Boost", "Building_Shrine_Disciple_Collection")),
    DivineInspirationGroup("Totems", ("Building_HarvestTotem", "Building_HarvestTotem2")),
    DivineInspirationGroup("Crop Defence", ("Building_AdvancedFarming", "Building_Scarecrow2")),
)
"""One item, every upgrade in it at once. New names, since reusing a single upgrade's name
(Missionary, Refinery...) would collide in item_table."""


DI_CURATED_SINGLES: Tuple[str, ...] = (
    "Tailor",
    "Prison",
    "Offering Statue",
    "Fertiliser Silo",
    "Confession Booth",
    "Propaganda Speakers",
    "Compost",
    "Farmer Station II",
    "Shared Shelter",
    "Mating Tent",
    "Drum Circle",
    "Kitchen",
    "Hatchery II",
    "Re-Indoctrination Stone",
    "Leader Tent",
    "Nursery",
)
"""Upgrades with no tiers and no natural partner. They reuse DIVINE_INSPIRATION's items and
ids."""

DI_INTERNAL_BY_DISPLAY: Dict[str, str] = {u.display: u.internal for u in DIVINE_INSPIRATION}


def di_tech_item(upgrade: str, curated: bool) -> Tuple[str, int]:
    """The item that grants one Divine Inspiration upgrade, and how many copies it takes.

    One copy everywhere except a progressive family, where the Nth tier is the Nth copy. Raises
    KeyError for an upgrade no item carries, so a rule can never name an item the pool lacks.
    """
    if not curated:
        for u in DIVINE_INSPIRATION:
            if u.internal == upgrade:
                return u.item_name, 1
        raise KeyError(f"no Divine Inspiration item grants {upgrade}")

    for g in DI_CURATED_PROGRESSIVE:
        if upgrade in g.upgrades:
            return g.item_name, g.upgrades.index(upgrade) + 1
    for g in DI_CURATED_BUNDLES:
        if upgrade in g.upgrades:
            return g.item_name, 1
    for display in DI_CURATED_SINGLES:
        if DI_INTERNAL_BY_DISPLAY[display] == upgrade:
            return ap_item_name("DivineInspiration", display), 1
    raise KeyError(f"no curated Divine Inspiration item grants {upgrade}")

# Only the grouped names need ids of their own. DI_CURATED_SINGLES reuses DI_ITEM_OFFSET entries.
DI_CURATED_ITEM_OFFSET = 800
DI_CURATED_GROUPS: Tuple[DivineInspirationGroup, ...] = (
    DI_CURATED_PROGRESSIVE + DI_CURATED_BUNDLES)

# One item per copy: a progressive family contributes one per tier, everything else one each.
# AP item names, so this can be dropped straight into the pool.
DI_CURATED_ITEM_NAMES: Tuple[str, ...] = tuple(
    [g.item_name for g in DI_CURATED_PROGRESSIVE for _ in g.upgrades]
    + [g.item_name for g in DI_CURATED_BUNDLES]
    + [ap_item_name("DivineInspiration", display) for display in DI_CURATED_SINGLES]
)

# Found by its contents rather than its name, so renaming the bundle can't break the decorations
# option.
_DI_DECORATION_BUNDLES = [
    g for g in DI_CURATED_BUNDLES if set(g.upgrades) == set(DECORATION_UPGRADES)
]
assert len(_DI_DECORATION_BUNDLES) == 1, (
    "expected exactly one curated Divine Inspiration bundle to carry the decoration techs, "
    f"found {len(_DI_DECORATION_BUNDLES)}")
DI_DECORATION_BUNDLE_ITEM: str = _DI_DECORATION_BUNDLES[0].item_name


# The regrouping must still cover exactly the 69 upgrades, or a typo would leave one that never
# unlocks.
_DI_CURATED_COVERAGE: List[str] = (
    list(DI_FREE_UPGRADES)
    + [name for g in DI_CURATED_GROUPS for name in g.upgrades]
    + [DI_INTERNAL_BY_DISPLAY[display] for display in DI_CURATED_SINGLES]
)
assert len(_DI_CURATED_COVERAGE) == len(set(_DI_CURATED_COVERAGE)), (
    "an upgrade is claimed twice by the curated Divine Inspiration tables")
assert set(_DI_CURATED_COVERAGE) == {u.internal for u in DIVINE_INSPIRATION}, (
    "the curated Divine Inspiration tables do not cover exactly the 69 upgrades")


# 25 buildings whose first construction sends a check, out of ~85. `tier` is the tier of the
# Divine Inspiration upgrade that unlocks it, which the depth bands in rules.py read.
#
# Nothing here may need a doctrine-gated system (Drinkhouse, Mating Tent, Tailor and the like),
# since a player who picks the other doctrine could never build it. Leader Tent is fine: its
# System_PlayerTent is granted outside Survival mode. Order sets the location ids, so append only.


class BuildingData(NamedTuple):
    """One buildable structure, with the DI tier that unlocks it."""
    display: str
    internal: str  # StructureBrain.TYPES
    tier: int      # of the DI upgrade that unlocks it
    # The UpgradeSystem.Type that StructuresData.GetUnlocked checks before the structure can be
    # placed. Not always the same name as the building: Compost Bin is Followers_Compost.
    upgrade: str
    # The region whose grass drops a material in its cost (StructuresData.GetCost), or "" when
    # everything it costs can be found anywhere.
    material_region: str = ""
    # Costs refined logs, stone or gold, which the base game only makes at a Refinery.
    needs_refinery: bool = False


BUILDINGS = [
    # Tier 1 is buildable from the start.
    BuildingData("Temple", "TEMPLE", 1, "Building_Temple"),
    # "Sleeping Bag", singular, is the structure. The Divine Inspiration upgrade that unlocks
    # it is "Sleeping Bags", plural. Both are right, because they're different things.
    BuildingData("Sleeping Bag", "BED", 1, "Building_Beds"),
    BuildingData("Body Pit", "BODY_PIT", 1, "Building_BodyPit"),
    BuildingData("Farm Plot", "FARM_PLOT", 1, "Building_Farms"),
    BuildingData("Farmer Station", "FARM_STATION", 1, "Building_FollowerFarming"),
    # Tier 2
    BuildingData("Missionary", "MISSIONARY", 2, "Building_Missionary"),
    BuildingData("Offering Statue", "OFFERING_STATUE", 2, "Shrine_OfferingStatue"),
    BuildingData("Tabernacle", "SHRINE_PASSIVE", 2, "Shrine_PassiveShrines"),
    BuildingData("Shelter", "BED_2", 2, "Building_BetterBeds"),
    BuildingData("Prison", "PRISON", 2, "Building_Prison"),
    BuildingData("Lumberyard", "LUMBERJACK_STATION", 2, "Economy_Lumberyard"),
    BuildingData("Stone Mine", "BLOODSTONE_MINE", 2, "Economy_Mine"),
    BuildingData("Demonic Summoning Circle", "DEMON_SUMMONER", 2, "Building_DemonSummoner"),
    # Tier 3
    BuildingData("Confession Booth", "CONFESSION_BOOTH", 3, "Building_ConfessionBooth",
                 needs_refinery=True),
    BuildingData("Refinery", "REFINERY", 3, "Economy_Refinery"),
    # 10 Camellia, which only grows in Darkwood.
    BuildingData("Healing Bay", "HEALING_BAY", 3, "Building_HealingBay", "Darkwood",
                 needs_refinery=True),
    BuildingData("Outhouse", "OUTHOUSE", 3, "Building_Outhouse",
                 needs_refinery=True),
    BuildingData("Janitor Station", "JANITOR_STATION", 3, "Building_JanitorStation",
                 needs_refinery=True),
    BuildingData("Fertiliser Silo", "SILO_FERTILISER", 3, "Building_SiloFertiliser",
                 needs_refinery=True),
    BuildingData("Harvest Totem", "HARVEST_TOTEM", 3, "Building_HarvestTotem",
                 needs_refinery=True),
    # Tier 4
    # The structure is the "Compost Bin". "Compost" is the upgrade that unlocks it.
    # 10 Spider Silk, which only Silk Cradle has in the base game.
    BuildingData("Compost Bin", "COMPOST_BIN", 4, "Followers_Compost", "Silk Cradle",
                 needs_refinery=True),
    BuildingData("Shared Shelter", "SHARED_HOUSE", 4, "Building_Shared_House",
                 needs_refinery=True),
    BuildingData("Morgue", "MORGUE_1", 4, "Building_Morgue_1"),
    # Tier 5
    BuildingData("Kitchen", "KITCHEN", 5, "Building_Kitchen",
                 needs_refinery=True),
    # 10 Spider Silk, like the Compost Bin.
    BuildingData("Leader Tent", "LEADER_TENT", 5, "Building_LeaderTent", "Silk Cradle"),
]

# Broom levels from sweeping. The Nth level is the Nth check. The table has ten, for stable ids.
BROOM_LEVEL_COUNT = 10

# The game stops raising ChoreXPLevel at 9 (PlayerChoreXPBarController.cs:140), so level 10 can
# never fire. Its location stays in the table so no id moves, but a seed never creates it.
BROOM_REACHABLE_LEVELS = 9


# Every tarot card the game has, 85 of them, with its real in-game name from an F4 dump and its
# TarotCards.Card enum name. The flags decide which a seed uses. Order sets the ids, so append
# only.
TAROT_ITEM_OFFSET = 600


class TarotCardData(NamedTuple):
    """One Tarot card - display name, the game's enum name, and its pool flags."""
    display: str
    internal: str
    # Woolhaven DLC card. Only in the pool when Include Woolhaven DLC is on.
    dlc: bool = False
    # Co-op only. In AllTrinkets, but meaningless in a solo seed, so never pooled.
    coop: bool = False
    # Held from the start, and nothing in the game can unlock one again, so these stay out of
    # the managed pool. See pick_tarot_cards.
    default: bool = False
    # Only obtainable after the vanilla final boss. See POSTGAME_TAROT_CARDS.
    postgame: bool = False
    # Earned through content locked to one crusade region, so its check belongs in that
    # region rather than in Cult. See REGION_TAROT_CARDS.
    region: Optional[str] = None

    @property
    def item_name(self) -> str:
        return ap_item_name("Tarot", self.display)


TAROT_CARDS = [
    TarotCardData("The Hearts I", "Hearts1", default=True),
    TarotCardData("The Hearts II", "Hearts2"),
    TarotCardData("The Hearts III", "Hearts3"),
    TarotCardData("The Lovers I", "Lovers1", default=True),
    TarotCardData("The Lovers II", "Lovers2"),
    TarotCardData("All Seeing Sun", "Sun"),
    TarotCardData("Weeping Moon", "Moon"),
    TarotCardData("Gift From Below", "GiftFromBelow", default=True),
    TarotCardData("The Arachnid", "Spider", default=True),
    TarotCardData("Diseased Heart", "DiseasedHeart", default=True),
    TarotCardData("True Sight", "EyeOfWeakness", default=True),
    TarotCardData("Fervour's Host", "Arrows"),
    TarotCardData("Death's Door", "DeathsDoor", default=True),
    TarotCardData("The Deal", "TheDeal"),
    TarotCardData("Telescope", "Telescope", default=True),
    TarotCardData("Hands of Rage", "HandsOfRage"),
    TarotCardData("Nature's Boon", "NaturesGift"),
    TarotCardData("The Burning Dead", "Skull"),
    TarotCardData("Ambrosia", "Potion"),
    TarotCardData("The Path", "MovementSpeed"),
    TarotCardData("Divine Strength", "AttackRate", default=True),
    TarotCardData("Master of the Art", "IncreasedDamage", default=True),
    TarotCardData("Fervour's Harvest", "IncreaseBlackSoulsDrop", default=True),
    TarotCardData("Soul Snatcher", "HealChance"),
    TarotCardData("Shield of Faith", "NegateDamageChance", default=True),
    TarotCardData("The Bomb", "BombOnRoll"),
    TarotCardData("Ichor Earned", "GoopOnDamaged"),
    TarotCardData("Ichor Lingered", "GoopOnRoll"),
    TarotCardData("Mithridatism", "PoisonImmune"),
    TarotCardData("Blazing Trail", "DamageOnRoll"),
    TarotCardData("Fortune's Blessing", "HealTwiceAmount", default=True),
    TarotCardData("Divine Curse", "AmmoEfficient", default=True),
    TarotCardData("Strength from Within", "BlackSoulAutoRecharge"),
    TarotCardData("Strength from Without", "BlackSoulOnDamage"),
    TarotCardData("Neptune’s Curse", "NeptunesCurse"),
    TarotCardData("Rabbits Foot", "RabbitFoot", default=True),
    TarotCardData("The Collector", "MoreRelics"),
    TarotCardData("Kin of Turua", "TentacleOnDamaged"),
    TarotCardData("Godly Moment", "InvincibilityPerRoom"),
    TarotCardData("Retribution", "BombOnDamaged"),
    TarotCardData("The Intangible", "ImmuneToTraps"),
    TarotCardData("Wraith's Will", "WalkThroughBlocks"),
    TarotCardData("Consecrated Oil of Renewal", "DecreaseRelicCharge"),
    TarotCardData("The Reaching Tree", "AdventureMapFreedom"),
    TarotCardData("Spirit Salvager", "Recycle"),
    TarotCardData("Blind Wrath", "StrikeBack"),
    TarotCardData("The Vanquisher", "SurpriseAttack"),
    TarotCardData("Usurper Blessed", "BossHeal"),
    TarotCardData("Order of Purity", "NoCorruption"),
    TarotCardData("Temptation's Fate", "Sin"),
    TarotCardData("Favourable Winds", "ExtraMove"),
    TarotCardData("The Labyrinth", "ShuffleNode"),
    TarotCardData("Reckoning", "CorruptedBombsAndHealth"),
    TarotCardData("Mortal Oath", "CorruptedHeavy"),
    TarotCardData("Blighted Core", "CorruptedTradeOff"),
    TarotCardData("The Loathed", "CorruptedBlackHeartForRelic"),
    TarotCardData("The Hoarder", "CorruptedHealForRelic"),
    TarotCardData("Renegade Victorious", "CorruptedFullCorruption"),
    TarotCardData("Poison Taster", "CorruptedPoisonCoins"),
    TarotCardData("Sullied Oil", "CorruptedRelicCharge"),
    TarotCardData("Ichor Drained", "CorruptedGoopyTrail"),
    TarotCardData("The Comrades", "CoopBetterTogether", coop=True),
    TarotCardData("The Rivals", "CoopBetterApart", coop=True),
    TarotCardData("Bonds of Battle", "CoopBonded", coop=True),
    TarotCardData("The Synchronous", "CoopGoodTiming", coop=True),
    TarotCardData("Flint and Steel", "CoopExplosive", coop=True),
    TarotCardData("Frozen Heart", "FrostHeart", dlc=True),
    TarotCardData("Molten Heart", "FlameHeart", dlc=True),
    TarotCardData("Shearing Blade", "EasyMoney", dlc=True),
    TarotCardData("Verglas Shard", "HighRoller", dlc=True),
    TarotCardData("Winter Welcomed", "FrostedEnemies", dlc=True),
    TarotCardData("Frost's Bite", "LastChance", dlc=True),
    TarotCardData("The Joker", "Joker", dlc=True),
    TarotCardData("False Eyes", "MutatedNegateHit", dlc=True),
    TarotCardData("Lost Bones", "MutatedDropRotburn", dlc=True),
    TarotCardData("Bared Teeth", "MutatedFreezeOnHit", dlc=True),
    TarotCardData("Stolen Bile", "MutatedResurrectFullHealth", dlc=True),
    TarotCardData("Unbent Spirit", "MutatedInvincibility", dlc=True),
    TarotCardData("Wayward Dreams", "MutatedSpawnRotDemons", dlc=True),
    TarotCardData("The Faithless", "EmptyFervourCritical", dlc=True),
    TarotCardData("As Above, So Below", "KillEnemiesOnResurrect", dlc=True),
    TarotCardData("The Alchemist", "RoomEnterCritter", dlc=True),
    TarotCardData("The Stray", "HitKillEnemy", dlc=True),
    TarotCardData("The Bellwether", "SummonGhost", dlc=True),
    TarotCardData("Solstice Night", "HeartTarotDrawn", dlc=True),
]

# Cards you can only get after beating the vanilla final boss. That means the Mystic Cellar,
# which opens afterwards, and the corrupted set from the Goat Statue.
#
# Left out of seeds whose goal ends before then, since an unreachable location fails generation.
POSTGAME_TAROT_CARDS = {
    # Mystic Cellar
    "AdventureMapFreedom", "Recycle", "StrikeBack", "SurpriseAttack", "BossHeal",
    "Sin", "ExtraMove", "ShuffleNode",
    # Goat Statue, corrupted set
    "NoCorruption", "CorruptedBombsAndHealth", "CorruptedHeavy", "CorruptedTradeOff",
    "CorruptedBlackHeartForRelic", "CorruptedHealForRelic", "CorruptedFullCorruption",
    "CorruptedPoisonCoins", "CorruptedRelicCharge", "CorruptedGoopyTrail",
}

# Cards earned through one region's content, so their checks sit in that region. Knucklebones
# opponents are met in their region before they move to Ratau's, so meeting them is the gate.
REGION_TAROT_CARDS = {
    # Beat Flinky at knucklebones. Flinky is met in Anura.
    "PoisonImmune": "Anura",
    # Beat Shroomy at knucklebones. Shroomy is met in Silk Cradle.
    "BlackSoulAutoRecharge": "Silk Cradle",
    # Another knucklebones opponent, met in Anchordeep.
    "BlackSoulOnDamage": "Anchordeep",
    # Buy followers from Helob four times during crusades (spiderShop.cs:173 needs uses > 3).
    # Helob is met in Silk Cradle.
    "Arrows": "Silk Cradle",
    # From the fisherman, who lives in Pilgrim's Passage, Darkwood's hub. Reaching him is the
    # whole condition. No Fishing Rod needed.
    "NeptunesCurse": "Darkwood",
}

# How hard a Cult card is to earn, lowest first, for the depth bands. Unlisted cards sit in the
# middle.
TAROT_TIERS = {
    "Hearts2": 0,
    "Potion": 0,
    "Hearts3": 1,
    "Lovers2": 1,
    "MoreRelics": 2,
    "ImmuneToTraps": 2,
    "DecreaseRelicCharge": 2,
}
_DEFAULT_TAROT_TIER = 1

TAROT_CARDS = [
    card._replace(
        postgame=card.internal in POSTGAME_TAROT_CARDS,
        region=REGION_TAROT_CARDS.get(card.internal),
    )
    for card in TAROT_CARDS
]


def tarot_tier(card: TarotCardData) -> int:
    return TAROT_TIERS.get(card.internal, _DEFAULT_TAROT_TIER)


item_table: Dict[str, ItemData] = {
    PROGRESSIVE_REGION_ACCESS: ItemData(offset + 1, ItemClassification.progression, "Region"),
    **{
        name: ItemData(offset + 2 + i, ItemClassification.progression, "Region")
        for i, name in enumerate(DOMAIN_ITEMS)
    },

    # Placeholders no seed uses. Their ids stay taken.
    "Doctrine Unlock": ItemData(offset + 100, ItemClassification.useful, "Doctrine"),
    "Structure Unlock": ItemData(offset + 101, ItemClassification.useful, "Structure"),

    # Relics, also unused so far.
    ap_item_name("Relic", "Beads of the Anchorite"):
        ItemData(offset + 130, ItemClassification.useful, "Relic"),
    ap_item_name("Relic", "Clauneck's Mirror"):
        ItemData(offset + 131, ItemClassification.useful, "Relic"),

    # Filler. Ids 200-205 belonged to older single-resource items and stay retired.
    "Follower Level Up": ItemData(offset + 206, ItemClassification.filler, "Filler"),
    "Construction Bundle": ItemData(offset + 207, ItemClassification.filler, "Filler"),
    "Larder Bundle": ItemData(offset + 208, ItemClassification.filler, "Filler"),
    "Ritual Bundle": ItemData(offset + 209, ItemClassification.filler, "Filler"),
    "Artisan Bundle": ItemData(offset + 210, ItemClassification.filler, "Filler"),
    "Treasury Bundle": ItemData(offset + 211, ItemClassification.filler, "Filler"),
    "Darkwood Bundle": ItemData(offset + 212, ItemClassification.filler, "Filler"),
    "Anura Bundle": ItemData(offset + 213, ItemClassification.filler, "Filler"),
    "Anchordeep Bundle": ItemData(offset + 214, ItemClassification.filler, "Filler"),
    "Silk Cradle Bundle": ItemData(offset + 215, ItemClassification.filler, "Filler"),

    # Trap.
    "Dissent Trap": ItemData(offset + 300, ItemClassification.trap, "Trap"),
}

# Sermons are useful, not progression, since no rule names them. Ids follow SERMON_UPGRADES.
item_table.update({
    sermon_item_name(name): ItemData(
        offset + SERMON_ITEM_OFFSET + i,
        ItemClassification.useful,
        "Sermon",
        all(dlc for _, dlc in tiers),
    )
    for i, (name, tiers) in enumerate(SERMON_ITEM_UPGRADES.items())
})

# Every card gets an id, co-op ones included, so pooling one later moves nothing. Useful, not
# progression, since no rule names a card. Woolhaven's are filler: their checks are all excluded,
# and there has to be one filler item per excluded check or generation fails.
item_table.update({
    card.item_name: ItemData(
        offset + TAROT_ITEM_OFFSET + i,
        ItemClassification.filler if card.dlc else ItemClassification.useful,
        "Tarot",
        card.dlc,
    )
    for i, card in enumerate(TAROT_CARDS)
})

def poolable_tarot_cards(
    include_woolhaven: bool, include_postgame: bool = False
) -> List[TarotCardData]:
    """Cards this seed can manage. Never co-op cards, Woolhaven ones only with the DLC on, and
    post-game ones only when the goal gets that far."""
    return [
        c for c in TAROT_CARDS
        if not c.coop
        and (include_woolhaven or not c.dlc)
        and (include_postgame or not c.postgame)
    ]


# Weapons and curses are progression because a rule names them: "Weapon - Apostate's Cleaver"
# can't be checked until the Axe is granted.
item_table.update({
    e.item_name: ItemData(e.code, ItemClassification.progression, "Weapon", e.dlc)
    for e in WEAPONS
})
item_table.update({
    e.item_name: ItemData(e.code, ItemClassification.progression, "Curse", e.dlc)
    for e in CURSES
})


# Divine Inspiration techs are useful, not progression, since no rule names them. The point item
# for checks_and_points gets its own id.
item_table.update({
    u.item_name: ItemData(offset + DI_ITEM_OFFSET + i, ItemClassification.useful,
                          "DivineInspiration")
    for i, u in enumerate(DIVINE_INSPIRATION)
})
item_table[DI_POINT] = ItemData(
    offset + DI_ITEM_OFFSET + len(DIVINE_INSPIRATION),
    ItemClassification.useful,
    "DivineInspirationPoint",
)

# The curated block's grouped items, at their own offset. Its singles reuse the ids above.
item_table.update({
    g.item_name: ItemData(
        offset + DI_CURATED_ITEM_OFFSET + i, g.classification, "DivineInspiration")
    for i, g in enumerate(DI_CURATED_GROUPS)
})

# Cosmetics the client grants outright. Filler, since nothing in logic asks for a form.
item_table.update({
    c.form_item_name: ItemData(offset + FORM_ITEM_OFFSET + i, ItemClassification.filler,
                               "FollowerForm")
    for i, c in enumerate(FORM_ITEMS)
})
item_table.update({
    c.decoration_item_name: ItemData(offset + DECORATION_ITEM_OFFSET + i,
                                     ItemClassification.filler, "Decoration")
    for i, c in enumerate(DECORATION_ITEMS)
})

# The items forced into sphere 1, and the family the deeper checks gate on. Both are derived from
# the table so a retiered or renamed family can't leave a consumer pointing at nothing.
DI_EARLY_ITEM_NAMES: Tuple[str, ...] = tuple(
    g.item_name for g in DI_CURATED_GROUPS if g.early)
# Bound to the group directly rather than searched for by classification: marking a second family
# `progression` for any unrelated reason would otherwise silently repoint the gate in rules.py.
DI_GATE_ITEM = DI_PROGRESSIVE_CULT

# A duplicate id would make the client apply the wrong item, and an id past location_offset
# would collide with a location.
_codes = [data.code for data in item_table.values() if data.code is not None]
_duplicate_codes = {code for code, count in Counter(_codes).items() if count > 1}
assert not _duplicate_codes, (
    f"two item names share an id: {sorted(_duplicate_codes)} - the client keys off the id, so "
    f"one of them would apply as the other")

assert max(_codes) < location_offset, (
    f"item ids reach {max(_codes)}, which is past the location range starting at "
    f"{location_offset} - the two would collide")


# Two rows with the same name collapse into one entry silently, so each block's count is checked
# against its source list.
_expected_counts = {
    "Tarot": len(TAROT_CARDS),
    "Weapon": len(WEAPONS),
    "Curse": len(CURSES),
    "DivineInspiration": len(DIVINE_INSPIRATION) + len(DI_CURATED_GROUPS),
    "FollowerForm": len(FORM_ITEMS),
    "Decoration": len(DECORATION_ITEMS),
}
for _category, _expected in _expected_counts.items():
    _actual = sum(1 for data in item_table.values() if data.category == _category)
    assert _actual == _expected, (
        f"{_category} has {_actual} items but its source list holds {_expected} - two rows share "
        f"a display name, so one silently overwrote the other")

# Sermons collapse into chains by design, so their raw rows are checked for duplicates instead.
_sermon_displays = [display for display, _, _ in SERMON_UPGRADES]
assert len(_sermon_displays) == len(set(_sermon_displays)), (
    "two sermon rows share a display name, so one silently overwrote the other")


filler_table = [name for name, data in item_table.items() if data.category == "Filler"]
trap_table = [name for name, data in item_table.items() if data.category == "Trap"]

# How often each filler item is picked. Follower Level Up is rarer because it speeds up every
# later sermon. A filler item missing here gets weight 1 rather than vanishing.
item_pool_weights: Dict[str, int] = {
    "Construction Bundle": 10,
    "Larder Bundle": 8,
    "Ritual Bundle": 8,
    "Artisan Bundle": 6,
    "Treasury Bundle": 6,
    "Darkwood Bundle": 4,
    "Anura Bundle": 4,
    "Anchordeep Bundle": 4,
    "Silk Cradle Bundle": 4,
    "Follower Level Up": 4,
}


def weighted_filler_names() -> List[str]:
    """filler_table expanded by weight, for random.choice to sample from."""
    expanded: List[str] = []
    for name in filler_table:
        expanded.extend([name] * item_pool_weights.get(name, 1))
    return expanded


def create_item(name: str, player: int) -> CultOfTheLambItem:
    data = item_table[name]
    return CultOfTheLambItem(name, data.classification, data.code, player)
