using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Interpreter;
using UnityEngine;

namespace ER2MissionCheckpoints;

// Read on the Unity thread at snapshot time only. The consumer gets strings,
// never live scene references, player names, Steam IDs or transient object IDs.
internal static class BattleReadings
{
    private static readonly string[] WaveKeys = {
        "TimeToSurvive", "objectives_init_phase", "wave_bonus_phase", "wave_bonus_tickets",
        "defenders_dead_at_battle_start", "drained_tickets", "wave_winner",
        "hour", "minute", "skip_first_phase", "explosion_triggered"
    };

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Position(Vector3 p) => FormattableString.Invariant($"({p.x:0.0},{p.y:0.0},{p.z:0.0})");
    private static string Id(string value) => string.IsNullOrWhiteSpace(value) ? "unknown" : value;

    internal static void Capture(BattleManager battle, Action<string, string, string> add)
    {
        void Read(string section, Action read)
        {
            try { read(); }
            catch (Exception ex) { add("read_error", section, ex.GetType().Name); }
        }

        Read("tickets", () =>
        {
            var data = battle.battleData;
            add("tickets", "invaders", $"remaining={data.GetRemainingInvaderTickets()} budget={data.invadersTickets} override={BattleManager.overrideTickets}");
            add("counts", "conquests_remaining", battle.remainingConquersToMatchEnd.ToString());
        });
        Read("invaders", () => add("counts", "invaders",
            $"alive={Lua_API.countAliveInvaders()} dead={Lua_API.countDeceasedInvaders()} prisoners={Lua_API.countPrisonersInvaders()}"));
        Read("defenders", () => add("counts", "defenders",
            $"alive={Lua_API.countAliveDefenders()} dead={Lua_API.countDeceasedDefenders()} prisoners={Lua_API.countPrisonersDefenders()}"));
        Read("phase_time", () => add("clock", "phase_seconds", Number(BattleManager.TimeSincePhaseStart())));
        Read("time_of_day", () => add("clock", "time_of_day",
            $"{Lua_API.getTimeOfDayHour():00}:{Lua_API.getTimeOfDayMinute():00}"));
        Read("script", () => Script(battle.battleData.battle_id, add));
        Read("objectives", () => Objectives(battle, add));
        Read("soldiers", () => Soldiers(add));
    }

    private static void Script(string mission, Action<string, string, string> add)
    {
        // In 2.1.2, defense scripts define their own pool. There is no
        // general defender-ticket getter. Emit an estimate only for the
        // inspected missions, and only after all three inputs are present.
        int initial = mission switch
        {
            "ij_382" => 140,
            "ij_finalcharge" => 215,
            "shng_warehouse" => 90,
            "s_tun_mareth" => 125,
            "anzio_flyover" or "awakening_defense" or "bulge_bastogne" or "bp_pearl" or
            "cas_stangelo" or "KG_stalemate" or "kwaj_defense" or "s_tun_thala" => 150,
            _ => 0
        };
        if (initial == 0 && mission is not ("bp_attila" or "s_tun_tebaga" or "s_tun_gafsa" or
            "awakening_sarviz" or "roi_east_namur")) return;
        double? bonus = null, drain = null, baseline = null;
        foreach (string key in WaveKeys)
        {
            if (!Lua_Globals.has(key)) continue;
            var value = Lua_Globals.get(key);
            if (value == null) continue;
            if (value.Type == DataType.Boolean) add("lua", key, value.Boolean.ToString());
            if (value.Type != DataType.Number || !double.IsFinite(value.Number)) continue;
            double n = value.Number;
            add("lua", key, Number(n));
            if (key == "wave_bonus_tickets") bonus = n;
            if (key == "drained_tickets") drain = n;
            if (key == "defenders_dead_at_battle_start") baseline = n;
        }

        if (initial == 0) return;
        if (!bonus.HasValue || !drain.HasValue || !baseline.HasValue)
        {
            add("tickets", "defenders_scripted", "unavailable (wave globals incomplete)");
            return;
        }
        double pool = Math.Floor(initial * Math.Pow(Lua_API.getSettingUnitCountMultiplier(), 1.25)
            * Lua_API.getSettingTicketsMultiplier());
        double deaths = Lua_API.countDeceasedDefenders() - baseline.Value;
        double remaining = Math.Max(0, pool + bonus.Value - deaths - drain.Value);
        add("tickets", "defenders_scripted", $"estimated_remaining={Number(remaining)} base={Number(pool)}");
    }

    private static void Objectives(BattleManager battle, Action<string, string, string> add)
    {
        var seen = new HashSet<IntPtr>();
        int failures = 0;
        void Record(MissionObjective objective, int nativeIndex = -1)
        {
            try
            {
                if (!objective || !seen.Add(objective.Pointer)) return;
                var task = objective.missionTask;
                var scripted = objective.TryCast<MissionObjectiveScripted>();
                var pos = task == null ? objective.transform.position : objective.GetTaskPosition();
                string key = (scripted ? "scripted " : "native ") + Position(pos);
                string info = $"active={objective.gameObject.activeInHierarchy} holder={Id(objective.holderFaction)}";
                if (task?.TryCast<MissionTaskPushFrontline>() is MissionTaskPushFrontline push)
                {
                    info += $" enabled={task.taskEnabled} " + FrontlineDelay.Describe(push);
                    if (nativeIndex >= 0 && !scripted)
                    {
                        key = FrontlineDelay.ReportKey(battle.currentPhaseNum, nativeIndex);
                        info += $" position={Position(pos)}";
                    }
                }
                else if (task != null)
                    info += $" enabled={task.taskEnabled} progress={Number(task.GetTaskCompletationPercentage())}";
                if (scripted)
                    info += $" secured={Id(scripted.securedFaction)} allies={scripted.canAttractAllies} axis={scripted.canAttractAxis}";
                else if (task?.TryCast<MissionTaskConquerArea>() is MissionTaskConquerArea area)
                    info += $" owner={Id(area.ownerFaction)}";
                add("objective", key, info);
            }
            catch (Exception) { failures++; }
        }

        var native = battle.currentPhase?.objectives;
        if (native != null)
            for (int i = 0; i < native.Length; i++) Record(native[i], i);
        var dynamicObjectives = MissionObjectiveScripted.scriptedMissionObjectives;
        int count = dynamicObjectives?.Count ?? 0;
        for (int i = 0; i < count; i++) Record(dynamicObjectives[i]);
        if (battle.battleData.gameMode == GameMode.Custom && battle.phases.Length > 1 && count == 0)
            add("read_error", "scripted objectives", "not registered at sample time");
        if (failures > 0) add("read_error", "objective", $"skipped={failures}");
    }

    private static void Soldiers(Action<string, string, string> add)
    {
        // Group by the actual squad only inside this snapshot. Across
        // reloads compare faction + roster type and retain repeated rows.
        var squads = new Dictionary<IntPtr, (string Key, List<string> Members)>();
        var seen = new HashSet<IntPtr>();
        var list = Creature.allCreatures ?? Creature.aliveCreatures;
        if (list == null) { add("read_error", "soldiers", "roster unavailable"); return; }
        int failures = 0;
        int partial = 0;
        string reason = "";
        int count = list.Count;
        for (int i = 0; i < count; i++)
        {
            try
            {
                var creature = list[i];
                if (!creature || !creature.IsAlive) continue;
                var soldier = creature.TryCast<Soldier>();
                if (!soldier || !seen.Add(soldier.Pointer)) continue;
                string side = Id(soldier.faction);
                string role = Id(soldier.loadoutNameId);
                var squad = soldier.joinedSquad;
                string code = squad == null ? "unassigned" : Id(squad.squadCode);
                string info = $"squad={code}";
                try
                {
                    info += $" pos={Position(soldier.transform.position)}";
                    var seat = soldier.currentVehicleSeat;
                    var vehicle = seat?.seatVehicle;
                    string seatLabel = seat == null ? "foot" : (vehicle ? Id(vehicle.name_id) : "unknown") + "/" + seat.seatID;
                    info += $" seat={seatLabel} hp={soldier.life_total.Value} injured={soldier.IsInjured} bleeding={soldier.isBleeding}";
                    var inventory = soldier.inventory;
                    int? items = inventory ? inventory.inventory?.items?.Count : null;
                    info += $" items={items?.ToString() ?? "unknown"}";
                }
                catch (Exception ex)
                {
                    partial++;
                    if (partial == 1) reason = ex.GetType().Name;
                    info += " partial=true";
                }
                add("soldier", side + "/" + role, info);
                if (squad == null) continue;
                if (!squads.TryGetValue(squad.Pointer, out var row))
                {
                    row = (side + "/" + code, new List<string>());
                    squads.Add(squad.Pointer, row);
                }
                row.Members.Add(role);
            }
            catch (Exception) { failures++; }
        }
        foreach (var row in squads.Values)
        {
            row.Members.Sort(StringComparer.Ordinal);
            add("squad", row.Key, $"alive={row.Members.Count} roles={string.Join(",", row.Members)}");
        }
        if (partial != 0) add("read_error", "soldier details", $"partial={partial} first={reason}");
        if (failures > 0) add("read_error", "soldier", $"skipped={failures}");
    }
}
