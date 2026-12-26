using System;
using System.Collections.Generic;
using UnityEngine;

namespace ER2MissionCheckpoints;

// ER2 2.1.2 skips the transition ResetTask when loading directly at a
// phase. Its indicator shows the remaining lock fraction during that delay,
// then switches to the magnitude of signed capture progress.
internal sealed class FrontlineDelay
{
    private readonly record struct Entry(int Index, Vector3 Position, float Seconds);
    private readonly List<Entry> locked = new();

    internal static string ReportKey(int phaseIndex, int objectiveIndex) =>
        $"frontline sector={phaseIndex + 1} objective={objectiveIndex + 1}";

    // The mission, phase, objective slot and task type are already matched.
    // ER2 can choose another floor at the same map point on reload. Leave its
    // height alone. Vehicle placement still uses full 3D clearance.
    private static bool SameMapPoint(Vector3 saved, Vector3 live)
    {
        const float radius = .5f;
        float dx = live.x - saved.x, dz = live.z - saved.z;
        return float.IsFinite(saved.y) && float.IsFinite(live.y) &&
               dx * dx + dz * dz <= radius * radius;
    }

    internal static string Describe(MissionTaskPushFrontline task)
    {
        float left = Math.Max(0f, task.nextAvailableConquerTime - Time.time);
        return FormattableString.Invariant($"signed_capture={task.securedPercentage:0.###} lock_seconds={left:0.###} indicator={task.GetTaskCompletationPercentage():0.###}");
    }

    internal static FrontlineDelay Capture(BattleManager battle)
    {
        var saved = new FrontlineDelay();
        try
        {
            var targets = battle.currentPhase?.objectives;
            for (int i = 0; targets != null && i < targets.Length; i++)
            {
                var objective = targets[i];
                if (!objective || objective.missionTask?.TryCast<MissionTaskPushFrontline>() is not { } task) continue;
                float left = task.nextAvailableConquerTime - Time.time;
                if (float.IsFinite(left) && left > 0 && task.securedPercentage == 0)
                    saved.locked.Add(new Entry(i, objective.GetTaskPosition(), left));
            }
        }
        catch (Exception ex) { Plugin.Warn("Frontline capture delay unavailable. " + ex.Message); }
        return saved;
    }

    internal void Apply(BattleManager battle, Action<string> note)
    {
        foreach (var saved in locked)
        {
            try
            {
                var targets = battle.currentPhase?.objectives;
                var objective = targets != null && saved.Index < targets.Length ? targets[saved.Index] : null;
                if (!objective || objective.missionTask?.TryCast<MissionTaskPushFrontline>() is not { } task)
                {
                    note("Frontline target no longer matches. Retained native state.");
                    continue;
                }
                var live = objective.GetTaskPosition();
                if (!SameMapPoint(saved.Position, live))
                {
                    note($"Frontline target no longer matches. Saved={GunInterop.Location(saved.Position)} live={GunInterop.Location(live)}. Retained native state.");
                    continue;
                }
                float now = Time.time;
                if (task.securedPercentage != 0f || !(task.nextAvailableConquerTime <= now))
                {
                    note("Frontline capture or delay already active. Retained native state.");
                    continue;
                }
                float max = MissionTaskPushFrontline.conquerTimeDelay;
                if (!float.IsFinite(max) || max <= 0) continue;
                task.ResetTask();
                // Never reuse another scene's clock.
                if (saved.Seconds < max)
                    task.nextAvailableConquerTime = Math.Min(task.nextAvailableConquerTime, now + saved.Seconds);
                // During a lockout the native completion getter reports the
                // remaining fraction. On reload the first objective update can
                // run in the reset frame, while that fraction still reads 1.
                // Keep the restored lock just below full scale. At a rounding
                // midpoint, subtraction can absorb the first float step.
                // Leave real capture progress and subsequent transitions alone.
                if (task.securedPercentage == 0f && task.nextAvailableConquerTime > now &&
                    task.GetTaskCompletationPercentage() >= 1f)
                {
                    float deadline = Math.Min(task.nextAvailableConquerTime, now + max);
                    deadline = MathF.BitDecrement(deadline);
                    if (deadline - now >= max) deadline = MathF.BitDecrement(deadline);
                    task.nextAvailableConquerTime = Math.Max(now, deadline);
                    note(FormattableString.Invariant($"Frontline startup lock indicator={task.GetTaskCompletationPercentage():R} remaining={task.nextAvailableConquerTime - now:R}"));
                }
                note($"Restored frontline capture delay at {GunInterop.Location(live)}. Saved={GunInterop.Location(saved.Position)} {Describe(task)}");
            }
            catch (Exception ex) { note("Could not restore frontline delay. " + ex.Message); }
        }
    }
}
