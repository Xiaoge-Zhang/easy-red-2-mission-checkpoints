using System;
using MoonSharp.Interpreter;
using UnityEngine;

namespace ER2MissionCheckpoints;

// Only carry specific values used across phase boundaries. Do not replay
// earlier phases or transfer any live Lua objects, timers or objective IDs.
internal sealed class ScriptState
{
    internal Vector3[] Bridges;
    private double? hour, minute, bonus, drained;

    private static double? ReadNumber(string name)
    {
        if (!Lua_Globals.has(name)) return null;
        var value = Lua_Globals.get(name);
        return value != null && value.Type == DataType.Number && double.IsFinite(value.Number)
            ? value.Number : null;
    }

    private static void SetNumber(string name, double value) =>
        Lua_Globals.set(DynValue.NewNumber(value), name);

    internal static ScriptState Capture(BattleRun run)
    {
        var state = new ScriptState { Bridges = run.Bridges.ToArray() };
        try
        {
            if (run.Mission.BattleId is "bp_attila" or "s_tun_tebaga" or "s_tun_gafsa")
            {
                state.hour = ReadNumber("hour") ?? Lua_API.getTimeOfDayHour();
                state.minute = ReadNumber("minute") ?? Lua_API.getTimeOfDayMinute();
            }
            if (run.Mission.Defense)
            {
                state.bonus = ReadNumber("wave_bonus_tickets");
                state.drained = ReadNumber("drained_tickets");
                double? initial = ReadNumber("defenders_dead_at_battle_start");
                if (initial.HasValue)
                    state.drained = (state.drained ?? 0) + Math.Max(0, Lua_API.countDeceasedDefenders() - initial.Value);
            }
        }
        catch (Exception ex) { Plugin.Warn("Incomplete phase script state. " + ex.Message); }
        return state;
    }

    internal void Restore(MissionKey mission)
    {
        // These missions read hour/minute without initializing them outside
        // phase zero. Use the authored start time if the game had no value.
        (int h, int m) = mission.BattleId switch
        {
            "bp_attila" => (6, 59), "s_tun_tebaga" => (16, 24), "s_tun_gafsa" => (4, 2),
            _ => (-1, -1)
        };
        if (h >= 0)
        {
            SetNumber("hour", hour ?? h);
            SetNumber("minute", minute ?? m);
        }
        if (mission.BattleId == "awakening_sarviz")
            Lua_Globals.set(DynValue.NewBoolean(true), "skip_first_phase");
        if (mission.Defense)
        {
            // The fresh scene has a new death counter. Carry earlier losses
            // exactly once as drain, then let defend.lua set the new baseline.
            if (bonus.HasValue) SetNumber("wave_bonus_tickets", bonus.Value);
            if (drained.HasValue) SetNumber("drained_tickets", drained.Value);
        }
    }
}

internal static partial class GameBridge
{
    // Five Budapest missions close bridges in their opening script. Observe
    // only those initial, non-unit-damaging calls and keep their positions.
    internal static void RecordBridge(Vector3 __0, float __1, bool __2)
    {
        try
        {
            if (!Plugin.Active || run == null || __2 || __1 != 15f || run.CurrentPhase != 0 ||
                run.Mission.BattleId is not ("bp_south" or "bp_school" or "bp_gellert" or "bp_castlehill" or "bp_pearl") ||
                !SameBattle(BattleManager.instance, MatchData.data) || run.Bridges.Count >= 5) return;
            if (!run.Bridges.Contains(__0)) run.Bridges.Add(__0);
        }
        catch (Exception ex) { Plugin.Warn("Bridge state unavailable. " + ex.Message); }
    }

    internal static void BeforePhaseScript(BattleManager __instance)
    {
        if (!Plugin.Active || run is not { RestoreScripts: true }) return;
        try
        {
            if (!SameBattle(__instance, MatchData.data)) return;
            run.RestoreScripts = false;
            if (run.Latest is not Checkpoint saved || __instance.currentPhaseNum != saved.Phase) return;
            saved.Scripts?.Restore(run.Mission);
            foreach (Vector3 position in run.Bridges)
                Lua_API.destroyAll(position, 15f, false);
        }
        catch (Exception ex) { Plugin.Warn("Phase script state could not be fully restored. " + ex.Message); }
    }

    // Eastern Namur awards a script achievement outside the normal victory
    // code. Do not trigger it again when replaying its finale in practice.
    internal static bool AllowScriptAchievement(string __0)
    {
        if (!Plugin.Active || __0 != "roi_namur_explosion" || !practice.HasValue) return true;
        var battle = BattleManager.instance;
        var match = MatchData.data;
        return !battle || !Offline(match) || practice != (match.Pointer, battle.GetInstanceID());
    }
}
