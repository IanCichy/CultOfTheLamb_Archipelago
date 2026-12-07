using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// The game may only offer a family the multiworld has granted, and the first equip sends a check.
// There is no catch-up pass, since the game records ownership rather than equips; players re-equip
// every run, and GrantedNotInPool keeps a granted family offerable.
internal class EquipmentPoolService : IService
{
    // Variants sit above their own base (Axe 100, Axe_Legendary 107), so a value's family is the
    // largest base not above it. The game's PrimaryEquipmentType needs assets loaded
    // (DataManager.cs:2856) and can return null.
    private static readonly EquipmentType[] FamilyBases =
    {
        EquipmentType.Barrier,        // 1100
        EquipmentType.Teleport,       // 1000
        EquipmentType.MegaSlash,      // 900
        EquipmentType.Fireball,       // 800
        EquipmentType.ProjectileAOE,  // 700
        EquipmentType.EnemyBlast,     // 600
        EquipmentType.Tentacles,      // 500
        EquipmentType.Chain,          // 470
        // Cut content, listed so a Shield value doesn't fall through to Blunderbuss
        EquipmentType.Shield,         // 460
        EquipmentType.Blunderbuss,    // 450
        EquipmentType.Gauntlet,       // 400
        EquipmentType.Dagger,         // 300
        EquipmentType.Hammer,         // 200
        EquipmentType.Axe,            // 100
        EquipmentType.Sword,          // 0
    };

    // Woolhaven content, normally earned through the Blacksmith's Broken Hammer questline
    private static readonly Dictionary<EquipmentType, EquipmentType> Legendaries = new()
    {
        { EquipmentType.Sword, EquipmentType.Sword_Legendary },
        { EquipmentType.Axe, EquipmentType.Axe_Legendary },
        { EquipmentType.Hammer, EquipmentType.Hammer_Legendary },
        { EquipmentType.Dagger, EquipmentType.Dagger_Legendary },
        { EquipmentType.Gauntlet, EquipmentType.Gauntlet_Legendary },
        { EquipmentType.Blunderbuss, EquipmentType.Blunderbuss_Legendary },
        { EquipmentType.Chain, EquipmentType.Chain_Legendary },
    };

    // Our own stream, so our rolls don't advance the game's sequence
    private static readonly System.Random Rng = new();

    private readonly ArchipelagoSession session;

    private readonly bool weapons;

    // The server already resolves this to 0 without Woolhaven
    private readonly float legendaryChance;

    // The Legendary option works on its own, without randomize_weapons
    private readonly bool randomizing;

    private readonly Dictionary<string, EquipmentType> itemNameToFamily;

    private readonly Dictionary<EquipmentType, long> familyToCheckId;

    private readonly HashSet<EquipmentType> managed;

    private readonly HashSet<EquipmentType> granted = new();

    // Only stops a resend on every re-equip; CheckSender filters earlier sessions
    private readonly HashSet<EquipmentType> sent = new();

    // Unreachable in practice, but no answer at all is an IndexOutOfRangeException in
    // GetRandomWeaponInPool.
    private readonly EquipmentType fallback;

    private bool loggedWrongSide;

    private int lastAskFrame = -1;
    private int asksThisFrame;

    private int rotation;

    internal EquipmentPoolService(
        ArchipelagoSession session,
        bool weapons,
        Dictionary<string, EquipmentType> itemNameToFamily,
        Dictionary<EquipmentType, long> familyToCheckId,
        HashSet<EquipmentType> startingFamilies,
        bool randomizing = true,
        float legendaryChance = 0f)
    {
        this.session = session;
        this.weapons = weapons;
        this.randomizing = randomizing;
        this.legendaryChance = legendaryChance;
        this.itemNameToFamily = itemNameToFamily ?? new Dictionary<string, EquipmentType>();
        this.familyToCheckId = familyToCheckId ?? new Dictionary<EquipmentType, long>();

        managed = new HashSet<EquipmentType>(this.itemNameToFamily.Values);
        fallback = weapons ? EquipmentType.Sword : EquipmentType.Fireball;

        if (startingFamilies != null)
        {
            foreach (var family in startingFamilies)
            {
                granted.Add(family);
            }
        }
    }

    private string Noun => weapons ? "weapon" : "curse";

    public void Register()
    {
        if (weapons)
        {
            EquipmentPoolPatch.SubstituteWeapon = Substitute;
            EquipmentPoolPatch.WeaponEquipped = Equipped;
            EquipmentPoolPatch.WeaponOfferCount = DistinctOfferCount;
        }
        else
        {
            EquipmentPoolPatch.SubstituteCurse = Substitute;
            EquipmentPoolPatch.CurseEquipped = Equipped;
            EquipmentPoolPatch.CurseOfferCount = DistinctOfferCount;
        }

        Log.LogInfo($"[AP] {Noun} families active: {managed.Count} managed, "
            + $"{granted.Count} granted at start."
            + (legendaryChance > 0f ? $" Legendaries at {legendaryChance:P0}." : string.Empty));
    }

    public void Unregister()
    {
        // Reference writes, safe from the websocket thread. Nothing here wrote to save data.
        if (weapons)
        {
            EquipmentPoolPatch.SubstituteWeapon = null;
            EquipmentPoolPatch.WeaponEquipped = null;
            EquipmentPoolPatch.WeaponOfferCount = null;
        }
        else
        {
            EquipmentPoolPatch.SubstituteCurse = null;
            EquipmentPoolPatch.CurseEquipped = null;
            EquipmentPoolPatch.CurseOfferCount = null;
        }
    }

    // Idempotent, because the granted set is rebuilt from the item history on every connect
    internal bool TryApplyItem(string itemName)
    {
        if (itemName == null || !itemNameToFamily.TryGetValue(itemName, out var family))
        {
            return false;
        }

        if (granted.Add(family))
        {
            Log.LogInfo($"[AP] {Noun} '{itemName}' ({family}) unlocked.");
        }

        return true;
    }

    // Runs inside the game's own selection, so it must never throw and must always answer
    private EquipmentType Substitute(EquipmentType chosen)
    {
        // The game re-asks in the same frame when it rejects an answer, so Choose needs the
        // attempt number to give a different one.
        var frame = UnityEngine.Time.frameCount;
        if (frame == lastAskFrame)
        {
            asksThisFrame++;
        }
        else
        {
            lastAskFrame = frame;
            asksThisFrame = 0;
        }

        var answer = Choose(chosen, asksThisFrame);

        if (UsableHere(answer))
        {
            return answer;
        }

        if (!loggedWrongSide)
        {
            loggedWrongSide = true;
            Log.LogWarning($"[AP] {Noun} substitution produced {answer}, which has no "
                + $"{Noun} data. Using {fallback} instead. Logged once per session.");
        }

        return fallback;
    }

    private bool UsableHere(EquipmentType type)
    {
        try
        {
            return weapons
                ? EquipmentManager.GetWeaponData(type) != null
                : EquipmentManager.GetCurseData(type) != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private EquipmentType Choose(EquipmentType chosen, int attempt)
    {
        var family = FamilyOf(chosen);

        // First, so it applies to picks that would pass straight through. Only for a family the
        // player can already use.
        if (legendaryChance > 0f
            && (!randomizing || granted.Contains(family))
            && Legendaries.TryGetValue(family, out var legendary)
            && Rng.NextDouble() < legendaryChance)
        {
            return legendary;
        }

        // Keeps the variant, since affixes are the sermon system's to gate
        if (granted.Contains(family))
        {
            return chosen;
        }

        // Sword_Ratau, Teleport and Barrier, or anything when this pool isn't randomized
        if (!managed.Contains(family))
        {
            return chosen;
        }

        // A granted but unowned family keeps the game's first-pickup animation. First ask only,
        // since it always picks the same family and the podium's reroll loop would give up.
        var unowned = attempt == 0 ? FirstGrantedNotInPool() : EquipmentType.None;
        if (unowned != EquipmentType.None)
        {
            return unowned;
        }

        // Uncollected granted families join as their base type, since they aren't in the pool
        var candidates = GrantedInPool();
        candidates.AddRange(GrantedNotInPool());
        if (candidates.Count > 0)
        {
            if (attempt == 0)
            {
                rotation = Rng.Next(candidates.Count);
            }

            return candidates[(rotation + attempt) % candidates.Count];
        }

        return fallback;
    }

    private EquipmentType FirstGrantedNotInPool()
    {
        var pool = Pool();
        if (pool == null)
        {
            return EquipmentType.None;
        }

        foreach (var family in granted)
        {
            if (!pool.Contains(family))
            {
                return family;
            }
        }

        return EquipmentType.None;
    }

    // Skips a weapon the game can leave sitting in CursePool
    private List<EquipmentType> GrantedInPool()
    {
        var pool = Pool();
        if (pool == null)
        {
            return new List<EquipmentType>();
        }

        return pool.Where(entry => granted.Contains(FamilyOf(entry)) && UsableHere(entry))
            .ToList();
    }

    // In practice the Flail: vanilla only offers the Chain inside Woolhaven (GetRandomWeaponInPool
    // checks Dungeon1_5). Otherwise a granted Flail could only come from FirstGrantedNotInPool,
    // which never fires once everything is granted.
    private List<EquipmentType> GrantedNotInPool()
    {
        var pool = Pool();
        if (pool == null)
        {
            return new List<EquipmentType>();
        }

        return granted.Where(family => !pool.Contains(family)).ToList();
    }

    // Lets PodiumTypeBalancePatch know whether a room can hold two of this kind
    internal int DistinctOfferCount()
    {
        if (!randomizing || managed.Count == 0 || Pool() == null)
        {
            return int.MaxValue;
        }

        var distinct = new HashSet<EquipmentType>(GrantedInPool());

        foreach (var family in GrantedNotInPool())
        {
            distinct.Add(family);
        }

        // Choose still answers with the fallback when nothing is granted
        return Math.Max(1, distinct.Count);
    }

    // Read fresh because DataManager.Instance changes when a different save is loaded
    private List<EquipmentType> Pool()
    {
        var data = DataManager.Instance;
        if (data == null)
        {
            return null;
        }

        return weapons ? data.WeaponPool : data.CursePool;
    }

    private void Equipped(EquipmentType equipped)
    {
        var family = FamilyOf(equipped);

        // Check id first, since starting families and None have no location, and adding them to
        // `sent` would inflate DescribeState's count.
        if (!familyToCheckId.TryGetValue(family, out var checkId))
        {
            return;
        }

        if (!sent.Add(family))
        {
            return;
        }

        Log.LogInfo($"[AP] Equipped {equipped} ({family}) - sending check {checkId}.");
        CheckSender.Send(session, checkId);
    }

    internal static EquipmentType FamilyOf(EquipmentType type)
    {
        // None (9999) and Invalid (99999) sit above every band
        if (type == EquipmentType.None || type == EquipmentType.Invalid
            || type == EquipmentType.TENTACLE_TAROT_REF)
        {
            return EquipmentType.None;
        }

        foreach (var family in FamilyBases)
        {
            if (type >= family)
            {
                return family;
            }
        }

        return EquipmentType.None;
    }

    // From "weaponItems" and "curseItems"
    internal static Dictionary<string, EquipmentType> ParseFamilies(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new Dictionary<string, EquipmentType>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            if (TryParse(entry.Value?.ToString(), entry.Key, out var family))
            {
                result[entry.Key] = family;
            }
        }

        return result;
    }

    // From "weaponLocations"/"curseLocations"
    internal static Dictionary<EquipmentType, long> ParseLocations(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new Dictionary<EquipmentType, long>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            if (!TryParse(entry.Key, entry.Key, out var family))
            {
                continue;
            }

            // Runs during connect, so a throw would cost the whole session
            try
            {
                result[family] = entry.Value.ToObject<long>();
            }
            catch (Exception e)
            {
                Log.LogWarning("[AP] Slot data has a non-numeric location id for "
                    + $"'{entry.Key}': {e.Message} - skipping it.");
            }
        }

        return result;
    }

    // From "startingWeapons"/"startingCurses"
    internal static HashSet<EquipmentType> ParseStarting(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new HashSet<EquipmentType>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JArray names)
        {
            return result;
        }

        foreach (var name in names)
        {
            if (TryParse(name?.ToString(), name?.ToString(), out var family))
            {
                result.Add(family);
            }
        }

        return result;
    }

    private static bool TryParse(string internalName, string context, out EquipmentType family)
    {
        return SlotData.TryParseEnum(internalName, context, out family);
    }

    internal IReadOnlyCollection<EquipmentType> Managed => managed;

    internal bool IsGranted(EquipmentType family) => granted.Contains(family);

    internal string DescribeState()
    {
        var pool = Pool();
        var poolText = pool == null ? "<no save loaded>" : string.Join(", ", pool);

        return $"{Noun}s: {managed.Count} managed, {granted.Count} granted "
            + $"({string.Join(", ", granted)}), {sent.Count} check(s) sent this session, "
            + $"legendary chance {legendaryChance:P0}."
            + $"\n  Game's own pool ({pool?.Count ?? 0}): {poolText}";
    }
}
