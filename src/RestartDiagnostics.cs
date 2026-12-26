using System;
using UnityEngine;

namespace ER2MissionCheckpoints;

// Baseline for Restart Mission only. Never used to set gameplay state.
// Keep the first opening through later checkpoints, retreats and restarts.
internal sealed class OpeningBaseline
{
    internal readonly int Instance;
    internal readonly Battlefield[] Samples = new Battlefield[4];
    internal readonly double[] Elapsed = new double[4];
    internal OpeningBaseline(int instance) { Instance = instance; }
}

internal static partial class GameBridge
{
    private static CheckpointReport BeginRestartReport(BattleRun owner, bool defeat)
    {
        if (!Plugin.Diagnostics) return null;
        try
        {
            var file = new CheckpointReport(owner, restart: true);
            file.Status($"Restart Mission requested via {(defeat ? "defeat" : "Esc")}. " +
                $"mode={owner.Mission.Mode} campaign={owner.Mission.Campaign} slot={owner.Mission.SlotIndex} " +
                $"from_phase={owner.CurrentPhase + 1} expected_phase={owner.Mission.Start + 1}/{owner.Mission.Count} " +
                $"from_practice={owner.Resumed} original_battle={owner.Opening?.Instance.ToString() ?? "unavailable"}.");
            return file;
        }
        catch (Exception ex)
        {
            Plugin.Warn("Cannot create mission restart report. " + ex.Message);
            return null;
        }
    }

    private static void ObserveOpening(BattleRun owner, BattleManager battle)
    {
        if (!Plugin.Diagnostics) return;
        var report = owner.RestartReport;
        owner.RestartReport = null;
        try
        {
            // A fresh load may follow a rejected checkpoint, or a request
            // whose output folder was unavailable. Never replace an older
            // baseline with the result of the restart it is checking.
            if (report == null && owner.Opening != null) return;
            owner.Opening ??= new OpeningBaseline(report == null ? owner.Instance : 0);
            owner.ResultFile = report?.FileName;
            var job = new OpeningObservation(owner, report);
            job.CaptureOpening(battle);
            observation = job;
        }
        catch (Exception ex)
        {
            report?.Status("Opening comparison unavailable. " + ex.Message);
            Plugin.Warn("Could not observe mission opening. " + ex.Message);
        }
    }

    private sealed class OpeningObservation : Observation
    {
        private static readonly double[] Targets = { 0, .75, 5, 30 };
        private static readonly string[] Labels = { "opening_callback", "opening_075s", "opening_5s", "opening_30s" };
        private readonly CheckpointReport report;
        private double ready = -1;
        private int next = 1;

        internal OpeningObservation(BattleRun owner, CheckpointReport file) : base(owner)
        {
            report = file;
        }

        internal void CaptureOpening(BattleManager battle)
        {
            report?.Note($"Opening confirmed. actual_phase={battle.currentPhaseNum + 1}/{Owner.Mission.Count} " +
                $"practice={Owner.Resumed} checkpoint={Owner.Latest.HasValue}.");
            Record(battle, 0, 0);
        }

        private void Record(BattleManager battle, int index, double elapsed)
        {
            var reading = Battlefield.Capture(battle);
            // Only text readings belong in an opening comparison.
            reading.Guns.Clear();
            reading.Vehicles.Clear();
            reading.Add("mission", "phase", $"{battle.currentPhaseNum + 1}/{Owner.Mission.Count}");
            reading.Add("mission", "practice", Owner.Resumed.ToString());
            reading.Add("mission", "checkpoint_available", Owner.Latest.HasValue.ToString());
            reading.Add("mission", "player_side", BattleManager.PlayerFaction ?? "unselected");
            var baseline = Owner.Opening;
            if (report == null)
            {
                baseline.Samples[index] = reading;
                baseline.Elapsed[index] = elapsed;
                return;
            }
            string label = Labels[index];
            var initial = baseline.Samples[index];
            if (initial != null && Math.Abs(baseline.Elapsed[index] - elapsed) <= 2)
            {
                report.Note($"{label} original={baseline.Elapsed[index]:0.00}s restart={elapsed:0.00}s.");
                report.Compare(label, initial, reading);
            }
            else
            {
                if (initial != null) report.Note($"{label} observation times differ by over two seconds. original={baseline.Elapsed[index]:0.00}s restart={elapsed:0.00}s.");
                report.Unmatched(label, reading);
            }
            report.Write();
        }

        internal override bool Sample(BattleManager battle)
        {
            double now = Time.timeAsDouble;
            if (ready < 0) { ready = now; return false; }
            double elapsed = now - ready;
            if (elapsed < Targets[next]) return false;
            // A long stall can skip a window. Never label one observation
            // as both the early reading and the 30-second reading.
            while (next + 1 < Targets.Length && elapsed >= Targets[next + 1])
            {
                report?.Note($"Skipped {Labels[next]} because its observation window elapsed.");
                next++;
            }
            Record(battle, next++, elapsed);
            return next == Targets.Length;
        }

        internal override void Close(string reason)
        {
            if (report == null) return;
            if (next < Targets.Length) report.Note($"Stopped before {Labels[next]}. Remaining comparisons unavailable.");
            report.Status(reason);
        }
    }
}
