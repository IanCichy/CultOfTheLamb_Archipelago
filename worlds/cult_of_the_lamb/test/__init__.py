from test.bases import WorldTestBase


class CultOfTheLambTestBase(WorldTestBase):
    """Shared base for this world's tests, with location_names and item_names.

    New tests should use this. Most older files still subclass WorldTestBase directly.
    """
    game = "Cult of the Lamb"

    @property
    def location_names(self):
        return {location.name for location in self.multiworld.get_locations(1)}

    @property
    def item_names(self):
        return [item.name for item in self.multiworld.itempool]
