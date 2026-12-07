using System;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.CultOfTheLamb.Patches;
using Lamb.UI;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Services;

// A received death never kills a permadeath save, because the game would delete the file
// (UIDeathScreenOverlayController.cs:51, :404). Those saves still send.
internal class DeathLinkService : IService
{
    // Matches worlds/cult_of_the_lamb/options.py DeathLink.
    internal const int ModeOff = 0;
    internal const int ModeClassic = 1;

    // The game's dungeon death penalty, which the configured loss scales against.
    private const float VanillaDeathFaithLoss = 10f;

    private readonly ArchipelagoSession session;
    private readonly int mode;
    private readonly int cooldownSeconds;
    private readonly int faithLoss;
    private readonly int amnesty;
    private readonly string slotName;

    // Kept in server data storage, so it carries across sessions and machines without the save.
    private const string AmnestyKey = "cotl_death_link_amnesty";
    private int deathsForgiven;
    private bool amnestyLoaded;
    private bool sentBeforeAmnestyLoaded;

    private Archipelago.MultiClient.Net.BounceFeatures.DeathLink.DeathLinkService link;

    // A window rather than a flag, because Health.Kill only queues the damage and the death screen
    // arrives long after Kill() returns.
    private float suppressSendUntil = float.NegativeInfinity;
    private const float SuppressSendWindow = 5f;

    private float lastAcceptedAt = float.NegativeInfinity;

    // A death that arrived while the player could not be killed, waiting for a moment they can
    private bool deathPending;
    private string pendingWho;
    private bool loggedDeferral;

    internal DeathLinkService(
        ArchipelagoSession session, int mode, int cooldownSeconds, int faithLoss, int amnesty,
        string slotName)
    {
        this.session = session;
        this.mode = mode;
        this.cooldownSeconds = cooldownSeconds;
        this.faithLoss = faithLoss;
        this.amnesty = amnesty;
        this.slotName = slotName;
    }

    public void Register()
    {
        if (mode == ModeOff)
        {
            return;
        }

        link = session.CreateDeathLinkService();
        link.EnableDeathLink();
        link.OnDeathLinkReceived += HandleReceived;
        DeathScreenPatch.OnPlayerKilled += HandleLocalDeath;

        var line = $"[AP] DeathLink active: mode {ModeName}";
        if (mode == ModeClassic)
        {
            line += $", {cooldownSeconds}s cooldown, {faithLoss} Faith per death";
        }
        if (amnesty > 0)
        {
            line += $", every {amnesty + 1} death(s) sent";
        }
        Log.LogInfo(line + ".");

        LoadAmnestyCount();
    }

    public void Unregister()
    {
        DeathScreenPatch.OnPlayerKilled -= HandleLocalDeath;

        if (link != null)
        {
            link.OnDeathLinkReceived -= HandleReceived;
        }

        ClearPending();
    }

    private string ModeName => mode == ModeClassic ? "classic" : "off";

    private void HandleLocalDeath()
    {
        if (Time.time < suppressSendUntil)
        {
            suppressSendUntil = float.NegativeInfinity;
            Log.LogInfo("[AP] DeathLink: this death came from the multiworld, not sending it back.");
            return;
        }

        if (ForgiveThisDeath())
        {
            return;
        }

        link?.SendDeathLink(new DeathLink(slotName, $"{slotName} died in a crusade."));
        Log.LogInfo("[AP] DeathLink: sent a death to the multiworld.");
    }

    // True means forgiven and not sent. The death past the amnesty is sent and restarts the count.
    private bool ForgiveThisDeath()
    {
        if (amnesty <= 0)
        {
            return false;
        }

        if (deathsForgiven < amnesty)
        {
            deathsForgiven++;
            SaveAmnestyCount();
            Log.LogInfo($"[AP] DeathLink: death forgiven by amnesty ({deathsForgiven} of {amnesty}), not sent.");
            ApNotification.Show(
                $"{ApColors.Tint("Death Link amnesty", ApColors.InfoHex)}: {deathsForgiven} of {amnesty} deaths forgiven",
                NotificationBase.Flair.Positive,
                ApColors.Info);
            return true;
        }

        deathsForgiven = 0;
        if (!amnestyLoaded)
        {
            sentBeforeAmnestyLoaded = true;
        }

        SaveAmnestyCount();
        return false;
    }

    // The stored count arrives after Register, so earlier deaths are added to it, unless a sent
    // death already reset the count.
    private void LoadAmnestyCount()
    {
        if (amnesty <= 0)
        {
            return;
        }

        try
        {
            session.DataStorage[Scope.Slot, AmnestyKey].GetAsync<int?>().ContinueWith(task =>
            {
                if (task.Status != TaskStatus.RanToCompletion)
                {
                    MainThreadQueue.Enqueue(() => Log.LogWarning("[AP] DeathLink: couldn't read the amnesty count from the server, so it starts from 0 this session."));
                    return;
                }

                var stored = task.Result ?? 0;
                MainThreadQueue.Enqueue(() => ApplyLoadedAmnestyCount(stored));
            });
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] DeathLink: couldn't read the amnesty count from the server, so it starts from 0 this session: {e.Message}");
        }
    }

    private void ApplyLoadedAmnestyCount(int stored)
    {
        amnestyLoaded = true;
        if (sentBeforeAmnestyLoaded)
        {
            return;
        }

        deathsForgiven = Math.Min(deathsForgiven + Math.Max(stored, 0), amnesty);
        Log.LogInfo($"[AP] DeathLink: {deathsForgiven} of {amnesty} deaths already forgiven on this slot.");

        // A death forgiven before the read arrived saved only its own count, so write the total back
        if (deathsForgiven != stored)
        {
            SaveAmnestyCount();
        }
    }

    private void SaveAmnestyCount()
    {
        try
        {
            session.DataStorage[Scope.Slot, AmnestyKey] = deathsForgiven;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] DeathLink: couldn't save the amnesty count to the server: {e.Message}");
        }
    }

    // Websocket thread, so nothing here may touch Unity.
    private void HandleReceived(DeathLink death)
    {
        var who = string.IsNullOrEmpty(death.Source) ? "Someone" : death.Source;
        MainThreadQueue.Enqueue(() => Accept(who, death.Cause));
    }

    private void Accept(string who, string cause)
    {
        if (DataManager.Instance != null && DataManager.Instance.PermadeDeathActive)
        {
            Log.LogInfo($"[AP] DeathLink from {who} refused: this is a permadeath save, and the "
                + "game deletes those on death.");
            ApNotification.Show(
                $"Archipelago: {who} died. Permadeath saves are never killed by Death Link.",
                NotificationBase.Flair.Negative,
                ApColors.Trap);
            return;
        }

        if (cooldownSeconds > 0 && Time.time - lastAcceptedAt < cooldownSeconds)
        {
            Log.LogInfo($"[AP] DeathLink from {who} dropped: still inside the "
                + $"{cooldownSeconds}s cooldown.");
            return;
        }

        lastAcceptedAt = Time.time;
        Log.LogInfo($"[AP] DeathLink received from {who}"
            + (string.IsNullOrEmpty(cause) ? "." : $": {cause}"));

        deathPending = true;
        pendingWho = who;
        TryApplyPendingDeath();
    }

#if AP_DEBUG_KEYS
    internal void SimulateReceivedDeath()
    {
        Accept("a debug key", "testing Death Link");
    }
#endif

    internal void Tick()
    {
        if (deathPending)
        {
            TryApplyPendingDeath();
        }
    }

    private void TryApplyPendingDeath()
    {
        var player = PlayerFarming.Instance;
        if (player == null || player.health == null || !player.health.enabled)
        {
            return;
        }

        // Already dying: OnDie sets both, and a second kill stacks death screens
        if (player.health.invincible || player.health.untouchable)
        {
            ClearPending();
            return;
        }

        if (!CanDieNow(player))
        {
            if (!loggedDeferral)
            {
                loggedDeferral = true;
                Log.LogInfo("[AP] DeathLink held: the player cannot be killed right now. It lands "
                    + "once they are back in control.");
            }

            return;
        }

        var who = pendingWho;
        ClearPending();
        suppressSendUntil = Time.time + SuppressSendWindow;
        try
        {
            if (!Kill(player.health))
            {
                suppressSendUntil = float.NegativeInfinity;
                Log.LogInfo("[AP] DeathLink dropped: the game refused the kill, so no Faith was "
                    + "taken.");
                return;
            }

            ApplyFaithLoss();

            if (who != null)
            {
                ApNotification.Show(
                    $"Archipelago: {who} died, and so did you.",
                    NotificationBase.Flair.Negative,
                    ApColors.Trap);
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] DeathLink could not apply a death: {e.Message}");
        }
        finally
        {
            // suppressSendUntil deliberately left running: the death screen has not fired yet
        }
    }

    // The usual kill call doesn't say whether the game ignored it. This one does, so Faith is never
    // taken for a death that didn't happen.
    private static bool Kill(Health health) =>
        health.DealDamage(
            health.CurrentHP, health.gameObject, health.transform.position,
            false, Health.AttackTypes.Melee, false, (Health.AttackFlags)0);

    private void ClearPending()
    {
        deathPending = false;
        pendingWho = null;
        loggedDeferral = false;
    }

    // Moments the player will be out of shortly, so the death is held. The kill's answer catches
    // the other refusals, including the dodge tutorial, which prompts every time it is asked.
    private static bool CanDieNow(PlayerFarming player)
    {
        var ui = MonoSingleton<UIManager>.Instance;
        if (ui != null && ui.CurrentMenu != null)
        {
            return false;
        }

        if (player.GoToAndStopping)
        {
            return false;
        }

        var state = player.state;
        return state == null
            || (state.CURRENT_STATE != StateMachine.State.InActive
                && state.CURRENT_STATE != StateMachine.State.CustomAnimation
                && state.CURRENT_STATE != StateMachine.State.Dodging
                && state.CURRENT_STATE != StateMachine.State.Dead
                && state.CURRENT_STATE != StateMachine.State.GameOver);
    }

    // The game's own route, so it behaves as a real death. No-ops when faith is hidden or the cult
    // is empty (CultFaithManager.cs:283).
    private void ApplyFaithLoss()
    {
        if (faithLoss <= 0)
        {
            return;
        }

        CultFaithManager.AddThought(
            Thought.Cult_DiedInDungeon, -1, faithLoss / VanillaDeathFaithLoss);
    }
}
