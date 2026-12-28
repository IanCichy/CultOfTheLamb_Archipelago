# Changelog

## 0.10.2

### Changed

- Tarot cards have been reworked!

  You start with a random hand of cards (`tarot_hand_size`, 10 default), and free cards you
  didn't get now become items.

  `tarot_starting_hand` options are:
  - `random_free` from the 15 free cards (default)
  - `random_any` from any card
  - `vanilla` for the game's 15 free cards as before

- `starting_tarot_cards` and `starting_tarot_pool` options have been removed. Use
  `tarot_starting_hand` and `tarot_hand_size` instead (or just grab a fresh yaml).
- Cards you start with keep their check. (ex: get a knucklebones card free on generation, beating
  that opponent still holds an item to send)
- Each hub has a new check for finding it ("Spore Grotto - Discovered"). Checks inside a hub (its
  tarot shop, its Snail Shrine, Neptune's Curse from the fisherman, etc.) stay out of logic until
  you've found it, so trackers no longer show them too early.
- Tarot cards earned while disconnected now send their check when you reconnect.
- Follower quests are no longer trimmed by default (`vanilla_follower_quests: unchanged`), this
  was causing more issues than it fixed.

### Fixed

- When follower quests were trimmed the grass and poop meals would never be learned.
  Both recipes are now given for free in that case.
- Tarot cards: Ambrosia, The Hearts III, The Collector and The Intangible now work correctly.

  - The shops will sell the card, even if you already own it, and stop selling it once it's been
    bought.
  - They are also sold whenever you find their room, since the default game waits for Bishop
    deaths that may be out of sequence.

## 0.10.1

### Added

- New goal `early_narinder`: defeat `required_count` of the four Bishops and the Gateway
  opens, then beat Narinder to win.
- `death_link_amnesty`: forgives x deaths before one is sent. Deaths from other players always arrive.
- `narinder_ritual_followers`: how many Followers the portal before Narinder needs to open.
  Defaults to 10. (Half of the vanilla game)

### Changed

- Update the presets since I haven't touched them in a while.
- Updated Divine Inspiration Shuffle notes.

### Fixed

- Preaching while disconnected could open the sermon upgrade tree with nothing left to pick and
  no way out of that menu. The back button now closes it, and the sermon check still sends
  when you reconnect.

## 0.10.0

### Before you update

- Update the mod and AP world together. Seeds generated on 0.10.0 need the 0.10.0 mod.
- Seeds already in progress will still work on the new mod.
- Two defaults changed, so a default YAML generates differently than before:
  `region_access_items` is now `named`, and `divine_inspiration_mode` is now `checks_and_techs`.

### Added

- Each locked region can have its own item ("Bishop's Domain - Anura") which allows regions to open in
  whatever order their items arrive. This is the new `region_access_items: named`, and the
  default. `progressive` keeps the single Progressive Bishop's Domain.
- `follower_forms` and `decorations` options:
  - `unlock_all` hands over every 'free' form or decoration at connect.
  - Paid packs and the pre-order form are never given out.
  - `checks` turns each region's forms and decorations into numbered checks ("Darkwood -
    Follower Form 3"), with other cosmetics as their items.
  - `checks_plus_free` does both: the region checks as above, and every other free form or
    decoration unlocked at connect.
- With the `checks` options, Webber, Shrew, Squirrel, Starfish, Crab and Axolotl are
  checks of their own.
- Four new filler bundles with one per region: Darkwood (Camellia, Grass), Anura (Menticide
  Mushroom, Pumpkin), Anchordeep (Crystal Shard, Salmon) and Silk Cradle (Spider Silk,
  Beetroot).
- Notifications are colored by what they carry: progression, useful, filler and trap items,
  checks you send, and info messages each have their own color.
- A received bundle's popup now lists what was in it ("+25 Logs, +25 Stone").
- The Archipelago panel works with a controller.

### Changed

- `divine_inspiration_mode` now defaults to `checks_and_techs` (was `checks_and_points`).
- Divine Inspiration Shuffle always places Sleeping Bags, Body Pit, Farm Plot, the Farmer
  Station, Lumberyard and Stone Mine in tier 1 or 2, and keeps upgrade families in order (Crypt
  II never before Crypt I). A shuffled tree will be laid out differently after updating, even on a
  seed already in progress. Nothing you've bought is lost however.
- Building checks also need the region that supplies their materials (for example Silk Cradle
  for Spider Silk). In the tech modes, buildings made from refined materials also need the
  Refinery tech.
- Woolhaven tarot card checks are excluded, so they only ever hold filler or traps, and the
  Woolhaven tarot card items are filler.
- A sealed region door names the item that opens it.
- Most existing bundles have been rebalanced. Ex: The Ritual Bundle trades a little gold
  for more bones (50, up from 40).

### Fixed

- Divine Inspiration checks could stop for good once you owned every upgrade you could see,
  with the rest hidden behind sin, the Tailor or the Disciples. A point you couldn't spend made
  the Shrine pay gold instead of Devotion. The meter now keeps
  filling until every check is sent.
- A Divine Inspiration Point arriving early in the tutorial no longer stops the Shrine from giving
  Devotion, which the tutorial asks you to collect.
- Woolhaven's first statue could trap you in the Divine Inspiration tree until you bought the
  Rotburn Furnace with a point Archipelago never gave. The furnace is now free to unblock this. Likely reworked later.
- Divine Inspiration Shuffle could hide an upgrade (Farm Plot, for example) in a slot that only
  appears once Tailor, sin or Disciples unlock. Those slots now keep their own upgrades.
- The tutorial's ritual door lock now checks whether you can afford the ritual.
- Dying somewhere the death screen's room doesn't exist and being sent home no longer leaves
  the world map unable to travel.
- Starting a new game in a save slot clears that slot's old Archipelago records.
- Duplicate region items (from start inventory etc..) no longer count as extra regions in
  logic.

## 0.9.7

### Fixed

- Saves that never performed a ritual during the tutorial could stay stuck on day 1 forever.

## 0.9.6

### Fixed

- The day/night cycle should no longer freeze when a tutorial step is skipped
- Woolhaven tarot cards should no longer hold items out of logic. They now need all four
  Bishops, and are left out of seeds whose goal doesn't go that far.
- Sermon checks could stop for good if the last sermon upgrade arrived before you'd preached them
  all. The sermon meter now keeps filling while sermon checks remain.
- Building checks need the tech that unlocks the building correctly now in the universal tracker.
- `region_access_order: all_unlocked` now correctly opens every region.
- Broom Level 10 is gone. Turns out there are only 9.
- Snail Shrines now need Anura, in the universal tracker.
- The Archipelago panel no longer freezes if it fails to draw. Escape or the pause button should
  always close it.
- An item arriving just as you connect can no longer be given twice by accident.
- Death Link no longer stays attached after you disconnect.
- `death_link: true` and `death_link: false` no longer fail generation.

### Added

- Loading a save that has never used AP asks first. Connecting a save that was played on
  a different seed or slot stops and asks before anything is given to it.
- Quitting to the main menu now disconnects automatically, so a server cant follow you into another save.
  It also stops a reconnect that was still retrying.
- The example YAML now lists the Death Link options.
- Achievements are now a toggle so you can disable them. Since some of this mod will literally give you hard to earn
  achievements for free.

## 0.9.5

### Fixed

- A bunch of fixes around the default (non Quick Start) flow. Specifically when you do not start with the Darkwood
  region and what that means for getting tutorial-related items that only spawn in that region.
- Devotion keeps filling the meter once the Divine Inspiration tree is complete if you still have checks to send.
- Updates to Bishop Domain Doors to read AP unlock conditions.

## 0.9.4

### Fixed

- Receiving a Ritual Bundle early in the tutorial no longer locks you in your base with
  "Perform any Ritual" before you have a ritual to perform. Saves already stuck this way open
  up the next time they load.

## 0.9.3

### Fixed

- A received death that the game refuses, in god mode or mid-dodge, no longer costs your cult
  Faith or claims you died.
- A received death that arrives while a menu is open now waits for you to close it, instead of
  being dropped.

## 0.9.2

### Added

- Death Link, off by default. `death_link_cooldown` sets how long to ignore further deaths after
  one lands, and `death_link_faith_loss` what one costs your cult in Faith.
- Permadeath saves are never killed by a received death. They still send their own.

## 0.9.1

### Fixed

- Beating Narinder now reports the goal.
- Max health no longer climbs past the game's ceiling when a batch of items arrives on connect.
- Universal Tracker shows the right starting region.
- The sermon XP cap is logged as the number you set, not the game's internal value.
- Deleting a save no longer leaves its Archipelago badge on the empty slot, or stops the save
  menu refreshing.
- Seeds no longer fail to generate when two Cult of the Lamb players share an item link.
- A save started without Quick Start no longer stalls. The tutorial's Divine Inspiration point is
  left alone until it finishes, and the free upgrades wait until then.
- Gusion and Eligos no longer send each other's checks in Anura. Existing seeds keep the old
  names, so regenerate to pick this up.

## 0.9.0: First public beta

The first public release, so this covers everything the mod does. Later releases will list what
changed.

### Part of the multiworld

- **Region access.** One region is free at seed start, and the other three each unlock through
  a Progressive Bishop's Domain item. Pick vanilla order, randomized, randomized with a safe
  start, or everything open.
- **Weapons and curses.** You're only offered the families you've been sent, and equipping a family
  for the first time sends a check.
- **Sermon upgrades.** Filling the sermon bar sends a check, and the upgrades arrive as items.
- **Tarot cards.** Unlocking one sends a check, and the cards arrive as items. Shop cards are
  checked at the shop slot instead, and the 15 the game starts you with are left alone.
- **Divine Inspiration.** Several modes, from checks only up to the multiworld handing out the
  upgrades, with an optional shuffle of which tier each upgrade sits in.
- **More checks.** Bishops, minibosses and Witnesses are always checks. Follower milestones, Snail
  Shrine offerings, tarot shop slots, buildings and sweeping can each be turned on or off.
- **Goals.** Beat a number of Bishops, a number of Witnesses, or Narinder.
- **Filler**, and one trap so far, with `trap_percentage` to control how often it shows up.
- **Woolhaven DLC** content behind `include_woolhaven`, including optional Legendary weapon offers.

### Pacing

- Optional caps on how much Devotion a Divine Inspiration point costs and how much XP a sermon
  upgrade costs, plus a Fast Build toggle that caps build progress at six hammer swings.
- Most of the game's follower quests can be taken out of rotation, so errands don't crowd out
  the crusades.
- Choose how many weapons and curses you start with, and how many tarot cards if you set
  `starting_tarot_pool` to `any`.

### In game

- **Connect from the pause menu.** Click Archipelago and fill in your server, slot and
  password. The main menu has the same panel so you can type your details in early, but
  connecting itself needs a save loaded.
- **An AP icon in the corner** shows whether you're connected.
- **AP saves are marked** on the save select screen once they've received an Archipelago item.
- **A popup for every check you send**, naming the item and who it's for. A batch sent after
  a reconnect shows a single count instead.
- **Shop slots that are checks** show the AP logo and the item they hold.
- **An Archipelago checklist in the quest log** with your goal, region access and progress on each
  active check type.
- **The sermon upgrade tree** can be viewed from the Temple altar, since randomizing sermons
  removes the game's own way to see it.
- **Displays in the base** for your weapon and curse families and your tarot collection.
- **Press F9** to write the mod's state to the log for bug reports. A popup confirms it worked.

### Connection

- Reconnects by itself if the connection drops, and keeps trying until the server is back.
- Progress made while disconnected is sent when you reconnect, for bosses, sermons, followers,
  buildings, sweeping, Snail Shrines and Divine Inspiration. Tarot cards are the exception:
  with `randomize_tarot_cards` on, a card unlocked while disconnected sends no check and is
  taken back on reconnect, so earn cards while connected.
- Warns in the log if the mod and apworld versions don't match.
