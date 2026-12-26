using System;
namespace ER2MissionCheckpoints;

// The live reader is compiled and checked against the installed IL2CPP API.
// The simulation supplies deterministic readings for comparison tests.
internal static class BattleReadings
{
    internal static void Capture(BattleManager battle, Action<string, string, string> add)
    {
        add("tickets", "invaders", $"remaining={battle.battleData.GetRemainingInvaderTickets()} budget={battle.battleData.invadersTickets} override={BattleManager.overrideTickets}");
        add("counts", "conquests_remaining", battle.remainingConquersToMatchEnd.ToString());
        var objectives = battle.currentPhase.objectives;
        for (int i = 0; i < objectives.Length; i++)
        {
            var objective = objectives[i];
            if (objective?.missionTask is MissionTaskPushFrontline task)
                add("objective", FrontlineDelay.ReportKey(battle.currentPhaseNum, i),
                    $"{FrontlineDelay.Describe(task)} position={GunInterop.Location(objective.GetTaskPosition())}");
        }
    }
}
