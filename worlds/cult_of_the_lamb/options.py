from dataclasses import dataclass

from .locations import DIVINE_INSPIRATION_COUNT
from Options import Choice, PerGameCommonOptions, Range, Toggle


class Goal(Choice):
    """bishops:   defeat N of Leshy / Heket / Kallamar / Shamura
    witnesses: defeat N of Agares / Bathin / Astaroth / Allocer
               (each Witness only becomes fightable after its region's Bishop is beaten)
    narinder:  beat the game. Always needs every region, and ignores required_count
    early_narinder: defeat required_count Bishops and the Gateway opens as if all four
               were dead, then beat Narinder to win."""
    display_name = "Goal"
    option_bishops = 0
    option_witnesses = 1
    option_narinder = 2
    option_early_narinder = 3
    default = 0


class RequiredCount(Range):
    """How many of the goal's four encounters are required to win (1-4). Lowering this does not
    change the location or item counts, only how early the completion condition trips. On
    early_narinder it is how many Bishops are required before you can fight Narinder."""
    display_name = "Required Count"
    range_start = 1
    range_end = 4
    default = 4


class NarinderRitualFollowers(Range):
    """How many Followers the portal before Narinder needs to open (0-20).
    Vanilla default is 20 Followers."""
    display_name = "Narinder Ritual Followers"
    range_start = 0
    range_end = 20
    default = 10


class ArchipelagoObjectiveGuide(Toggle):
    """Adds an Archipelago checklist to the pause menu's Quests tab: the win condition, region
    access, and one live-progress line per active check block. Pure guidance: it creates no
    locations and no items."""
    display_name = "Archipelago Objective Guide"
    default = True


class VanillaFollowerQuests(Choice):
    """How much of the game's own ~87 follower quests stays in rotation. Most are busywork that
    don't interact with AP, but turning one in is also the main source of
    follower loyalty XP, so the default trims rather than wipes.

    unchanged:    vanilla, every quest offered
    thin_trickle: keep rituals, crusade collections and the follower story chains, drop the rest
    story_only:   story chains and nothing else
    none:         no follower quests at all"""
    display_name = "Vanilla Follower Quests"
    option_unchanged = 0
    option_thin_trickle = 1
    option_story_only = 2
    option_none = 3
    default = 1


class RegionAccessOrder(Choice):
    """Which region is free at the start. With progressive region items it also sets the order
    the rest open in. With named items they open whenever their items turn up.
    vanilla_order:         Darkwood is free (progressive: then Anura, Anchordeep, Silk Cradle)
    randomized:            any region can be the free one (progressive: random order after it)
    randomized_safe_start: Same as randomized, but never Silk Cradle first
                           (costs you your Followers, which is rough early)
    all_unlocked:          no gating at all, so every region is open from the start"""
    display_name = "Region Access Order"
    option_vanilla_order = 0
    option_randomized = 1
    option_randomized_safe_start = 2
    option_all_unlocked = 3
    default = 2


class RegionAccessItems(Choice):
    """named:       one item per locked region ("Bishop's Domain - Anchordeep")
    progressive: one "Progressive Bishop's Domain" item that opens the next region in order
    Ignored with all_unlocked, which has no region items."""
    display_name = "Region Access Items"
    option_named = 0
    option_progressive = 1
    default = 0


class IncludeWoolhaven(Toggle):
    """Include content from the paid Woolhaven DLC.

    Only enable this if you actually own Woolhaven. The client cannot grant DLC content you
    don't have, and a seed generated with this on and played without the DLC is unbeatable."""
    display_name = "Include Woolhaven DLC"
    default = False


class RandomizeSermonUpgrades(Toggle):
    """Randomize the Temple sermon upgrades. When on, filling the sermon bar sends a check
    instead of opening the upgrade-choice screen, and the upgrades arrive as Archipelago
    items. 32 checks, or 38 with Woolhaven.

    Might of the Devout, Hearts of the Faithful and Fervour of the Righteous are progressive
    (the Nth copy grants the Nth tier). Everything else, meaning the weapon affixes, curse
    packs, Heavy Attack masteries and relic unlocks is its own named item."""
    display_name = "Randomize Sermon Upgrades"
    default = True


class FollowerMilestoneChecks(Toggle):
    """Send a check for each of your first 20 recruited Followers. Counted as ever-recruited, so
    losing Followers can't make a passed milestone unreachable."""
    display_name = "Follower Milestone Checks"
    default = True


class SermonXpCap(Range):
    """The most one Temple sermon can cost.
    The default is tuned for a seed of roughly six-ish hours, which puts the sermon block at about
    35 sermons. Raise it for a longer game, or set 0 to leave the game's own curve alone."""
    display_name = "Sermon XP Cap"
    range_start = 0
    range_end = 100
    default = 20


# Ceiling for StructuresData.BuildDurationGameMinutes, a build progress total, not a duration.
# A hammer swing adds 5, Interaction_PlayerBuild (:133). A Follower adds game time.
# 30 is six swings, the same as a Bed or a Farm Plot.
FAST_BUILD_MINUTES = 30


class FastBuild(Toggle):
    """Makes building in the base faster if you want. Less time wasted waiting."""
    display_name = "Fast Build"
    default = True


class BuildingChecks(Toggle):
    """Send a check the first time you construct each of 25 curated buildings: Temple, Sleeping
    Bags, Missionary, Tabernacle, Offering Statue, Confession Booth, Kitchen and so on. Not
    the ~200 decorations, and not upgrade tiers (except Shelter).

    First construction of each building only.
    Connecting on a save that already has buildings standing sends the whole backlog at once.

    Nothing behind PleasureSystem / TailorSystem / DiscipleSystem is on the list yet."""
    display_name = "Building Checks"
    default = True


class BroomChecks(Toggle):
    """Send a check for each of the 9 broom levels."""
    display_name = "Broom Checks"
    default = True


class TrapPercentage(Range):
    """What percentage of the filler items in your seed are traps instead (0-50). Traps replace
    filler only, never a real item."""
    display_name = "Trap Percentage"
    range_start = 0
    range_end = 50
    default = 5


class TarotShopChecks(Toggle):
    """Send a check for each Tarot Card bought from a hub shop (16 slots across the four hubs)."""
    display_name = "Tarot Shop Checks"
    default = True


class SnailShrineChecks(Toggle):
    """Send a check for each of the 5 Snail Shrines you make a Shell offering at."""
    display_name = "Snail Shrine Checks"
    default = True


class RandomizeTarotCards(Toggle):
    """Randomize the Tarot Card collection. The cards this seed manages are taken out of your
    collection on connect and come back as Archipelago items. Shop cards are checked at the
    shop slot, and the 15 the game starts you with are left alone. Adds no logical length,
    since no card is ever required."""
    display_name = "Randomize Tarot Cards"
    default = True


class StartingTarotCards(Range):
    """How many extra Tarot Cards to start with, on top of the 15 the game normally gives you.
    These have neither a check nor an item, so each one removes one of each. Has no effect
    with the vanilla_defaults pool below, since those 15 are never randomized."""
    display_name = "Starting Tarot Cards"
    range_start = 0
    range_end = 20
    default = 0


class StartingTarotPool(Choice):
    """Which cards the starting ones are drawn from.
    vanilla_defaults: the 15 the game normally starts you with
    any:              any randomizable card, Woolhaven ones included if the DLC is on"""
    display_name = "Starting Tarot Pool"
    option_vanilla_defaults = 0
    option_any = 1
    default = 0


class AllowAchievements(Toggle):
    """Allow Steam achievements while playing this seed.
    Off by default: Archipelago hands you content you did not earn. Off holds back every
    achievement, not only the ones Archipelago caused, and keeps holding them on this save
    while you're not connected. Nothing already earned is taken away."""
    display_name = "Allow Achievements"
    default = False


class Decorations(Choice):
    """What happens to the base's decorations.
    unchanged:  vanilla DI techs and shops
    unlock_all: everything researched or sold by the shopkeeper is available from the start,
                with no check and no item. DLC, event, trophy and Mystic Shop sets stay as they are
    checks:     each region's decorations are numbered checks (ex: "Anura - Decoration 3")
    checks_plus_free: the checks, plus everything unlock_all gives that isn't a check"""
    display_name = "Decorations"
    option_unchanged = 0
    option_unlock_all = 1
    option_checks = 2
    option_checks_plus_free = 3
    default = 0


class FollowerForms(Choice):
    """What happens to follower forms
    unchanged:  vanilla chests, rewards and quests
    unlock_all: every base-game form unlocks for free, plus Woolhaven's if you own it.
                Paid packs are never given out.
    checks:     each region's forms are numbered checks (ex: "Darkwood - Follower Form 3")
    checks_plus_free: the checks, plus everything unlock_all gives that isn't a check"""
    display_name = "Follower Forms"
    option_unchanged = 0
    option_unlock_all = 1
    option_checks = 2
    option_checks_plus_free = 3
    default = 0


class RandomizeWeapons(Toggle):
    """Randomize which weapon families you can find. Vanilla drip-feeds the Crusader's Blade,
    Apostate's Cleaver, Traitor's Razor, Warmaker's Hammer, Tempest's Gauntlets and Mayhem's
    Cannon. The first floor of a run hands you one you don't own, with the later families
    also gated on Bishops you have beaten. With this on, Archipelago
    sets the schedule: podiums, chests and choice rooms only offer families the multiworld has
    granted, and equipping one for the first time sends a check.

    Your weapons are never taken away, and WeaponPool/CursePool are never written to. Other
    systems do write to the save, so use a dedicated Archipelago save anyway. This only changes
    what gets offered."""
    display_name = "Randomize Weapons"
    default = True


class StartingWeapons(Range):
    """How many weapon families you begin with (1-7)."""
    display_name = "Starting Weapons"
    range_start = 1
    range_end = 7
    default = 1


class LegendaryWeapons(Choice):
    """Lets Legendary weapons turn up on ordinary weapon podiums in place of a normal weapon.
     off / rare (~1 offer in 10) / common (~1 in 4) / always

    WOOLHAVEN ONLY. Forced off without include_woolhaven, since Legendaries are DLC content.

    Picking one up adds it to your weapon pool for good, because the game records whatever you
    collect. Collecting all seven this way pops the all-Legendary achievement."""
    display_name = "Legendary Weapons"
    option_off = 0
    option_rare = 1
    option_common = 2
    option_always = 3
    default = 0


class RandomizeCurses(Toggle):
    """The curse-side counterpart, covering Flaming Shot, Touch of Turua, Divine Blast, Ichor
    Thrown and Death's Sweep. Teleport curses aren't randomized here since they come from
    the Woolhaven sermon upgrade."""
    display_name = "Randomize Curses"
    default = True


class StartingCurses(Range):
    """How many curse families you begin with (1-5)."""
    display_name = "Starting Curses"
    range_start = 1
    range_end = 5
    default = 1


class DivineInspirationMode(Choice):
    """Gather Devotion at the Shrine for 69 checks, 1 per tech.
    Checks send when the meter fills, so the Nth point you earn is the
    Nth check.

    off               : no interaction at all.
    checks_only       : filling the meter sends a check and you keep the point, as in vanilla.
    checks_and_points : filling the meter sends a check and the point is taken. Points come
                        back from Archipelago instead, to spend on whatever you like. 69 out,
                        69 back.
    checks_and_techs  : the point is taken and never returns. Archipelago grants the upgrades
                        directly.
    curated_checks    : as checks_and_techs, but the 69 upgrades are regrouped into 38 items: a
                        building and all its tiers arrive together, so "Missionary Network" is one
                        item rather than three. Five tier-1 upgrades (Temple, Farm Plot, Sleeping
                        Bags, Body Pit, Farming Bundle) are free from the start, since without
                        them the cult can't function at all."""
    display_name = "Divine Inspiration Mode"
    option_off = 0
    option_checks_only = 1
    option_checks_and_points = 2
    option_checks_and_techs = 3
    option_curated_checks = 4
    default = 3


class DivineInspirationDevotionCap(Range):
    """Most Devotion a single ability point may cost.

    Vanilla's curve scales up over time 1, 13, 29 etc. and caps in the 400s.
    The default here is tuned for a seed of roughly six-ish hours. Raise it for a
    longer game, or set 0 to leave the game's own curve alone."""

    display_name = "Divine Inspiration Devotion Cap"
    range_start = 0
    range_end = 465
    default = 70


class DivineInspirationChecks(Range):
    """For the curated_checks mode, how many Divine Inspiration checks we add (5-69).
    Every other mode always uses all 69."""
    display_name = "Divine Inspiration Checks"
    range_start = 5
    range_end = DIVINE_INSPIRATION_COUNT
    default = 30


class DivineInspirationShuffle(Choice):
    """Rearranges which tier each upgrade sits in. A layout change only: it doesn't change what
    Archipelago places or requires. It does nothing with checks_and_techs or curated_checks,
    which hand out upgrades directly.

    default             : the game's own layout
    random_except_first : tier 1 frozen (Temple, Farm Plot, Sleeping Bags, Body Pit, Farming
                          Bundle, Tailor), tiers 2-5 rearranged. Unchanged opening.
    true_random         : every tier rearranged, tier 1 included

    Some things never move/always stay safe:
    - The five central nodes (Temple, Cult II, Refinery, Cult III, Cult IV) stay in their own
      tier, since each must be bought to open the next one.
    - Slots that stay hidden until Tailor, sin or Disciples unlock keep their own upgrades, so
      nothing you need can get hidden there.
    - Sleeping Bags, Body Pit, Farm Plot, the Farmer Station, Lumberyard and Stone Mine always
      land in tier 1 or 2.
    - Families stay in order: a II or III never sits in an earlier tier than its I."""
    display_name = "Divine Inspiration Shuffle"
    option_default = 0
    option_random_except_first = 1
    option_true_random = 2
    default = 0


class DeathLink(Choice):
    """Standard Death Link with everyone else in the multiworld who has it on.
    off:     no deaths sent or received
    classic: a received death kills you wherever you are

    Permadeath saves are never killed. The game deletes a permadeath save on death, so a
    received death is refused and logged. You still send yours."""
    display_name = "Death Link"
    option_off = 0
    option_classic = 1
    # Accepts `death_link: true/false`, which most games use for a Toggle.
    # A Choice only matches its own names. Without these, generation fails.
    alias_true = 1
    alias_false = 0
    default = 0


class DeathLinkCooldown(Range):
    """How many seconds to ignore received deaths after one arrives (0-300)."""
    display_name = "Death Link Cooldown"
    range_start = 0
    range_end = 300
    default = 60


class DeathLinkFaithLoss(Range):
    """Cult Faith a death costs you (0-30). 10 is the default death cost."""
    display_name = "Death Link Faith Loss"
    range_start = 0
    range_end = 30
    default = 10


class DeathLinkAmnesty(Range):
    """How many of your own deaths are forgiven before one is sent (0-10). 0 sends every death.
    At 2, your third death is sent, then the count starts over. Deaths from other players always arrive."""
    display_name = "Death Link Amnesty"
    range_start = 0
    range_end = 10
    default = 0


@dataclass
class CultOfTheLambOptions(PerGameCommonOptions):
    goal: Goal
    required_count: RequiredCount
    narinder_ritual_followers: NarinderRitualFollowers
    archipelago_objective_guide: ArchipelagoObjectiveGuide
    vanilla_follower_quests: VanillaFollowerQuests
    region_access_order: RegionAccessOrder
    region_access_items: RegionAccessItems
    include_woolhaven: IncludeWoolhaven
    randomize_sermon_upgrades: RandomizeSermonUpgrades
    follower_milestone_checks: FollowerMilestoneChecks
    tarot_shop_checks: TarotShopChecks
    snail_shrine_checks: SnailShrineChecks
    randomize_tarot_cards: RandomizeTarotCards
    starting_tarot_cards: StartingTarotCards
    starting_tarot_pool: StartingTarotPool
    allow_achievements: AllowAchievements
    decorations: Decorations
    follower_forms: FollowerForms
    randomize_weapons: RandomizeWeapons
    starting_weapons: StartingWeapons
    legendary_weapons: LegendaryWeapons
    randomize_curses: RandomizeCurses
    starting_curses: StartingCurses
    divine_inspiration_mode: DivineInspirationMode
    divine_inspiration_checks: DivineInspirationChecks
    divine_inspiration_shuffle: DivineInspirationShuffle
    divine_inspiration_devotion_cap: DivineInspirationDevotionCap
    sermon_xp_cap: SermonXpCap
    fast_build: FastBuild
    building_checks: BuildingChecks
    broom_checks: BroomChecks
    trap_percentage: TrapPercentage
    death_link: DeathLink
    death_link_cooldown: DeathLinkCooldown
    death_link_faith_loss: DeathLinkFaithLoss
    death_link_amnesty: DeathLinkAmnesty
