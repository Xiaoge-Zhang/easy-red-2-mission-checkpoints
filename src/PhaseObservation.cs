using System;
using UnityEngine;

namespace ER2MissionCheckpoints;

internal static partial class GameBridge
{
    private static Observation observation;

    internal static bool AllowVehicleCleanup(Vector3 __0) => GunInterop.AllowCleanup(__0);

    private static PhaseInventory CaptureBoundary(BattleManager battle)
    {
        if (!Plugin.Diagnostics && !Plugin.RestoreGuns && !Plugin.RestoreVehicles &&
            !Plugin.RestoreTickets && !Plugin.RestoreEquipment && !(run.Mission.Frontline && Plugin.RestoreFrontlineDelay)) return null;
        try
        {
            var inventory = new PhaseInventory(Battlefield.Capture(battle, run));
            inventory.EarlierPhases = new int[run.EarlierPhases.Count];
            run.EarlierPhases.CopyTo(inventory.EarlierPhases);
            if (Plugin.RestoreTickets) inventory.Tickets.Capture(battle, false);
            if (run.Mission.Frontline && Plugin.RestoreFrontlineDelay)
                inventory.Delay = FrontlineDelay.Capture(battle);
            if (Plugin.RestoreEquipment) inventory.Equipment = StationaryEquipment.Capture(battle);
            Plugin.Info($"Captured {inventory.Boundary.Guns.Count} guns and {inventory.Boundary.Vehicles.Count} earlier-phase vehicles.");
            return inventory;
        }
        catch (Exception ex) { Plugin.Warn("Battlefield snapshot unavailable. " + ex.Message); return null; }
    }

    private static void ObservePhase(BattleRun current, bool restored, BattleManager battle)
    {
        var inventory = current.Latest?.Inventory;
        if (inventory == null || (!restored && !Plugin.Diagnostics && !Plugin.RestoreTickets)) return;
        observation = new PhaseObservation(current, inventory, restored, battle);
    }

    private static void StopObservation(string reason)
    {
        var old = observation;
        observation = null;
        old?.Close(reason);
    }

    // ER2 awards conquest tickets after OnPhaseChange, before the next UI
    // input. Both pause and defeat can end sampling before the first LateUpdate.
    // Callers have already verified the live match and battle instance.
    private static void SampleBeforeExit(BattleManager battle, string source)
    {
        if (Plugin.RestoreTickets && observation is PhaseObservation phase &&
            phase.Owner == run && phase.Phase == run.CurrentPhase && phase.Phase == battle.currentPhaseNum)
            phase.SampleExitTickets(battle, source);
    }

    internal static void UpdateObservation()
    {
        var job = observation;
        if (job == null) return;
        try
        {
            var battle = BattleManager.instance;
            if (job.Owner != run || !SameBattle(battle, MatchData.data) || run.CurrentPhase != job.Phase ||
                battle.currentPhaseNum != job.Phase || BattleManager.isBattleEnded || ResourcesManager.IsMainMenu ||
                pending.HasValue)
            {
                StopObservation("scene, battle or phase changed");
                return;
            }
            if (job.Expired) { StopObservation("timed out waiting for game readiness"); return; }
            if (ResourcesManager.isLoadingScene || !battle.spawnsInitialized || Pause.IsPaused()) return;
            if (job.Sample(battle) && observation == job) StopObservation("complete");
        }
        catch (Exception ex)
        {
            StopObservation("incomplete: " + ex.Message);
            Plugin.Warn("Stopped checkpoint observation. " + ex.Message);
        }
    }

    private abstract class Observation
    {
        internal readonly BattleRun Owner;
        internal readonly int Phase;
        private readonly double deadline;
        protected Observation(BattleRun owner)
        {
            Owner = owner;
            Phase = owner.CurrentPhase;
            deadline = Time.timeAsDouble + 90;
        }
        internal bool Expired => Time.timeAsDouble >= deadline;
        internal abstract void Close(string reason);
        internal abstract bool Sample(BattleManager battle);
    }

    private sealed class PhaseObservation : Observation
    {
        private readonly PhaseInventory original;
        private readonly bool retry;
        private CheckpointReport report;
        private double ready = -1;
        private bool attempted, closed, ticketsApplied;
        private int next, nextVehicle, awaitingCrews;
        private double lastAction, nextTicketSample;
        private Battlefield final;
        private readonly double began = Time.timeAsDouble;

        internal void SampleExitTickets(BattleManager battle, string source)
        {
            // A retry shares the saved inventory. Never replace it with
            // retry spending or awards from the 30-second diagnostic window.
            if (retry || closed || original.Settled != null ||
                Time.timeAsDouble - (ready < 0 ? began : ready) > 5) return;
            original.Tickets.Capture(battle, true, source);
        }

        internal PhaseObservation(BattleRun owner, PhaseInventory inventory, bool restored, BattleManager battle) : base(owner)
        {
            original = inventory;
            retry = restored;
            if (retry && Plugin.Diagnostics)
            {
                try
                {
                    report = new CheckpointReport(owner);
                    owner.ResultFile = report.FileName;
                }
                catch (Exception ex) { Plugin.Warn("Cannot create retry comparison. " + ex.Message); }
            }
            if (retry && owner.Mission.Frontline && Plugin.RestoreFrontlineDelay)
                original.Delay?.Apply(battle, Event);
        }

        internal override void Close(string reason)
        {
            closed = true;
            if (report != null && reason != "complete")
                report.Note("30-second comparison unavailable. Observation ended early.");
            report?.Note(reason);
            report?.Write();
        }

        private void Event(string message)
        {
            if (closed) return;
            Plugin.Info(message);
            report?.Note(message);
        }

        private void TrackCrew(int delta)
        {
            if (!closed) awaitingCrews += delta;
        }

        internal override bool Sample(BattleManager battle)
        {
            // Allow native spawns and phase Lua to register. Spread creation
            // over frames so newly placed objects participate in safety checks.
            double now = Time.timeAsDouble;
            if (ready < 0)
            {
                ready = now;
                if (!retry && Plugin.RestoreTickets)
                {
                    original.Tickets.Capture(battle, true);
                    nextTicketSample = .25;
                }
                return false;
            }
            double elapsed = now - ready;
            if (!retry)
            {
                if (original.Settled == null)
                {
                    if (Plugin.RestoreTickets && (elapsed >= nextTicketSample || elapsed >= 5))
                    {
                        original.Tickets.Capture(battle, true);
                        nextTicketSample = elapsed + .25;
                    }
                    if (elapsed < 5) return false;
                    if (!Plugin.Diagnostics) return true;
                    original.SettledTime = elapsed;
                    original.Settled = Battlefield.Capture(battle, observed: Owner);
                }
                if (elapsed < 30) return false;
                original.AtThirtyTime = elapsed;
                original.AtThirty = Battlefield.Capture(battle, observed: Owner);
                return true;
            }
            if (elapsed < .75) return false;
            if (!attempted)
            {
                attempted = true;
                if (report != null)
                {
                    foreach (string message in original.Boundary.Events) report.Note(message);
                    report.Note($"Native sample {now - ready:0.00}s after spawn readiness.");
                    report.Compare("boundary_to_native", original.Boundary, Battlefield.Capture(battle, observed: Owner));
                    report.Write();
                }
                if (!Plugin.RestoreGuns) Event("Artillery and mortar restoration disabled.");
                if (Plugin.RestoreEquipment)
                {
                    if (original.Equipment == null) Event("Map equipment snapshot unavailable. Leaving native objects intact.");
                    else original.Equipment.Reconcile(battle, Event);
                }
            }
            if (!ticketsApplied && elapsed >= 5)
            {
                ticketsApplied = true;
                if (Plugin.RestoreTickets) original.Tickets.Apply(battle, Event);
            }
            var guns = original.Boundary.Guns;
            if (Plugin.RestoreGuns && next < guns.Count)
            {
                var gun = guns[next++]; // Never blindly retry a partial spawn.
                lastAction = now;
                try { GunInterop.Restore(battle, gun, Event, TrackCrew, Owner); }
                catch (Exception ex) { Event($"failed {gun.Key} {ex.Message}"); }
                return false;
            }
            var vehicles = original.Boundary.Vehicles;
            if (Plugin.RestoreVehicles && nextVehicle < vehicles.Count)
            {
                var vehicle = vehicles[nextVehicle++];
                lastAction = now;
                try { GunInterop.Restore(battle, vehicle, Event, TrackCrew, Owner); }
                catch (Exception ex) { Event($"failed {vehicle.Key} {ex.Message}"); }
                return false;
            }
            if (report == null) return ticketsApplied || !Plugin.RestoreTickets;
            if (final == null)
            {
                if (elapsed < 5 || now - lastAction < 3) return false;
                if (awaitingCrews > 0 && now - lastAction < 15) return false;
                if (awaitingCrews > 0) Event($"Unconfirmed crew callbacks={awaitingCrews}. Treat crew counts as provisional.");
                report.Note($"Post-restore sample {elapsed:0.00}s after spawn readiness.");
                final = Battlefield.Capture(battle, observed: Owner);
                report.Compare("boundary_to_final", original.Boundary, final);
                if (original.Settled != null)
                {
                    report.Note($"Original settled sample {original.SettledTime:0.00}s after spawn readiness.");
                    report.Compare("settled_to_final", original.Settled, final);
                }
                else report.Note("Original phase ended or reloaded before a settled sample was available.");
                report.Write();
            }
            if (elapsed < 30) return false;
            report.Note($"Follow-up sample {elapsed:0.00}s after spawn readiness. Movement and combat continue.");
            var late = Battlefield.Capture(battle, observed: Owner);
            report.Compare("final_to_30s", final, late);
            report.Compare("boundary_to_30s", original.Boundary, late);
            if (original.AtThirty != null)
            {
                report.Note($"Original follow-up {original.AtThirtyTime:0.00}s after spawn readiness.");
                if (Math.Abs(original.AtThirtyTime - elapsed) <= 2)
                    report.Compare("original30_to_retry30", original.AtThirty, late);
                else report.Note("Follow-up times differ by more than two seconds. No matched 30s baseline.");
            }
            else report.Note("Original phase was retried before its 30-second sample. No matched 30s baseline.");
            return true;
        }
    }
}
