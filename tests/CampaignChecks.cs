using System;
using System.IO;
using ER2MissionCheckpoints;

internal static partial class Simulation
{
    // The TSV comes from CampaignInventory.py. Mission metadata and paths are
    // real, while the UI, callbacks, campaign queue and loader are simulated.
    private static void CampaignChecks(string tsvPath)
    {
        var rows = File.ReadAllLines(tsvPath);
        Check(rows.Length > 0, "Empty mission inventory");
        int excluded = 0, restartOnly = 0, checkpoints = 0, transitions = 0;
        foreach (string row in rows)
        {
            var fields = row.Split('\t');
            Check(fields.Length == 7, "Unexpected inventory row: " + row);
            string file = fields[0], id = fields[1];
            GameMode mode = fields[2] switch
            {
                "1" => GameMode.Operation,
                "2" => GameMode.PushTheFrontline,
                "3" => GameMode.Custom,
                _ => throw new InvalidDataException("Unknown mission mode for " + file)
            };
            int count = int.Parse(fields[3]), start = int.Parse(fields[4]);
            int[] objectives = Array.ConvertAll(fields[6].Split(','), int.Parse);
            Check(objectives.Length == count, "Unexpected objective counts for " + file);
            bool tutorial = id.StartsWith("tutorial_", StringComparison.Ordinal);
            bool skip = tutorial || file.Contains('/');
            if (skip) excluded++;
            else if (count == 1) restartOnly++;
            else checkpoints++;
            foreach (bool campaign in new[] { false, true })
            {
                try
                {
                    transitions += ExerciseMission(file, id, mode, count, start, objectives, tutorial, skip, campaign);
                }
                catch (Exception ex)
                {
                    throw new Exception($"Inventory failure in {file} ({mode}, campaign={campaign})", ex);
                }
            }
        }
        Console.WriteLine($"Inventory: {rows.Length} definitions in Single and Full Campaign. " +
            $"{checkpoints} multi-phase, {restartOnly} restart only, {excluded} excluded. " +
            $"{transitions} simulated transitions checked from both menus.");
    }

    private static int ExerciseMission(string file, string id, GameMode mode, int count, int start,
                                      int[] objectives, bool tutorial, bool skip, bool campaign)
    {
        Begin(file);
        if (campaign) Campaign();
        var slot = match.CurrentBattle;
        bool checkpoint = false;
        int transitions = 0;

        void Load()
        {
            CreateBattle(id, count);
            mission.startPhase = battle.currentPhaseNum = start;
            battle.battleData.gameMode = mode;
            battle.Tutorial = tutorial;
            for (int i = 0; i < count; i++) battle.phases[i].objectives = new MissionObjective[objectives[i]];
            Initialize();
        }

        void CheckActions()
        {
            GameBridge.UpdateRetryControl();
            if (skip) Check(NoMenuActions(), "No controls in a tutorial or nested orphan");
            else Check(RestartControl() && RestartControl().interactable && RetryControl() &&
                       RetryControl().interactable == checkpoint, "Incorrect restart choices");
        }

        void Reload(bool full, bool defeat)
        {
            int expected = full ? start : battle.currentPhaseNum;
            int loads = match.Loads;
            if (defeat) End("Axis");
            else OpenPause();
            CheckActions();
            if (defeat) BattleManager.PlayerFaction = "Unknown";
            Press(full);
            if (defeat)
            {
                Check(match.Loads == loads && PlayerGUI.Last.Contains("queued"), "Wait for results");
                if (campaign) match.StartBattleLoading();
                else Check(!GameBridge.BeforeMenu(), "Redirect Single results");
            }
            Check(match.Loads == loads + 1 && match.CurrentBattle == slot, "Exactly one same-slot load");
            Load();
            Check(battle.currentPhaseNum == expected && mission.startPhase == start,
                  $"Expected phase index {expected} with authored start {start}");
            // A checkpoint retains the selected faction. Normal play uses
            // the game's own deployment, so simulate picking a faction.
            if (full) BattleManager.PlayerFaction = "Allies";
            else Check(BattleManager.PlayerFaction == "Allies", "Restored player faction");
            checkpoint = !full;
        }

        void Transition(int step)
        {
            battle.currentPhaseNum += step;
            battle.remainingConquersToMatchEnd--;
            GameBridge.AfterPhase(battle, battle.currentPhaseNum);
            checkpoint = true;
            Reload(full: false, defeat: false);
            Reload(full: false, defeat: true);
            transitions++;
        }

        Load();
        if (skip)
        {
            OpenPause();
            CheckActions();
            End("Axis");
            CheckActions();
            return 0;
        }
        Reload(full: true, defeat: false);
        Reload(full: true, defeat: true);
        if (mode == GameMode.PushTheFrontline)
        {
            // Push may retreat to index 0 and cross the authored starting
            // phase again. Cover both directions across every adjacent pair.
            for (int i = start; i > 0; i--) Transition(-1);
            for (int i = 1; i < count; i++) Transition(1);
            for (int i = count - 1; i > start; i--) Transition(-1);
        }
        else
        {
            // The fifth phase of five-phase scripted defenses is an outcome
            // sequence, not a playable stage.
            int limit = mode == GameMode.Custom && count == 5 ? count - 1 : count;
            for (int i = start + 1; i < limit; i++) Transition(1);
        }
        Reload(full: true, defeat: true);
        OpenPause();
        CheckActions();
        Check(!End("Allies"), "Fresh full restart clears the practice guard");
        return transitions;
    }
}
