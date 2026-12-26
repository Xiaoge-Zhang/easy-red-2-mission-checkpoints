using System;
using System.IO;
using ER2MissionCheckpoints;
using UnityEngine;

public sealed class MissionObjective : GunComponent
{
    public Handle missionTask;
    public Vector3 GetTaskPosition() => transform.position;
}

public class MissionTaskPushFrontline : Handle
{
    public static float conquerTimeDelay = 200;
    public float nextAvailableConquerTime, securedPercentage;
    public int Resets;
    public void ResetTask()
    {
        Resets++;
        securedPercentage = 0;
        nextAvailableConquerTime = Time.time + conquerTimeDelay;
    }
    public float GetTaskCompletationPercentage() => nextAvailableConquerTime > Time.time
        ? (nextAvailableConquerTime - Time.time) / conquerTimeDelay : Math.Abs(securedPercentage);
}

internal static partial class Simulation
{
    private const string LastKwaj = "ME_Kwajalein_p4wn2gax";
    private static MissionTaskPushFrontline LoadLastKwaj(float offset = 0, float progress = 0, float existing = 0)
    {
        GunFixture.Reset();
        CreateBattle("kwaj_finish", 6);
        battle.battleData.gameMode = GameMode.PushTheFrontline;
        battle.battleData.invadersTickets = BattleManager.overrideTickets = 200;
        mission.startPhase = battle.currentPhaseNum = 2;
        battle.remainingConquersToMatchEnd = 3;
        var task = new MissionTaskPushFrontline { securedPercentage = progress, nextAvailableConquerTime = existing };
        var target = new MissionObjective { missionTask = task };
        target.transform.position = new Vector3(969.6f + offset, 2.9f, 951.4f);
        battle.phases[3].objectives[0] = target;
        Initialize();
        return task;
    }

    private static void PavlovDelayChecks()
    {
        // Observed on the transition from sector 2 to 3 at Pavlov's House.
        var upper = new Vector3(425.2f, 24.8f, -882f);
        var lower = new Vector3(425.2f, 16.5f, -882f);
        MissionTaskPushFrontline Load(Vector3 position, float capture = 0, float deadline = 0)
        {
            GunFixture.Reset();
            CreateBattle("stalingradV2_09", 5);
            battle.battleData.gameMode = GameMode.PushTheFrontline;
            mission.startPhase = battle.currentPhaseNum = 1;
            battle.remainingConquersToMatchEnd = 6;
            var task = new MissionTaskPushFrontline { securedPercentage = capture, nextAvailableConquerTime = deadline };
            var objective = new MissionObjective { missionTask = task };
            objective.transform.position = position;
            battle.phases[2].objectives[0] = objective;
            Initialize();
            return task;
        }

        Begin("ME_Stalingrad Rework_6m61p3j5");
        Plugin.Diagnostics = true;
        var original = Load(upper);
        original.ResetTask();
        Advance(); ObserveFor(0); ObserveFor(5); ObserveFor(25);
        for (int retry = 1; retry <= 2; retry++)
        {
            Press();
            var restored = Load(lower);
            Check(battle.currentPhaseNum == 2 && battle.remainingConquersToMatchEnd == 5 &&
                  restored.Resets == 1 && restored.nextAvailableConquerTime > 199.99f &&
                  restored.GetTaskCompletationPercentage() < 1 && restored.securedPercentage == 0,
                  $"Pavlov retry {retry} retains the sector and full cooldown without immediate capture");
            ObserveFor(0); ObserveFor(.75); ObserveFor(4.25); ObserveFor(25);
            Check(battle.currentPhase.objectives[0].GetTaskPosition() == lower &&
                  Math.Abs(restored.nextAvailableConquerTime - Time.time - 170f) < .001f &&
                  restored.securedPercentage == 0 && restored.Resets == 1,
                  "Pavlov keeps the game-selected height and 170 seconds of cooldown at 30s");
            var report = File.ReadAllText(LastReport());
            Check(report.Contains("original30_to_retry30\tchanged\tobjective\tfrontline sector=3 objective=1" +
                  "\t1\t1\tsigned_capture=0 lock_seconds=170 indicator=0.85 position=" + GunInterop.Location(upper) +
                  "\tsigned_capture=0 lock_seconds=170 indicator=0.85 position=" + GunInterop.Location(lower)),
                  "A floor change appears on a single objective row with both positions");
        }
        Plugin.Diagnostics = false;
        Press(); var edge = Load(lower with { x = lower.x + .5f });
        Check(edge.Resets == 1, "Horizontal tolerance includes its half-metre edge");
        Press(); var outside = Load(lower with { x = lower.x + .4f, z = lower.z + .4f });
        Check(outside.Resets == 0, "A diagonal shift beyond the horizontal radius rejects the timer");
        Press(); var active = Load(lower, capture: .06f);
        Check(active.Resets == 0 && active.securedPercentage == .06f, "A changed height preserves active capture");
        Press(); var delayed = Load(lower, deadline: 37);
        Check(delayed.Resets == 0 && delayed.nextAvailableConquerTime == 37, "A changed height preserves the native timer");
        foreach (var invalid in new[] { lower with { x = float.NaN }, lower with { y = float.PositiveInfinity },
                                        lower with { z = float.NegativeInfinity } })
        {
            Press(); var rejected = Load(invalid);
            Check(rejected.Resets == 0, "Reject nonfinite coordinates on reload");
            rejected.ResetTask();
            var invalidSave = FrontlineDelay.Capture(battle);
            rejected.nextAvailableConquerTime = 0;
            battle.currentPhase.objectives[0].transform.position = lower;
            invalidSave.Apply(battle, _ => { });
            Check(rejected.Resets == 1 && rejected.nextAvailableConquerTime == 0,
                  "Reject nonfinite coordinates in the saved checkpoint");
        }
    }

    private static void FrontlineDelayChecks()
    {
        PavlovDelayChecks();
        Begin(LastKwaj); Plugin.Diagnostics = true;
        var original = LoadLastKwaj();
        Time.timeAsDouble = 631;
        original.ResetTask();
        battle.battleData.InvaderLosses = 188; // Deceased plus prisoner in the live reading.
        Advance(); ObserveFor(0); ObserveFor(5);
        Check(original.GetTaskCompletationPercentage() == .975f && original.securedPercentage == 0,
              "The original .975 indicator is 195 seconds of lockout, not 97.5 percent capture");
        ObserveFor(25); ObserveFor(17); // Take the original 30s sample, then play another 17s.
        Press(); var restored = LoadLastKwaj();
        Check(battle.currentPhaseNum == 3 && battle.remainingConquersToMatchEnd == 2 &&
              restored.Resets == 1 && restored.nextAvailableConquerTime == MathF.BitDecrement(200f),
              "A full lock ends one float tick below the restored 200-second deadline");
        Check(restored.GetTaskCompletationPercentage() < 1f &&
              restored.GetTaskCompletationPercentage() > .9999f && restored.securedPercentage == 0f,
              "An objective poll during reload must see an active lock below full scale");
        ObserveFor(0); ObserveFor(.75); ObserveFor(4.25);
        GameBridge.AfterPhase(battle, 3);
        Check(restored.Resets == 1 && Math.Abs(restored.GetTaskCompletationPercentage() - .975f) < .000001f &&
              restored.securedPercentage == 0 && battle.battleData.GetRemainingInvaderTickets() == 12,
              "No duplicate reset, 12 tickets, timer matches the original five-second reading");
        string path = LastReport();
        string early = File.ReadAllText(path);
        Check(early.Contains("signed_capture=0 lock_seconds=195 indicator=0.975") &&
              early.Contains("settled_to_final\tsame\tobjective") && early.Contains("phase_start=12"),
              "Report separates lock time, indicator and signed capture");
        ObserveFor(25);
        Check(File.ReadAllText(path).Contains("original30_to_retry30\tsame\tobjective"),
              "Clock comparison agrees after thirty seconds");
        Press(); restored = LoadLastKwaj(offset:10);
        Check(restored.Resets == 0, "Do not apply a timer to another point");
        Press(); restored = LoadLastKwaj(progress:-.3f);
        Check(restored.Resets == 0 && restored.securedPercentage == -.3f, "An active capture is not reset");
        Press(); restored = LoadLastKwaj(existing:37);
        Check(restored.Resets == 0 && restored.nextAvailableConquerTime == 37, "Do not replace an active native timer");
        Plugin.Diagnostics = false;
        Press(); restored = LoadLastKwaj();
        Check(restored.Resets == 1, "Lockout works with reports disabled");
        Plugin.RestoreFrontlineDelay = false;
        Press(); restored = LoadLastKwaj();
        Check(restored.Resets == 0, "Frontline delay opt-out");
        Plugin.RestoreFrontlineDelay = true;
        Press(full:true); restored = LoadLastKwaj();
        Check(battle.currentPhaseNum == 2 && restored.Resets == 0 && BattleManager.overrideTickets == 200,
              "Full restart uses the native opening phase and budget");
        Advance(); Press(); restored = LoadLastKwaj();
        Check(restored.Resets == 0, "An originally unlocked phase stays unlocked");
        Begin(LastKwaj); original = LoadLastKwaj();
        original.nextAvailableConquerTime = 31;
        Advance(); Press(); restored = LoadLastKwaj();
        Check(restored.nextAvailableConquerTime == 31, "Shorter lockouts are bounded by the saved time");
        foreach (float clock in new[] { 1f + 3f / 131072f, 82.7f, 2300.25f, 22000.5f })
        {
            Time.timeAsDouble = clock;
            restored.nextAvailableConquerTime = 0;
            restored.ResetTask();
            var lockout = FrontlineDelay.Capture(battle);
            restored.nextAvailableConquerTime = 0;
            lockout.Apply(battle, _ => { });
            float fraction = restored.GetTaskCompletationPercentage();
            Check(fraction < 1f && fraction > .9999f && restored.securedPercentage == 0f,
                  "A full restored delay stays below 100 percent across different Unity clocks");
        }
        Begin(LastKwaj); Plugin.Diagnostics = true; original = LoadLastKwaj();
        original.ResetTask(); Advance(); ObserveFor(0); ObserveFor(5); ObserveFor(42);
        Press(); LoadLastKwaj(); ObserveFor(0); ObserveFor(.75); ObserveFor(4.25); ObserveFor(25);
        path = LastReport();
        Check(File.ReadAllText(path).Contains("Follow-up times differ") && !File.ReadAllText(path).Contains("original30_to_retry30"),
              "A stalled 47s sample cannot be called the original 30s sample");
        Check(End("Allies") && File.ReadAllText(path).Contains("practice=True incoming_forced=False effective_forced=True"),
              "Record the original win callback separately from the practice guard");
        Plugin.Diagnostics = false;
        BattleManager.overrideTickets = 0;
    }
}
