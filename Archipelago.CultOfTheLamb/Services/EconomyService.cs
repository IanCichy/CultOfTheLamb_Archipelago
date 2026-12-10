using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;

namespace Archipelago.CultOfTheLamb.Services;

// Sets the seed's pacing caps: Devotion per ability point, sermon XP per Temple upgrade, and build progress.
// Each one is a public static on its patch, read by a postfix that clamps the game's value.
// They apply even with the matching randomization off.
internal class EconomyService : IService
{
    private readonly int devotionCap;
    private readonly int sermonXpCapTenths;
    private readonly int buildTimeCap;

    internal EconomyService(int devotionCap, int sermonXpCapTenths, int buildTimeCap)
    {
        this.devotionCap = devotionCap;
        this.sermonXpCapTenths = sermonXpCapTenths;
        this.buildTimeCap = buildTimeCap;
    }

    public void Register()
    {
        DivineInspirationPatch.DevotionCap = devotionCap;
        SermonUpgradePatch.XpCapTenths = sermonXpCapTenths;
        StructureBuildPatch.BuildTimeCap = buildTimeCap;

        var applied = new List<string>();
        if (devotionCap > 0)
        {
            applied.Add($"Devotion {devotionCap}");
        }

        if (sermonXpCapTenths > 0)
        {
            applied.Add($"sermon XP {sermonXpCapTenths}");
        }

        if (buildTimeCap > 0)
        {
            applied.Add($"build progress {buildTimeCap}");
        }

        Log.LogInfo(applied.Count == 0
            ? "[AP] No pacing caps this seed - the game's own curves apply."
            : $"[AP] Pacing caps: {string.Join(", ", applied)}.");
    }

    public void Unregister()
    {
        DivineInspirationPatch.DevotionCap = 0;
        SermonUpgradePatch.XpCapTenths = 0;
        StructureBuildPatch.BuildTimeCap = 0;
    }
}
