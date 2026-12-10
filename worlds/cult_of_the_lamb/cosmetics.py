"""Follower forms and decorations as checks and items.
The game drops a random unowned one from the region's pool, so each region gets numbered checks
("Darkwood - Follower Form 3" at three owned).
The items are Twitch, event and crossover cosmetics. Never paid packs, the plush bonus or the
pre-order form."""

from typing import Dict, List, NamedTuple, Tuple

# Region -> how many of its forms a player can earn, from the client's F9 pool dump.
# WorshipperData entries with that DropLocation that aren't bosses, blacklisted, hidden or
# invariant. That's DataManager.GetRandomLockedSkin's filter, less hidden forms.
FORM_CHECKS: Dict[str, int] = {
    "Darkwood": 7,
    "Anura": 7,
    "Anchordeep": 6,
    "Silk Cradle": 5,
}

# Region -> how many of its decoration set a player can earn, from the same dump.
# Each region draws from one DecorationType (DataManager.GetDecorationListFromLocation), less the
# game's blacklist. None is gated by a tech.
DECORATION_CHECKS: Dict[str, int] = {
    "Darkwood": 7,
    "Anura": 5,
    "Anchordeep": 7,
    "Silk Cradle": 7,
}

# Region -> the game's names for its pools, sent to the client
REGION_FORM_POOLS: Dict[str, str] = {
    "Darkwood": "Dungeon1",
    "Anura": "Dungeon2",
    "Anchordeep": "Dungeon3",
    "Silk Cradle": "Dungeon4",
}
REGION_DECORATION_SETS: Dict[str, str] = {
    "Darkwood": "Dungeon1",
    "Anura": "Mushroom",
    "Anchordeep": "Crystal",
    "Silk Cradle": "Spider",
}

# A form from one fixed source instead of a region's random drop, with a named check
class NamedForm(NamedTuple):
    location: str
    region: str
    skin: str
    # Other regions the source needs, beyond the one it sits in
    also_needs: Tuple[str, ...] = ()


NAMED_FORM_CHECKS: List[NamedForm] = [
    # At Ratau's Lonely Shack, open from the start
    NamedForm("Lonely Shack - Shrew Form", "Cult", "Shrew"),
    # Drops once five of Darkwood's squirrels are caught, CritterSquirrel (:238-259)
    NamedForm("Darkwood - Squirrel Form", "Darkwood", "Squirrel"),
    # A pickup beside Midas's throne in Midas's Cave, Silk Cradle's hub.
    # Placed in the scene. The skin name still needs an F9 to confirm.
    NamedForm("Midas's Cave - Starfish Form", "Silk Cradle", "Starfish"),
    # Catch the crab in Smuggler's Sanctuary, Anchordeep's hub, Interaction_CatchSpider (:66)
    NamedForm("Smuggler's Sanctuary - Crab Form", "Anchordeep", "Crab"),
    # The lighthouse keeper in Pilgrim's Passage wants 25 Crystal from Anchordeep.
    # HubShoreManager (:206-223), then GiveCrystalSkin.
    NamedForm("Pilgrim's Passage - Axolotl Form", "Darkwood", "Axolotl", ("Anchordeep",)),
    # Catch 10 spiders at the base from day 5, then bury the skull that drops.
    # Interaction_CatchSpider (:99), Interaction_WebberSkull (:245-316).
    NamedForm("Base - Webber Form", "Cult", "Webber"),
]

# Item ids come from list position: append only
FORM_ITEM_OFFSET = 900
DECORATION_ITEM_OFFSET = 930


class CosmeticItem(NamedTuple):
    display: str
    internal: str

    @property
    def form_item_name(self) -> str:
        return f"Follower Form - {self.display}"

    @property
    def decoration_item_name(self) -> str:
        return f"Decoration - {self.display}"


# Twitch drops and the support-streamer form (DataManager.ActivateTwitchDrop*,
# ActivateSupportStreamer), then the event and promo forms (SpecialEventSkins).
# All free, and none can be earned once its drop or event is over.
FORM_ITEMS: List[CosmeticItem] = [
    CosmeticItem("Twitch Mouse", "TwitchMouse"),
    CosmeticItem("Twitch Cat", "TwitchCat"),
    CosmeticItem("Twitch Dog", "TwitchDog"),
    CosmeticItem("Twitch Dog Alt", "TwitchDogAlt"),
    CosmeticItem("Twitch Poggers", "TwitchPoggers"),
    CosmeticItem("Lion", "Lion"),
    CosmeticItem("Penguin", "Penguin"),
    CosmeticItem("Pelican", "Pelican"),
    CosmeticItem("Kiwi", "Kiwi"),
    CosmeticItem("Teddy Dog", "DogTeddy"),
    CosmeticItem("Anglerfish", "Anglerfish"),
    CosmeticItem("Sea Butterfly", "SeaButterfly"),
    CosmeticItem("Jellyfish", "Jellyfish"),
    CosmeticItem("Leech", "Leech"),
    CosmeticItem("Tongue Lizard", "LizardTongue"),
    CosmeticItem("Crow", "Crow"),
    CosmeticItem("Bat Demon", "BatDemon"),
    CosmeticItem("Deer Skull", "DeerSkull"),
    CosmeticItem("Star Bunny", "StarBunny"),
    CosmeticItem("Volvy", "Volvy"),
]

# Twitch drops, then the event and crossover sets (DecorationType.Special_Events and Christmas).
# Not the paid Cultist, Heretic, Sinful and Pilgrim structures, or DECORATION_PLUSH.
# Not the seven Don't Starve pieces Webber's grave unlocks.
DECORATION_ITEMS: List[CosmeticItem] = [
    CosmeticItem("Twitch Crown Flag", "DECORATION_TWITCH_FLAG_CROWN"),
    CosmeticItem("Twitch Mushroom Bag", "DECORATION_TWITCH_MUSHROOM_BAG"),
    CosmeticItem("Twitch Rose Bush", "DECORATION_TWITCH_ROSE_BUSH"),
    CosmeticItem("Twitch Stone Flag", "DECORATION_TWITCH_STONE_FLAG"),
    CosmeticItem("Twitch Stone Statue", "DECORATION_TWITCH_STONE_STATUE"),
    CosmeticItem("Twitch Wooden Guardian", "DECORATION_TWITCH_WOODEN_GUARDIAN"),
    CosmeticItem("Gnome 1", "DECORATION_GNOME1"),
    CosmeticItem("Gnome 2", "DECORATION_GNOME2"),
    CosmeticItem("Gnome 3", "DECORATION_GNOME3"),
    CosmeticItem("Goat Lantern", "DECORATION_GOAT_LANTERN"),
    CosmeticItem("Goat Statue", "DECORATION_GOAT_STATUE"),
    CosmeticItem("Goat Plant", "DECORATION_GOAT_PLANT"),
    CosmeticItem("Stone Candle Lamp", "DECORATION_STONE_CANDLE_LAMP"),
    CosmeticItem("Post Box", "DECORATION_POST_BOX"),
    CosmeticItem("Flower Cart", "DECORATION_FLOWER_CART"),
    CosmeticItem("Flower Bottle", "DECORATION_FLOWER_BOTTLE"),
    CosmeticItem("Mushroom Candle", "DECORATION_MUSHROOM_CANDLE_2"),
    CosmeticItem("Leafy Sculpture", "DECORATION_LEAFY_SCULPTURE"),
    CosmeticItem("Halloween Candle", "DECORATION_HALLOWEEN_CANDLE"),
    CosmeticItem("Halloween Skull", "DECORATION_HALLOWEEN_SKULL"),
    CosmeticItem("Halloween Tree", "DECORATION_HALLOWEEN_TREE"),
    CosmeticItem("Halloween Pumpkin", "DECORATION_HALLOWEEN_PUMPKIN"),
    CosmeticItem("Christmas Tree", "DECORATION_CHRISTMAS_TREE"),
    CosmeticItem("Christmas Snowman", "DECORATION_CHRISTMAS_SNOWMAN"),
    CosmeticItem("Christmas Candle", "DECORATION_CHRISTMAS_CANDLE"),
    CosmeticItem("Christmas Candy Cane", "DECORATION_CHRISTMAS_CANDYCANE"),
    CosmeticItem("Lunar New Year Tree", "DECORATION_CNY_TREE"),
    CosmeticItem("Lunar New Year Dragon", "DECORATION_CNY_DRAGON"),
    CosmeticItem("Lunar New Year Lantern", "DECORATION_CNY_LANTERN"),
    CosmeticItem("Beefalo Skeleton", "DECORATION_DST_BEEFALOSKELETON"),
    CosmeticItem("Glommer Statue", "DECORATION_DST_GLOMMERSTATUE"),
    CosmeticItem("Palworld Lamb", "DECORATION_PALWORLD_LAMB"),
    CosmeticItem("Palworld Lantern", "DECORATION_PALWORLD_LANTERN"),
    CosmeticItem("Palworld Plant", "DECORATION_PALWORLD_PLANT"),
    CosmeticItem("Palworld Statue", "DECORATION_PALWORLD_STATUE"),
    CosmeticItem("Palworld Tree", "DECORATION_PALWORLD_TREE"),
]


def form_location_names(region: str) -> List[str]:
    return [f"{region} - Follower Form {n}" for n in range(1, FORM_CHECKS[region] + 1)]


def decoration_location_names(region: str) -> List[str]:
    return [f"{region} - Decoration {n}" for n in range(1, DECORATION_CHECKS[region] + 1)]
