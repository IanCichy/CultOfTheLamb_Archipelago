using System;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.CultOfTheLamb.Patches;
using Lamb.UI;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Services;

// Shares deaths with the rest of the multiworld. A received death never kills a permadeath save,
// because the game would delete the file (UIDeathScreenOverlayController.cs:51, :404). Those saves
// still send.
internal class DeathLinkService : IService
{
    // Matches worlds/cult_of_the_lamb/options.py DeathLink.
    internal const int ModeOff = 0;
    internal const int ModeClassic = 1;

    // The game's own penalty for dying in a dungeon, which the configured loss scales against
    private const float VanillaDeathFaithLoss = 10f;

    private readonly ArchipelagoSession session;
    private readonly int mode;
    private readonly int cooldownSeconds;
    private readonly int faithLoss;
    private readonly int amnesty;
    private readonly string slotName;

    // Deaths forgiven since the last one was sent. Kept in this slot's data storage on the server,
    // so it carries across sessions and machines without writing to the save.
    private const string AmnestyKey = "cotl_death_link_amnesty";
    private int deathsForgiven;
    private bool amnestyLoaded;
    private bool sentBeforeAmnestyLoaded;

    private Archipelago.MultiClient.Net.BounceFeatures.DeathLink.DeathLinkService link;

    // Health.Kill only queues the damage, so the death screen arrives long after Kill() returns.
    // Hence a window rather than a flag released on the way out.
    private float suppressSendUntil = float.NegativeInfinity;
    private const float SuppressSendWindow = 5f;

    // Unity time of the last accepted death, for the cooldown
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

    // Counts this death against the amnesty. True means it is forgiven and not sent; the death
    // that runs past the amnesty is sent and starts the count over.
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

    // The stored count arrives after Register, so deaths counted before then are added to it.
    // A death sent before it arrives already reset the count, and the stored value is ignored.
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

        // A death forgiven before the read arrived saved only its own count, so the server is
        // behind until the total is written back.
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
    // Feeds in a death as if the multiworld sent it, through the real Accept path.
    internal void SimulateReceivedDeath()
    {
        Accept("a debug key", "testing Death Link");
    }
#endif

    // Retries a death that arrived while the player couldn't be killed.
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

    // The game quietly ignores damage in several situations, and the usual kill call does not say
    // whether it worked. This is the same call with the answer, so we never take someone's Faith
    // for a death that did not actually happen.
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

    // Moments the player will be out of shortly, so the death is worth holding rather than
    // wasting. This is not every case the game refuses; the answer from the kill catches the rest,
    // including the dodge tutorial, which pops a prompt on screen every time it is asked.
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

    // The game's own route, so the thought, notification and clamping behave as for a real death.
    // No-ops when faith is hidden or the cult is empty (CultFaithManager.cs:283).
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
