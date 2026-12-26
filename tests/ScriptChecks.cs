using System;
using ER2MissionCheckpoints;
using UnityEngine;
using MoonSharp.Interpreter;

internal static partial class Simulation
{
    private static void ScriptChecks()
    {
        Begin("ME_Budapest_8bud0kz4"); CreateBattle("bp_attila"); Initialize();
        Lua_Globals.set(DynValue.NewNumber(8), "hour");
        Lua_Globals.set(DynValue.NewNumber(45), "minute");
        Advance();
        Lua_Globals.set(DynValue.NewNumber(57), "minute");
        Press(); CreateBattle("bp_attila"); Initialize();
        Check(Lua_Globals.get("hour").Number == 8 && Lua_Globals.get("minute").Number == 45,
              "Restore the clock at the phase boundary");
        Lua_Globals.set(DynValue.NewNumber(46), "minute");
        GameBridge.BeforePhaseScript(battle);
        Check(Lua_Globals.get("minute").Number == 46, "Do not overwrite later Lua state");
        Press(full: true); CreateBattle("bp_attila"); Initialize();
        Check(Lua_Globals.Values.Count == 0, "A fresh mission carries no clock state");

        void Defense()
        {
            CreateBattle("bp_pearl");
            battle.battleData.gameMode = GameMode.Custom;
            foreach (var phase in battle.phases) phase.objectives = Array.Empty<MissionObjective>();
            Initialize();
        }
        Begin("ME_Budapest_81gjc76q"); Defense();
        Vector3 position = new(13, 20, 17);
        GameBridge.RecordBridge(position, 15f, false);
        GameBridge.RecordBridge(position, 15f, false);
        GameBridge.RecordBridge(new Vector3(1, 3, 6), 15f, true);
        Lua_Globals.set(DynValue.NewNumber(20), "wave_bonus_tickets");
        Lua_Globals.set(DynValue.NewNumber(13), "drained_tickets");
        Lua_Globals.set(DynValue.NewNumber(3), "defenders_dead_at_battle_start");
        Lua_API.Dead = 8;
        Advance(); Advance(); Advance();
        Lua_API.Dead = 25;
        Advance(); // This is a resolved outcome, not a playable wave.
        Press(); Defense();
        Check(battle.currentPhaseNum == 3 && Lua_Globals.get("drained_tickets").Number == 18 &&
              Lua_Globals.get("wave_bonus_tickets").Number == 20, "Play the last wave with earlier losses counted once");
        GameBridge.BeforePhaseScript(battle);
        Check(Lua_API.BridgeCalls.Count == 1 && Lua_API.BridgeCalls[0] == position,
              "Reapply only the original non-damaging bridge closure once");
        Press(); Defense();
        Check(Lua_API.BridgeCalls.Count == 1 && Lua_Globals.get("drained_tickets").Number == 18,
              "Repeated retries keep the same scripted state");
        Press(full: true); Defense();
        Check(Lua_API.BridgeCalls.Count == 0 && Lua_Globals.Values.Count == 0, "Full restart uses only native scripts");

        Begin(EasternNamur); CreateBattle("roi_east_namur", 4); Initialize();
        Check(GameBridge.AllowScriptAchievement("roi_namur_explosion"), "Ordinary play permits the scripted achievement");
        Advance(); Advance(); Advance(); Press(); CreateBattle("roi_east_namur", 4); Initialize();
        Check(!GameBridge.AllowScriptAchievement("roi_namur_explosion") && GameBridge.AllowScriptAchievement("other"),
              "Practice does not replay the Eastern Namur achievement");
        Press(full: true); CreateBattle("roi_east_namur", 4); Initialize();
        Check(GameBridge.AllowScriptAchievement("roi_namur_explosion"), "Whole mission resets practice checks");

        void Push()
        {
            CreateBattle("awakening_sarviz", 6);
            battle.battleData.gameMode = GameMode.PushTheFrontline;
            mission.startPhase = battle.currentPhaseNum = 2;
            GameBridge.AfterUnpack(mission, battle);
            battle.remainingConquersToMatchEnd = 7; // ER2 Start runs after Unpack.
            GameBridge.AfterPhase(battle, battle.currentPhaseNum);
            GameBridge.BeforePhaseScript(battle);
        }
        Begin("ME_Balaton_zm33x585"); Push();
        Check(!Lua_Globals.has("skip_first_phase"), "Initial Push is free to run its opening skip");
        Advance();
        battle.currentPhaseNum = 2;
        battle.remainingConquersToMatchEnd = 0;
        GameBridge.AfterPhase(battle, 2);
        Press(); Push();
        Check(battle.currentPhaseNum == 2 && battle.remainingConquersToMatchEnd == 0 &&
              Lua_Globals.get("skip_first_phase").Boolean, "Preserve zero counter and prevent a repeated opening skip");
        Press(full: true); Push();
        Check(battle.remainingConquersToMatchEnd == 7 && !Lua_Globals.has("skip_first_phase"), "Restart resets Push");
    }
}
