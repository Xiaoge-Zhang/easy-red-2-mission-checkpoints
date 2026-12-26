using System;
using System.IO;
using BepInEx.Logging;
using ER2MissionCheckpoints;
using UnityEngine;

internal static partial class Simulation
{
    private const string RestartPrefix = "Mission restart comparison: ";

    private static string RestartPath()
    {
        string file = ManualLogSource.Lines.FindLast(s => s.StartsWith(RestartPrefix))?.Substring(RestartPrefix.Length);
        Check(file != null && File.Exists(file) && Path.GetFileName(file).StartsWith("restart-"),
            "Separate full mission restart report");
        return file;
    }

    private static void RestartReportChecks()
    {
        Plugin.Diagnostics = true;
        static void Samples()
        {
            ObserveFor(0); ObserveFor(.8); ObserveFor(4.2); ObserveFor(25);
        }
        Begin(LastKwaj); Campaign();
        var task = LoadLastKwaj();
        PlaceGun("Type94 Truck", 56, "Civilian");
        Samples();
        Check(!ManualLogSource.Lines.Exists(s => s.StartsWith(RestartPrefix)), "Ordinary launch only records in memory");
        task.ResetTask();
        battle.battleData.InvaderLosses = 188;
        var mortar = PlaceGun("Mortar JAP", 901, "Axis");
        Assign(mortar, "rifle", 0);
        Advance(); Samples();
        Press(); LoadLastKwaj();
        ObserveFor(0); ObserveFor(.8); ObserveFor(4.2); ObserveFor(25);
        Check(battle.currentPhaseNum == 3 && battle.battleData.GetRemainingInvaderTickets() == 12 &&
              VehicleSpawner.Created.Count == 1, "First retry restores its original phase and balance");
        string retry = LastReport();
        string snapshot = File.ReadAllText(retry);
        Press(full:true);
        string path = RestartPath();
        Check(path != retry && File.ReadAllText(path).Contains("from_phase=4 expected_phase=3/6 from_practice=True"),
              "Full restart request preserves context before loading");
        LoadLastKwaj();
        PlaceGun("Type94 Truck", 56, "Civilian");
        ObserveFor(0); ObserveFor(.8); ObserveFor(4.2);
        string early = File.ReadAllText(path);
        Check(early.Contains("actual_phase=3/6 practice=False checkpoint=False") &&
              early.Contains("opening_callback\tsame\tmission\tphase\t1\t1\t3/6\t3/6") &&
              early.Contains("opening_075s\tsame\tvehicle\tType94 Truck") &&
              early.Contains("opening_5s\tsame\ttickets\tinvaders") &&
              !early.Contains("opening_30s") && !early.Contains("Mortar JAP"),
              "Full restart compares against original phase 3, never the checkpoint or old roster");
        Pause.Paused = true; ObserveFor(115); Pause.Paused = false;
        Check(File.ReadAllText(path) == early, "Pause does not complete or expire a full restart report");
        PlaceGun("Extra", 80);
        ObserveFor(25);
        string late = File.ReadAllText(path);
        Check(late.Contains("opening_30s\tadded\tvehicle\tExtra") && late.Contains("complete") &&
              File.ReadAllText(retry) == snapshot, "Late extra detected and checkpoint report unchanged");
        Check(VehicleSpawner.Created.Count == 0 && SpawnManager.Created.Count == 0 &&
              battle.battleData.GetRemainingInvaderTickets() == 200 && battle.remainingConquersToMatchEnd == 3,
              "No checkpoint writes or crew restoration on Restart Mission");
        // A second full restart should still compare to the first opening.
        End("Axis"); Press(full:true); match.StartBattleLoading(); LoadLastKwaj(); Samples();
        Check(File.ReadAllText(path).Contains("OnWin outcome=defeat") && !File.ReadAllText(retry).Contains("OnWin"),
              "End result goes only to the report for that battle after the observation window");
        string second = RestartPath(), secondText = File.ReadAllText(second);
        Check(path != second && secondText.Contains("requested via defeat") && secondText.Contains("campaign=True") &&
              secondText.Contains("opening_30s\tmissing\tvehicle\tType94 Truck") && !secondText.Contains("Extra"),
              "Campaign defeat repeat keeps first baseline");
        Check(!End("Allies"), "Full restart retains normal completion processing");
        Check(File.ReadAllText(second).Contains("OnWin outcome=victory") &&
              File.ReadAllText(second).Contains("practice=False incoming_forced=False effective_forced=False"),
              "Ordinary victory recorded without forcing the result");

        Begin(); Initialize(); ObserveFor(0); ObserveFor(.8);
        End("Axis"); Press(full:true);
        Check(!GameBridge.BeforeMenu(), "Single defeat uses the native menu transition");
        GunFixture.Reset(); CreateBattle(); Initialize(); Samples();
        string shortBase = File.ReadAllText(RestartPath());
        Check(shortBase.Contains("requested via defeat") && shortBase.Contains("campaign=False") &&
              shortBase.Contains("opening_5s\tunverified\ttickets") && shortBase.Contains("No matching original opening_30s") &&
              !shortBase.Contains("opening_30s\tadded"), "Unavailable baseline yields observations without false additions");

        Begin(); Initialize(); Samples(); Press(full:true);
        GunFixture.Reset(); CreateBattle(); Initialize(); ObserveFor(0); ObserveFor(.8); Advance(); ObserveFor(31);
        string interrupted = File.ReadAllText(RestartPath());
        Check(interrupted.Contains("Stopped before opening_5s") && interrupted.Contains("phase changed") &&
              !interrupted.Contains("opening_30s\t"), "Short first phase never compared across a transition");

        Begin(); Initialize(); match.IgnoreLoad = true; Press(full:true);
        Check(File.ReadAllText(RestartPath()).Contains("rejected by loader") && Pause.Paused,
              "Failed loader keeps a diagnostic and leaves pause intact");
        Begin(); Initialize(); Press(full:true); source.filename = Station; CreateBattle("cas_railway"); Initialize();
        Check(File.ReadAllText(RestartPath()).Contains("No comparison. Unexpected mission"),
              "Never compare across changed mission IDs");
        Begin(); Initialize(); Press(full:true); Time.realtimeSinceStartupAsDouble += 121; GameBridge.Tick();
        Check(File.ReadAllText(RestartPath()).Contains("Cancelled"), "Expired restart cannot use an unrelated scene");
        Begin(); Initialize(); Press(full:true); CreateBattle(); Initialize();
        match.isMultiplayer = true; ObserveFor(1); match.isMultiplayer = false; ObserveFor(31);
        string cancelled = File.ReadAllText(RestartPath());
        Check(cancelled.Contains("scene, battle or phase changed") && !cancelled.Contains("opening_30s\t"),
              "Network switch ends diagnostics");

        Begin(); Initialize(); Samples(); Press(full:true); GunFixture.Reset(); CreateBattle(); Initialize();
        ObserveFor(0); ObserveFor(5); ObserveFor(25);
        string stalled = File.ReadAllText(RestartPath());
        Check(stalled.Contains("Skipped opening_075s") && !stalled.Contains("opening_075s\tsame") &&
              stalled.Contains("opening_5s\tsame"), "A stalled frame cannot serve two windows");
        Plugin.Diagnostics = false;
        Begin(); Initialize(); Press(full:true); CreateBattle(); Initialize(); Samples();
        Check(!ManualLogSource.Lines.Exists(s => s.StartsWith(RestartPrefix)) && !End("Allies"),
              "Diagnostic opt-out keeps normal restart behavior");
        BattleManager.overrideTickets = 0;
    }
}
