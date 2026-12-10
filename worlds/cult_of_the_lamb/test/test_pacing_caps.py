"""The three pacing settings: Devotion per ability point, sermon XP per Temple upgrade, and
Fast Build.

Each is a client-side clamp, sent whether or not its block is randomized.
"""

from test.bases import WorldTestBase


class CapTestBase(WorldTestBase):
    game = "Cult of the Lamb"

    def caps(self):
        data = self.world.fill_slot_data()
        return (
            data["divineInspirationDevotionCap"],
            data["sermonXpCap"],
            data["buildTimeCap"],
        )


class TestDefaults(CapTestBase):
    options = {}

    def test_defaults(self):
        devotion, sermon, build = self.caps()
        self.assertEqual(devotion, 70)
        self.assertEqual(sermon, 20)   # tenths, so 2.0 XP, the unit the game's bar counts in
        self.assertEqual(build, 30)    # Fast Build on: six hammer swings, the same as a Bed


class TestAllOff(CapTestBase):
    """0 leaves the game's own economy alone. Fast Build off also sends 0."""
    options = {
        "divine_inspiration_devotion_cap": 0,
        "sermon_xp_cap": 0,
        "fast_build": False,
    }

    def test_zero_passes_through(self):
        self.assertEqual(self.caps(), (0, 0, 0))


class TestCapsApplyWithBlocksDisabled(CapTestBase):
    """Turning a block's randomization off doesn't disable its cap."""
    options = {
        "randomize_sermon_upgrades": False,
        "divine_inspiration_mode": "off",
        "building_checks": False,
        "sermon_xp_cap": 25,
        "divine_inspiration_devotion_cap": 55,
        "fast_build": True,
    }

    def test_caps_still_sent(self):
        self.assertEqual(self.caps(), (55, 25, 30))

    def test_the_blocks_really_are_off(self):
        names = {location.name for location in self.multiworld.get_locations(1)}
        self.assertFalse([n for n in names if n.startswith("Sermon Upgrade ")])
        self.assertFalse([n for n in names if n.startswith("Divine Inspiration ")])
        self.assertFalse([n for n in names if n.startswith("Build - ")])


class TestExtremes(CapTestBase):
    """The maximum of each range generates."""
    options = {
        "divine_inspiration_devotion_cap": 465,
        "sermon_xp_cap": 100,
        "fast_build": True,
    }

    def test_maximums(self):
        self.assertEqual(self.caps(), (465, 100, 30))
