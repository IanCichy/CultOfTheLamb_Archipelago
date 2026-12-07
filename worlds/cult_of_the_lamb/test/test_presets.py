"""Every option preset has to generate, since a broken one only shows up when someone picks it."""

from .. import CultOfTheLambWeb
from . import CultOfTheLambTestBase

PRESETS = CultOfTheLambWeb.options_presets


class _PresetBase(CultOfTheLambTestBase):
    preset = ""

    def setUp(self):
        if not self.preset:
            self.skipTest("base class")
        super().setUp()

    def test_preset_names_real_options(self):
        option_names = set(self.multiworld.worlds[1].options_dataclass.type_hints)
        unknown = set(PRESETS[self.preset]) - option_names
        self.assertFalse(unknown, f"{self.preset} names options that don't exist: {unknown}")

    def test_preset_is_applied(self):
        world = self.multiworld.worlds[1]
        for name, value in PRESETS[self.preset].items():
            option = getattr(world.options, name)
            self.assertEqual(option.value, type(option).from_any(value).value, f"{self.preset}: {name}")


class TestFirstSeedPreset(_PresetBase):
    preset = "First Seed"
    options = PRESETS["First Seed"]


class TestShortSessionPreset(_PresetBase):
    preset = "Short Session"
    options = PRESETS["Short Session"]


class TestLongHaulPreset(_PresetBase):
    preset = "Long Haul"
    options = PRESETS["Long Haul"]


class TestChaosPreset(_PresetBase):
    preset = "Chaos"
    options = PRESETS["Chaos"]
