using System;

namespace ER2MissionCheckpoints;

// Only managed data survives a reload. The two pointers are equality tokens
// for the current match and its selected slot, never dereferenced or saved.
internal readonly record struct MissionKey(IntPtr Match, IntPtr Slot, int SlotIndex, bool Campaign,
                                           string File, string BattleId, int Count, GameMode Mode, int Start)
{
    internal bool Frontline => Mode == GameMode.PushTheFrontline;
    internal bool Defense => Mode == GameMode.Custom && Count > 1;
    // The ending in these two missions only presents an outcome decided
    // by the preceding waves. Retry the last playable wave instead.
    internal bool Epilogue(int phase) => Defense && phase == 4 &&
        BattleId is "bp_pearl" or "shng_warehouse";
}
internal readonly record struct Checkpoint(MissionKey Mission, int Phase, int ConquersRemaining,
    ScriptState Scripts = null, PhaseInventory Inventory = null)
{
    internal bool Fits(MissionKey target) =>
        Mission == target && Phase >= 0 && Phase < target.Count && target.Count > 1 && ConquersRemaining >= 0 &&
        (target.Frontline || Phase > target.Start) && !target.Epilogue(Phase);
}

internal enum RestartChoice { Checkpoint, Mission }

// Full restart passes read-only comparison data. No checkpoint can be
// applied unless Point is set by Retry Last Checkpoint.
internal readonly record struct PendingReload(MissionKey Mission, Checkpoint? Point, int PreviousInstance,
                                              string Faction, double Expires, OpeningBaseline Opening = null,
                                              CheckpointReport RestartReport = null)
{
    internal bool Accepts(MissionKey target, int newInstance, double now) =>
        now < Expires && PreviousInstance != newInstance && Mission == target &&
        (!Point.HasValue || Point.Value.Fits(target));
}

internal sealed class BattleRun
{
    internal readonly MissionKey Mission;
    internal readonly int Instance;
    internal readonly bool Resumed;
    internal OpeningBaseline Opening;
    internal CheckpointReport RestartReport;
    internal string ResultFile;
    internal Checkpoint? Latest { get; private set; }
    internal int CurrentPhase { get; private set; }
    internal bool RestoreScripts;
    internal readonly System.Collections.Generic.List<UnityEngine.Vector3> Bridges = new();
    internal readonly System.Collections.Generic.HashSet<int> EarlierPhases = new();
    // Unity IDs are local to this battle, never carried across a scene change.
    internal readonly System.Collections.Generic.Dictionary<int, VehicleOrigin> Recreated = new();
    // Live IDs for this scene only. Includes natural phase changes as well as retries.
    internal readonly System.Collections.Generic.Dictionary<int, VehicleOrigin> Tanks = new();
    internal readonly System.Collections.Generic.HashSet<int> PlayerSpawners = new();
    internal readonly System.Collections.Generic.Dictionary<int, CrewRestore.RestoredCrew> RestoredCrews = new();
    internal readonly System.Collections.Generic.HashSet<int> NativeMatches = new();
    internal readonly System.Collections.Generic.HashSet<int> ReservedSlots = new();
    internal void SaveState(ScriptState state, PhaseInventory inventory)
    {
        if (Latest is Checkpoint saved) Latest = saved with { Scripts = state, Inventory = inventory };
    }
    internal bool Confirmed { get; private set; }
    internal string DefeatedFaction { get; set; }
    internal bool Defeated => DefeatedFaction != null;
    internal RestartChoice? Queued { get; set; }
    internal RetryDeployment Deployment { get; set; }

    internal BattleRun(MissionKey mission, int instance, Checkpoint? requested)
    {
        Mission = mission;
        Instance = instance;
        Latest = requested;
        Resumed = requested.HasValue;
        CurrentPhase = requested?.Phase ?? mission.Start;
        RestoreScripts = Resumed;
        if (requested?.Inventory?.EarlierPhases is int[] phases) EarlierPhases.UnionWith(phases);
        if (requested?.Scripts?.Bridges != null) Bridges.AddRange(requested.Value.Scripts.Bridges);
    }

    // The first phase callback also runs on an ordinary mission launch.
    // A requested phase only counts as restored once ER2 initializes it.
    internal PhaseEvent Observe(int phase, int remaining)
    {
        if (phase < 0 || phase >= Mission.Count) return PhaseEvent.Invalid;
        if (!Confirmed)
        {
            if (phase != CurrentPhase) return PhaseEvent.Invalid;
            Confirmed = true;
            return Resumed ? PhaseEvent.Restored : PhaseEvent.Initial;
        }
        if (phase == CurrentPhase) return PhaseEvent.Duplicate;
        int previous = CurrentPhase;
        CurrentPhase = phase;
        if (Mission.Epilogue(phase)) return PhaseEvent.Epilogue;
        if (!Mission.Frontline && phase != previous + 1)
        {
            Latest = null;
            return PhaseEvent.Invalid;
        }
        Latest = new Checkpoint(Mission, phase, remaining);
        EarlierPhases.Add(previous);
        return PhaseEvent.Saved;
    }
}

internal enum PhaseEvent { Initial, Duplicate, Saved, Restored, Epilogue, Invalid }
