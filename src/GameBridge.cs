using System;
using System.IO;
using MissionEditorBattleData;
using Photon.Pun;
using UnityEngine;

namespace ER2MissionCheckpoints;

// ER2 2.1.2 integration. All callbacks run on Unity's main thread.
internal static partial class GameBridge
{
    private const double TimeoutSeconds = 120;
    private static BattleRun run;
    private static PendingReload? pending;
    private static readonly RetryMenu retryMenu = new();
    // Losing the ability to retry must not turn a practice run into a
    // campaign result. Keep this guard until a new battle or menu exit.
    private static (IntPtr Match, int Instance)? practice;

    internal static void Reset()
    {
        practice = null;
        CancelRun();
    }

    // A momentary scene or networking change can cancel the controls while
    // the original battle still exists. Keep its instance-bound practice guard.
    internal static void CancelRun()
    {
        StopObservation("battle changed or cancelled");
        pending?.RestartReport?.Status("Cancelled before a matching scene loaded.");
        run?.RestartReport?.Status("Cancelled before the authored opening phase was confirmed.");
        pending = null;
        run = null;
        tanks.Reset();
        retryMenu.Clear();
    }

    internal static void Fail(string where, Exception ex)
    {
        CancelRun();
        Plugin.Warn($"Checkpoint cancelled at {where}. {ex}");
    }

    private static bool Offline(MatchData match) =>
        match != null && !match.isMultiplayer && !(PhotonNetwork.InRoom && !PhotonNetwork.OfflineMode)
        && match.editorAction == MatchData.EditorAction.None;

    private static bool SupportedSlot(MatchData match) =>
        Offline(match) && match.currentBattleId >= 0 && match.currentBattleId < match.battles?.Count &&
        (match.playType == MatchData.MissionsPlayType.FullCampaign ||
         (match.playType == MatchData.MissionsPlayType.Single && match.battles.Count == 1)) &&
        match.CurrentBattle?.battle_reference != null;

    private static bool SameBattle(BattleManager battle, MatchData match) =>
        run != null && battle && !battle.isPreview && run.Instance == battle.GetInstanceID() &&
        SupportedSlot(match) && match.Pointer == run.Mission.Match &&
        (match.playType == MatchData.MissionsPlayType.FullCampaign) == run.Mission.Campaign &&
        match.currentBattleId == run.Mission.SlotIndex && match.CurrentBattle.Pointer == run.Mission.Slot &&
        battle.battleData?.gameMode == run.Mission.Mode && (battle.battleData.battle_id ?? "") == run.Mission.BattleId &&
        battle.phases?.Length == run.Mission.Count;

    // Only use installed game missions with a matching vanilla slot. Lua
    // support is handled by CampaignScripts, independent of folder presence.
    private static bool Shipped(string file) =>
        !string.IsNullOrWhiteSpace(file) && file == Path.GetFileName(file) && file is not "." and not ".." &&
        File.Exists(Path.Combine(Application.streamingAssetsPath, "Missions", file, file + ".mer2"));

    private static bool UsablePhase(MissionKey key, BattleManager battle, int phase) =>
        phase >= 0 && phase < key.Count && battle.phases[phase] != null &&
        (key.Defense || battle.phases[phase].objectives?.Length > 0);

    // Unpack has finished copying startPhase and building the phases array.
    // Change only the new runtime manager, before Start initializes objectives.
    internal static void AfterUnpack(MissionEditorBattle __instance, BattleManager __result)
    {
        if (!Plugin.Active) return;
        var request = pending;
        pending = null; // This handler owns the request until accepted or rejected.
        Reset(); // one attempt only, even on a null result or a wrong mission
        bool accepted = false;
        try
        {
            var match = MatchData.data;
            if (!Offline(match)) return;
            if (!SupportedSlot(match) || !match.IsVanillaMission || !__result || __result.isPreview ||
                __instance == null || __result.IsTutorial() || __result.battleData == null)
            {
                Plugin.Info($"Skipping unsupported mission (play type={match.playType}, slots={match.battles?.Count}).");
                return;
            }
            if (match.loadedBattle?.Pointer != __instance.Pointer ||
                __instance.startPhase != __result.currentPhaseNum)
            {
                Plugin.Warn("Unexpected cached mission or starting phase. Skipping checkpoint support.");
                return;
            }
            var slot = match.CurrentBattle;
            var source = slot.battle_reference.TryCast<CampaignTreeVanillaStreamingBattleData>();
            string file = source?.filename;
            string id = __result.battleData.battle_id ?? "";
            var mode = __result.battleData.gameMode;
            int start = __instance.startPhase;
            var phases = __result.phases;
            if (!Shipped(file) || phases == null || start < 0 || start >= phases.Length ||
                __instance.vphases?.Count != phases.Length || id.StartsWith("tutorial_", StringComparison.Ordinal) ||
                mode is not (GameMode.Operation or GameMode.PushTheFrontline or GameMode.Custom) ||
                (string.IsNullOrWhiteSpace(id) && !(mode == GameMode.Custom && phases.Length == 1)))
            {
                Plugin.Info($"Skipping unsupported mission '{id}' ({file}, mode={mode}, start={start}, phases={phases?.Length}).");
                return;
            }
            var key = new MissionKey(match.Pointer, slot.Pointer, match.currentBattleId,
                match.playType == MatchData.MissionsPlayType.FullCampaign, file, id, phases.Length, mode, start);
            int instance = __result.GetInstanceID();
            PendingReload? restore = null;
            if (request is PendingReload reload && reload.Point is Checkpoint saved)
            {
                if (reload.Accepts(key, instance, Time.realtimeSinceStartupAsDouble) &&
                    UsablePhase(key, __result, saved.Phase) &&
                    RetryDeployment.ValidSide(__result.battleData, reload.Faction))
                    restore = reload;
                else
                    Plugin.Warn("Checkpoint identity, faction, phase or timeout check failed. Using the authored start.");
            }
            run = new BattleRun(key, instance, restore?.Point);
            if (request is PendingReload attempt && attempt.Accepts(key, instance, Time.realtimeSinceStartupAsDouble)
                && (!attempt.Point.HasValue || restore.HasValue))
            {
                accepted = true;
                run.Opening = attempt.Opening;
                run.RestartReport = attempt.RestartReport;
                run.RestartReport?.Status($"Matching mission loaded. New battle={instance} authored_phase={key.Start + 1}/{key.Count}.");
            }
            if (restore is PendingReload retry)
            {
                // The defeat coroutine can clear the selected side. Restore only
                // after verifying the new mission, before ER2 builds its buttons.
                string faction = retry.Faction;
                var point = retry.Point.Value;
                if (BattleManager.PlayerFaction != faction) BattleManager.SetPlayerFaction(faction);
                // This is a separate native counter, not a ticket budget.
                __result.remainingConquersToMatchEnd = point.ConquersRemaining;
                __result.currentPhaseNum = point.Phase;
                practice = (key.Match, instance);
                run.Deployment = new RetryDeployment(point.Phase, faction);
                Plugin.Info($"Applied {id} phase {point.Phase + 1}/{key.Count} to new battle {instance}.");
            }
            else Plugin.Info($"Tracking {id} ({key.Count} phases), battle {instance}, {match.playType} slot {key.SlotIndex}.");
        }
        catch (Exception ex) { Fail("mission load", ex); }
        finally
        {
            if (!accepted) request?.RestartReport?.Status("No comparison. Unexpected mission, start, slot, battle identity or timeout.");
        }
    }

    internal static void AfterPhase(BattleManager __instance, int __0)
    {
        if (!Plugin.Active || run == null) return;
        try
        {
            if (!SameBattle(__instance, MatchData.data) || __instance.currentPhaseNum != __0) return;
            var change = run.Observe(__0, __instance.remainingConquersToMatchEnd);
            if (change == PhaseEvent.Invalid)
            {
                StopObservation("unexpected phase");
                run.RestartReport?.Status($"Unexpected opening phase {__0 + 1}. Expected {run.Mission.Start + 1}.");
                run.RestartReport = null;
                Plugin.Warn($"Unexpected transition to phase {__0 + 1}. Skipping this checkpoint.");
                return;
            }
            if (change == PhaseEvent.Duplicate) return;
            tanks.Reset();
            run.Tanks.Clear();
            // Read player permission while the phase is still active. A later
            // phase can retire the source even though the crew is still alive.
            if (change != PhaseEvent.Invalid && Plugin.RestoreVehicles)
            {
                try
                {
                    GunInterop.Spawners(__instance.phases[__0], (source, _) =>
                    {
                        if (VehicleSources.AllowsPlayer(source)) run.PlayerSpawners.Add(source.GetInstanceID());
                    });
                }
                catch (Exception ex) { Plugin.Warn("Earlier spawn access unavailable. " + ex.Message); }
            }
            if (change == PhaseEvent.Initial)
            {
                ObserveOpening(run, __instance);
                return;
            }
            StopObservation("phase changed");
            // Push recalculates the counter in Start, after Unpack. Reapply
            // it once at the confirmed phase, including a final value of zero.
            if (change == PhaseEvent.Restored && run.Mission.Frontline)
                __instance.remainingConquersToMatchEnd = run.Latest.Value.ConquersRemaining;
            if (change == PhaseEvent.Epilogue)
            {
                Plugin.Info("Scripted outcome sequence. Keeping the last playable checkpoint.");
                return;
            }
            if (change == PhaseEvent.Saved)
            {
                run.Deployment = null;
                run.SaveState(ScriptState.Capture(run), CaptureBoundary(__instance));
            }
            ObservePhase(run, change == PhaseEvent.Restored, __instance);
            string phase = $"{__0 + 1}/{run.Mission.Count}";
            Plugin.Info($"{change} {run.Mission.BattleId} phase {phase}. " +
                        $"Objectives={__instance.phases[__0]?.objectives?.Length}, remaining={__instance.remainingConquersToMatchEnd}.");
            if (change == PhaseEvent.Saved)
                Notify($"Phase {phase} saved", $"已记录第 {phase} 阶段");
            else
                Notify($"Phase {phase} restored  |  Practice run", $"已返回第 {phase} 阶段  |  练习模式");
        }
        catch (Exception ex) { Fail("phase change", ex); }
    }

    // A resumed run uses ER2's own forced-end branch to skip the normal
    // CompleteLevel / victory achievement calls. Leave ordinary runs alone.
    internal static void BeforeResult(BattleManager __instance, string __0, ref bool __1)
    {
        if (!Plugin.Active || (run == null && !practice.HasValue)) return;
        try
        {
            var match = MatchData.data;
            if (!__instance || BattleManager.isBattleEnded || !Offline(match)) return;
            bool forced = __1;
            if (practice == (match.Pointer, __instance.GetInstanceID())) __1 = true;
            if (!SameBattle(__instance, match)) return;
            SampleBeforeExit(__instance, "result");
            StopObservation("battle ended before final reading");
            string player = BattleManager.PlayerFaction;
            run.Deployment = null;
            run.DefeatedFaction = !forced && !string.IsNullOrWhiteSpace(__0) &&
                RetryDeployment.ValidSide(__instance.battleData, player) &&
                ResourcesManager.IsEnemyFaction(__0, player) ? player : null;
            CheckpointReport.RecordResult(run, __0, player, forced, __1);
            if (run.Defeated)
                Plugin.Info($"Defeat. Restart Mission available. Checkpoint available={run.Latest.HasValue}.");
        }
        catch (Exception ex) { Fail("battle result", ex); }
    }

    internal static void CheckDeployment()
    {
        var current = run;
        if (current?.Deployment == null || !current.Confirmed) return;
        try
        {
            var battle = BattleManager.instance;
            if (!SameBattle(battle, MatchData.data) || current.Deployment.Finished(battle))
                current.Deployment = null;
        }
        catch (Exception ex)
        {
            // A UI fault must not discard the checkpoint or the practice guard.
            current.Deployment = null;
            Plugin.Warn("Deployment check stopped. Leaving control with ER2. " + ex);
        }
    }

    internal static void Tick()
    {
        if (pending is PendingReload request)
        {
            if (Time.realtimeSinceStartupAsDouble >= request.Expires || ResourcesManager.IsMainMenu ||
                !Offline(MatchData.data) || MatchData.data.Pointer != request.Mission.Match)
            {
                CancelRun();
                Plugin.Warn("Pending restart expired or left the original match.");
            }
            return;
        }
        if (run == null || !run.Confirmed) return;
        var battle = BattleManager.instance;
        if (!battle || battle.GetInstanceID() != run.Instance || !Offline(MatchData.data))
        {
            CancelRun();
            return;
        }
    }

    // Only evaluate the pause hierarchy after other plugins have finished Update.
    internal static void UpdateRetryControl()
    {
        try
        {
            if (run == null || !run.Confirmed || ResourcesManager.isLoadingScene ||
                !(BattleManager.isBattleEnded ? run.Defeated : Pause.IsPaused()) ||
                !SameBattle(BattleManager.instance, MatchData.data))
            {
                retryMenu.Clear();
                return;
            }
            retryMenu.Show(run, BattleManager.isBattleEnded);
        }
        catch (Exception ex) { retryMenu.Fault(ex); }
    }

    internal static bool CanRestart(BattleRun owner, bool results)
    {
        if (!Plugin.Active || run == null || run != owner || pending.HasValue || run.Queued.HasValue ||
            !run.Confirmed || ResourcesManager.isLoadingScene || !Application.isFocused ||
            BattleManager.isBattleEnded != results || run.Defeated != results ||
            (!results && (!Pause.IsPaused() || ResourcesManager.UsingTextBoxGUI() ||
                           PlayerGUI.IsChatOpen || MiniMapGUI.MiniMapOpened))) return false;
        var battle = BattleManager.instance;
        return SameBattle(battle, MatchData.data) && battle.currentPhaseNum == run.CurrentPhase;
    }

    internal static bool HasCheckpoint(BattleRun owner) =>
        owner.Latest is Checkpoint point && point.Fits(owner.Mission) &&
        UsablePhase(owner.Mission, BattleManager.instance, point.Phase) &&
        RetryDeployment.ValidSide(BattleManager.instance.battleData, owner.DefeatedFaction ?? BattleManager.PlayerFaction);

    // Validate on click as well as on display. A full restart always asks
    // ER2 for the authored mission, even when leaving a practice run.
    internal static bool RequestRetry(BattleRun owner, bool results, RestartChoice choice)
    {
        if (!CanRestart(owner, results) ||
            (choice == RestartChoice.Checkpoint && !HasCheckpoint(owner)) ||
            !SourceMatches(MatchData.data, owner.Mission)) return false;

        bool resume = choice == RestartChoice.Checkpoint;
        if (resume && !results) SampleBeforeExit(BattleManager.instance, "pause");
        var request = new PendingReload(owner.Mission, resume ? owner.Latest : null, owner.Instance,
            resume ? owner.DefeatedFaction ?? BattleManager.PlayerFaction : null,
            Time.realtimeSinceStartupAsDouble + TimeoutSeconds, owner.Opening,
            resume ? null : BeginRestartReport(owner, results));
        if (!results) return StartReload(MatchData.data, request);

        // Single returns via BackToMenu. Full Campaign already reloads the
        // same slot after a loss. Arm that load and never start a second one.
        pending = request;
        owner.Queued = choice;
        Plugin.Info($"Queued {choice} at defeat, slot {owner.Mission.SlotIndex}, campaign={owner.Mission.Campaign}.");
        if (resume) Notify("Checkpoint retry queued", "结算结束后将返回检查点");
        else Notify("Mission restart queued", "结算结束后将重新开始任务");
        return true;
    }

    private static bool SourceMatches(MatchData match, MissionKey key) =>
        match.IsVanillaMission &&
        match.CurrentBattle.battle_reference.TryCast<CampaignTreeVanillaStreamingBattleData>()?.filename == key.File &&
        Shipped(key.File);

    internal static bool BeforeMenu()
    {
        try
        {
            if (Plugin.Active && run is { Defeated: true, Queued: not null } &&
                pending is PendingReload request && !request.Mission.Campaign &&
                request.Mission == run.Mission && request.PreviousInstance == run.Instance &&
                Time.realtimeSinceStartupAsDouble < request.Expires && BattleManager.isBattleEnded &&
                !ResourcesManager.isLoadingScene)
            {
                retryMenu.Clear();
                var match = MatchData.data;
                var battle = BattleManager.instance;
                if (SameBattle(battle, match) && battle.currentPhaseNum == run.CurrentPhase &&
                    SourceMatches(match, run.Mission) && StartReload(match, request))
                    return false;
            }
        }
        catch (Exception ex) { Fail("defeat retry", ex); }
        Reset();
        return true;
    }

    private static bool StartReload(MatchData match, PendingReload request)
    {
        var original = run;
        var cached = match.loadedBattle;
        var map = match.loadMapData;
        bool paused = Pause.IsPaused();
        pending = request;
        run = null;
        tanks.Reset();
        try
        {
            Plugin.Info(request.Point is Checkpoint point
                ? $"Requesting {point.Mission.BattleId} phase {point.Phase + 1}. RestoreTickets={Plugin.RestoreTickets}."
                : $"Restarting {request.Mission.BattleId} from the beginning.");
            if (paused) Pause.SetPause(false);
            // StartBattleLoading clears loadMapData but can reuse loadedBattle.
            // Ask the selected match slot to load a clean definition instead.
            match.loadedBattle = null;
            match.StartBattleLoading();
            if (ResourcesManager.isLoadingScene || pending == null) return true;
            Plugin.Warn("ER2 did not enter its loading scene. Restoring the previous cache.");
        }
        catch (Exception ex)
        {
            Plugin.Warn("Restart request failed. " + ex);
            if (ResourcesManager.isLoadingScene) return true;
        }
        request.RestartReport?.Status("Restart rejected by loader. Previous battle retained.");
        pending = null;
        run = original;
        match.loadedBattle = cached;
        match.loadMapData = map;
        if (paused) Pause.SetPause(true);
        return false;
    }

    private static void Notify(string english, string chinese)
    {
        try
        {
            if (PlayerGUI.instance)
                PlayerGUI.ShowShortText(Language.currentlanguage == Languages.ChineseSimplified ? chinese : english, false);
        }
        catch (Exception ex) { Plugin.Warn("HUD notice unavailable. " + ex.Message); }
    }
}
