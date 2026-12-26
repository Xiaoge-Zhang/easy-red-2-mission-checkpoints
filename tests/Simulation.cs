using System;
using System.IO;
using BepInEx.Logging;
using ER2MissionCheckpoints;
using HarmonyLib;
using MissionEditorBattleData;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

internal static partial class Simulation
{
    private const string Forest = "ME_Anzio Rework_o5307412";
    private const string Station = "ME_Cassino_17v248tj";
    private const string Flyover = "ME_Anzio Rework_6734urxm";
    private const string Airfield = "ME_Roi Namur Tuah_q6l34y68";
    private const string EasternNamur = "ME_Roi Namur Tuah_2odcfr73";
    private static int nextId, assertions;
    private static MatchData match;
    private static BattleManager battle;
    private static MissionEditorBattle mission;
    private static CampaignTreeVanillaStreamingBattleData source;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label + Environment.NewLine + string.Join(Environment.NewLine, ManualLogSource.Lines));
        assertions++;
    }

    private static void Begin(string file = Forest)
    {
        GameBridge.Reset();
        GunFixture.Reset();
        ManualLogSource.Lines.Clear();
        Application.isFocused = true;
        Pause.Paused = PlayerGUI.IsChatOpen = MiniMapGUI.MiniMapOpened = false;
        ResourcesManager.Text = ResourcesManager.IsMainMenu = ResourcesManager.isLoadingScene = false;
        PhotonNetwork.InRoom = PhotonNetwork.OfflineMode = false;
        BattleManager.PlayerFaction = "Allies";
        RespawnPanel.Requests = 0;
        RespawnPanel.ThrowOnEnable = MultiPageSelection.MultiPageSelectionMenu.Open = false;
        Time.realtimeSinceStartupAsDouble = 1;
        Language.currentlanguage = Languages.English;
        PlayerGUI.Last = "";
        source = new() { filename = file };
        match = MatchData.data = new MatchData();
        match.battles.Add(new MatchBattle { battle_reference = source });
        CreateBattle();
    }

    private static void CreateBattle(string id = "anzio_forest", int count = 5)
    {
        Lua_Globals.Values.Clear();
        Lua_API.BridgeCalls.Clear();
        Lua_API.Dead = 0;
        CreateMenus();
        BattleManager.isBattleEnded = ResourcesManager.isLoadingScene = false;
        PlayerController.currentController = new();
        PlayerGUI.Selecting = RespawnPanel.GUIenabled = RespawnPanel.InRespawningView = false;
        RespawnPanel.IsFactionSelectionOpen = false;
        RespawnPanel.instance = new();
        battle = BattleManager.instance = new() { Id = ++nextId, phases = new BattlePhase[count] };
        battle.battleData.battle_id = id;
        battle.battleData.invadersTickets = 122;
        mission = new();
        for (int i = 0; i < count; ++i)
        {
            mission.vphases.Add(i);
            battle.phases[i] = new BattlePhase();
        }
        match.loadedBattle = mission;
    }

    private static void Initialize()
    {
        GameBridge.AfterUnpack(mission, battle);
        battle.spawnsInitialized = true;
        GameBridge.AfterPhase(battle, battle.currentPhaseNum);
        GameBridge.BeforePhaseScript(battle);
    }

    private static void Advance()
    {
        battle.currentPhaseNum++;
        battle.remainingConquersToMatchEnd--;
        GameBridge.AfterPhase(battle, battle.currentPhaseNum);
    }

    private static void Press(bool full = false)
    {
        if (!BattleManager.isBattleEnded && !ResourcesManager.isLoadingScene) OpenPause();
        GameBridge.Tick();
        GameBridge.UpdateRetryControl();
        var button = full ? RestartControl() : RetryControl();
        if (button && button.interactable) button.onClick.Invoke();
    }

    private static bool End(string winner, bool forced = false)
    {
        GameBridge.BeforeResult(battle, winner, ref forced);
        BattleManager.isBattleEnded = true;
        Pause.Paused = false;
        Pause.instance.pauseMenu.SetActive(false);
        BattleManager.endBattleGUI.gameObject.SetActive(true);
        // The native single-battle results coroutine has already cleared this.
        match.loadedBattle = null;
        return forced;
    }

    private static void RestartFlow()
    {
        Begin();
        Initialize();
        Press();
        Check(match.Loads == 0 && RetryControl() && !RetryControl().interactable, "Disabled before a transition");
        Advance();
        Check(PlayerGUI.Last.Contains("2/5"), "First advance");
        Advance();
        Check(PlayerGUI.Last.Contains("3/5"), "Latest checkpoint wins");
        int messages = ManualLogSource.Lines.Count;
        GameBridge.AfterPhase(battle, 2);
        Check(messages == ManualLogSource.Lines.Count, "Duplicate phase ignored");
        battle.battleData.invadersTickets = 11;
        Pause.Paused = true;
        Press();
        Press();
        Check(match.Loads == 1 && match.loadedBattle == null && !Pause.Paused, "One clean load from pause");
        Check(mission.startPhase == 0 && battle.currentPhaseNum == 2, "Old definition and scene left alone");
        BattleManager.instance = null;
        GameBridge.Tick();
        CreateBattle();
        Initialize();
        Check(battle.currentPhaseNum == 2 && mission.startPhase == 0, "Phase three without changing the mission");
        Check(battle.remainingConquersToMatchEnd == 998, "Native counter preserved");
        Check(battle.battleData.invadersTickets == 122, "No ticket injection");
        Check(PlayerGUI.Last.Contains("restored"), "Restore confirmed via phase callback");
        Press();
        CreateBattle();
        Initialize();
        Check(battle.currentPhaseNum == 2 && match.Loads == 2, "Same checkpoint reusable");
        Advance();
        Advance();
        Press();
        CreateBattle();
        Initialize();
        Check(battle.currentPhaseNum == 4, "Final phase still playable");
        Check(End("Allies"), "Practice completion uses forced-end path");
        Press();
        Check(GameBridge.BeforeMenu() && match.Loads == 3, "Victory cannot redirect");
        CreateBattle();
        Initialize();
        Check(battle.currentPhaseNum == 0 && !End("Allies"), "Ordinary launch and completion unaffected");
    }

    private static void DefeatFlow()
    {
        Begin(Station);
        CreateBattle("cas_railway");
        battle.phases[1].objectives = new MissionObjective[2];
        Initialize();
        Advance();
        Check(!End("Axis"), "Ordinary defeat unchanged");
        BattleManager.PlayerFaction = "Unknown";
        Press();
        Press();
        Check(match.Loads == 0 && PlayerGUI.Last.Contains("queued"), "Wait for results animation");
        Check(!GameBridge.BeforeMenu() && match.Loads == 1, "Redirect exactly at menu boundary");
        CreateBattle("cas_railway");
        battle.phases[1].objectives = new MissionObjective[2];
        Initialize();
        Check(battle.currentPhaseNum == 1 && battle.phases[1].objectives.Length == 2, "Railway phase restored");
        GameBridge.CheckDeployment();
        Check(BattleManager.PlayerFaction == "Allies" && RespawnPanel.Requests == 1, "Defeat preserves side and requests deployment");
        End("Axis");
        Press();
        Check(!GameBridge.BeforeMenu() && match.Loads == 2, "Retry after repeated defeat");
        Begin(); Initialize(); Advance(); End("Axis");
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "No request returns to menu");
        Begin(); Initialize(); Advance(); End("Axis", true); Press();
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "Surrender uses normal menu");
        Begin(); Initialize(); Advance(); End("Axis"); Press(); match.isMultiplayer = true;
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "Revalidate queue at menu");
        Begin(); Initialize(); Advance(); End("Axis"); Press(); match.ThrowOnLoad = true;
        Check(GameBridge.BeforeMenu() && match.Loads == 1, "Menu remains available on loader failure");
    }

    private static void WholeMissionFlow()
    {
        Begin(); Initialize(); End("Axis");
        BattleManager.PlayerFaction = "Unknown";
        Press(full: true);
        Check(!GameBridge.BeforeMenu() && match.Loads == 1, "Phase-one defeat restarts once without a checkpoint");
        CreateBattle(); Initialize(); GameBridge.CheckDeployment();
        Check(battle.currentPhaseNum == 0 && RespawnPanel.Requests == 0 && BattleManager.PlayerFaction == "Unknown",
              "Normal first phase uses the game's deployment flow");
        Check(!End("Allies"), "Full restart leaves victory processing alone");

        Retry(); Advance();
        battle.remainingConquersToMatchEnd = 12;
        Press(full: true);
        Check(match.Loads == 2 && !Pause.Paused && match.loadedBattle == null, "Full restart from a practice run");
        CreateBattle();
        battle.remainingConquersToMatchEnd = 73;
        Initialize(); GameBridge.CheckDeployment(); Press();
        Check(battle.currentPhaseNum == 0 && battle.remainingConquersToMatchEnd == 73 &&
              RespawnPanel.Requests == 0 && !RetryControl().interactable && match.Loads == 2,
              "Whole mission clears old phase, counter and deployment request");
        Check(!End("Allies"), "Practice guard ends after a successful full restart");

        Begin(); Initialize(); Advance(); Advance();
        var cache = match.loadedBattle;
        var map = match.loadMapData;
        match.IgnoreLoad = true;
        Press(full: true);
        Check(Pause.Paused && match.loadedBattle == cache && match.loadMapData == map,
              "Rejected full restart rolls back the old mission");
        match.IgnoreLoad = false;
        Press(); CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 2, "Rejected restart preserves the usable checkpoint");
        match.ThrowOnLoad = true;
        Press(full: true);
        Check(End("Allies"), "Rejected full restart cannot give credit to practice play");

        Begin(); Initialize(); Advance(); End("Axis"); Press(full: true);
        match.ThrowOnLoad = true;
        Check(GameBridge.BeforeMenu() && match.Loads == 1, "Full restart failure permits normal menu exit");
        Begin(); Initialize(); End("Axis"); Press(full: true);
        source.filename = Station;
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "Changed source cancels a queued full restart");
        Begin(); Initialize(); End("Axis"); Press(full: true);
        Time.realtimeSinceStartupAsDouble += 121;
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "Expired restart cannot redirect a later exit");
        Begin(); Initialize(); End("Axis");
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "No click after first phase defeat preserves menu exit");
        Begin(); Initialize(); Advance(); End("Axis", true); Press(full: true);
        Check(NoMenuActions() && GameBridge.BeforeMenu() && match.Loads == 0, "No forced-end restart");
    }

    private static void Campaign()
    {
        match.playType = MatchData.MissionsPlayType.FullCampaign;
        while (match.battles.Count < 6) match.battles.Add(new MatchBattle { battle_reference = source });
        match.currentBattleId = 3;
    }

    private static void CampaignFlow()
    {
        // The six-slot Pacific session that prototype 3 excluded. Use the
        // installed mission's actual script directory and both phase stubs.
        Begin(Airfield); Campaign(); CreateBattle("roi_airfield"); Initialize();
        OpenPause(); uiDriver.LateUpdate();
        Check(RestartControl() && RestartControl().interactable && RetryControl() && !RetryControl().interactable,
              "Airfield Assault accepts empty Lua files and shows phase-one controls");
        Advance(); uiDriver.LateUpdate();
        Check(RestartControl().interactable && RetryControl().interactable,
              "Airfield Assault enables both actions after the first phase");
        End("Axis"); uiDriver.LateUpdate();
        Check(RestartControl().interactable && RetryControl().interactable,
              "Airfield Assault defeat offers both options");
        Press(); match.StartBattleLoading(); CreateBattle("roi_airfield"); Initialize();
        Check(match.Loads == 1 && battle.currentPhaseNum == 1, "Roi-Namur phase retry during full campaign");
        Press(full: true); CreateBattle("roi_airfield"); Initialize();
        Check(match.Loads == 2 && battle.currentPhaseNum == 0 && !End("Allies"),
              "Roi-Namur restart returns to first phase with normal completion");

        Begin(); Campaign(); Initialize(); Advance(); Advance();
        var slot = match.CurrentBattle;
        Press();
        Check(match.Loads == 1 && match.CurrentBattle == slot && match.currentBattleId == 3,
              "Esc retries the selected campaign mission");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 2, "Campaign pause retry restores the phase");
        Press(full: true); CreateBattle(); Initialize();
        Check(match.Loads == 2 && match.CurrentBattle == slot && battle.currentPhaseNum == 0 &&
              !End("Allies"), "Restart Mission keeps the campaign slot and normal win processing");

        Begin(); Campaign(); Initialize(); Advance(); End("Axis");
        BattleManager.PlayerFaction = "Unknown";
        Press(); Press(full: true);
        Check(match.Loads == 0, "Defeat selection waits for native campaign scene change");
        match.StartBattleLoading(); // ER2 calls this directly after a campaign loss.
        BattleManager.instance = null;
        GameBridge.Tick(); CreateBattle(); Initialize();
        Check(match.Loads == 1 && battle.currentPhaseNum == 1 && BattleManager.PlayerFaction == "Allies",
              "Campaign defeat consumes the native reload once and restores side");
        Check(End("Allies"), "Campaign checkpoint win uses the same practice guard");

        Begin(); Campaign(); Initialize(); Advance(); End("Axis"); Press(full: true);
        match.StartBattleLoading(); CreateBattle(); Initialize(); Press();
        Check(match.Loads == 1 && battle.currentPhaseNum == 0 && !RetryControl().interactable &&
              !End("Allies"), "Campaign defeat restart is an ordinary native reload");
        Begin(); Campaign(); Initialize(); Advance(); End("Axis");
        match.StartBattleLoading(); CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0 && !End("Allies"), "Untouched campaign results retain default flow");
        Begin(); Campaign(); Initialize(); Advance(); End("Axis"); Press();
        match.currentBattleId++;
        match.StartBattleLoading(); CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0 && !End("Allies"), "Never apply a checkpoint to the next slot, even for the same file");
        Begin(); Campaign(); Initialize(); Advance(); End("Axis"); Press();
        Check(GameBridge.BeforeMenu() && match.Loads == 0, "Leaving a campaign cancels a queued retry");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0, "No campaign retry survives menu exit");
    }

    private static void Exclude(string name, Action mutate)
    {
        Begin(); mutate(); Initialize(); Advance(); Press(); Press(full: true);
        Check(match.Loads == 0 && NoMenuActions() && !End("Allies"), "Ineligible: " + name);
    }

    private static void Eligibility()
    {
        Exclude("network", () => match.isMultiplayer = true);
        Exclude("online room", () => PhotonNetwork.InRoom = true);
        Exclude("editor test", () => match.editorAction = MatchData.EditorAction.TestingMission);
        Exclude("preview", () => battle.isPreview = true);
        Exclude("tutorial", () => battle.Tutorial = true);
        Exclude("playlist", () => match.battles.Add(new()));
        Exclude("ordered playlist", () => match.playType = MatchData.MissionsPlayType.MultiSelectOrdered);
        Exclude("campaign outside list", () => { Campaign(); match.currentBattleId = 6; });
        Exclude("campaign negative index", () => { Campaign(); match.currentBattleId = -1; });
        Exclude("campaign online", () => { Campaign(); match.isMultiplayer = true; });
        Exclude("campaign unsupported game mode", () => { Campaign(); battle.battleData.gameMode = (GameMode)99; });
        Exclude("workshop", () => match.IsVanillaMission = false);
        Exclude("unrelated source", () => match.CurrentBattle.battle_reference = new Handle());
        Exclude("cache mismatch", () => match.loadedBattle = new Handle());
        Exclude("unknown mode", () => battle.battleData.gameMode = (GameMode)99);
        Exclude("nested source", () => source.filename = "../" + Forest);
        Exclude("missing source", () => source.filename = "Missing");
        Exclude("empty ID", () => battle.battleData.battle_id = "");
        Exclude("inconsistent authored start", () => mission.startPhase = 2);
        Exclude("invalid index", () => match.currentBattleId = 100);
        Exclude("incomplete load", () => mission.vphases.Clear());
        Begin();
        PhotonNetwork.InRoom = PhotonNetwork.OfflineMode = true;
        Initialize(); Advance(); Press();
        Check(match.Loads == 1, "Photon offline mode is solo");
    }

    private static void Interrupted(string name, Action mutate)
    {
        Begin(); Initialize(); Advance(); Press(); CreateBattle(); mutate(); Initialize();
        Check(battle.currentPhaseNum == 0 && !End("Allies"), "Discard request: " + name);
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0, "No stale retry after " + name);
    }

    private static void Interruptions()
    {
        Interrupted("new slot", () => match.battles[0] = new() { battle_reference = source });
        Interrupted("new match", () => match.Pointer = (IntPtr)(-10));
        Interrupted("play type changed", () => match.playType = MatchData.MissionsPlayType.FullCampaign);
        Interrupted("new battle", () => battle.battleData.battle_id = "cas_railway");
        Interrupted("new file", () => source.filename = Station);
        Interrupted("missing phase", () => CreateBattle(count: 2));
        Interrupted("empty objectives", () => battle.phases[1].objectives = Array.Empty<MissionObjective>());
        Interrupted("same scene instance", () => battle.Id--);
        Interrupted("timeout", () => Time.realtimeSinceStartupAsDouble += 121);
        Interrupted("network change", () => match.isMultiplayer = true);
        Interrupted("abandoned load", () => { ResourcesManager.IsMainMenu = true; GameBridge.Tick(); });
        Interrupted("failed unpack", () => GameBridge.AfterUnpack(mission, null));
        Begin(); Initialize(); Advance();
        var map = match.loadMapData;
        Pause.Paused = match.ThrowOnLoad = true;
        Press();
        Check(Pause.Paused && match.loadedBattle == mission && match.loadMapData == map, "Rollback on exception");
        match.ThrowOnLoad = false;
        match.IgnoreLoad = true;
        Press();
        Check(Pause.Paused && match.loadedBattle == mission && match.loadMapData == map, "Rollback on rejected load");
        match.IgnoreLoad = false;
        Press(); CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 1, "Retry after rejected load");
        Begin(); Initialize(); Advance();
        battle.currentPhaseNum = 4;
        GameBridge.AfterPhase(battle, 4);
        Press();
        Check(match.Loads == 0, "Reject discontinuous phases");
        Begin(); Initialize(); Advance(); Press(); CreateBattle(); Initialize();
        battle.currentPhaseNum = 4;
        GameBridge.AfterPhase(battle, 4);
        Press();
        Check(match.Loads == 1 && End("Allies"), "Invalid phase cannot convert practice into campaign progress");
        Begin(); Initialize(); Advance(); Press(); CreateBattle(); Initialize();
        GameBridge.Fail("simulated callback", new Exception());
        Check(End("Allies"), "Practice guard survives errors");
        CreateBattle();
        Check(!End("Allies"), "Practice guard limited to its own battle instance");
        Retry(); PhotonNetwork.InRoom = true; GameBridge.Tick(); PhotonNetwork.InRoom = false;
        Check(End("Allies"), "Temporary room change cannot turn practice into normal play");
        Retry(); BattleManager.instance = null; GameBridge.Tick(); BattleManager.instance = battle;
        Check(End("Allies"), "Transient missing battle keeps the original practice guard");
        Retry(); uiDriver.OnDisable();
        Check(End("Allies"), "Temporarily disabling the UI cannot grant practice credit");
    }

    private static void InputChecks()
    {
        Begin(); Initialize();
        Language.currentlanguage = Languages.ChineseSimplified;
        Advance();
        Check(PlayerGUI.Last.Contains("已记录"), "Localized notification");
        GameBridge.UpdateRetryControl();
        Check(!RetryControl(), "No gameplay button outside the menu");
        MiniMapGUI.MiniMapOpened = true; Press(); MiniMapGUI.MiniMapOpened = false;
        PlayerGUI.IsChatOpen = true; Press(); PlayerGUI.IsChatOpen = false;
        ResourcesManager.Text = true; Press(); ResourcesManager.Text = false;
        ResourcesManager.isLoadingScene = true; Press(); ResourcesManager.isLoadingScene = false;
        Application.isFocused = false; Press(); Application.isFocused = true;
        Check(match.Loads == 0, "Blocked menu input");
        Press();
        Check(match.Loads == 1, "Retry by clicking the pause menu control");
    }

    private static void Retry()
    {
        Begin(); Initialize(); Advance(); Press(); CreateBattle(); Initialize();
    }

    private static void DeploymentFlow()
    {
        var driver = new CheckpointDriver(IntPtr.Zero);
        Begin(); Initialize(); driver.LateUpdate(); Advance(); driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "No interference with ordinary play");
        BattleManager.PlayerFaction = "Axis";
        Pause.Paused = true;
        Press(); CreateBattle();
        BattleManager.PlayerFaction = "Unknown";
        GameBridge.AfterUnpack(mission, battle);
        driver.LateUpdate();
        Check(BattleManager.PlayerFaction == "Axis" && RespawnPanel.Requests == 0, "Side restored before phase confirmation");
        GameBridge.AfterPhase(battle, battle.currentPhaseNum);
        driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "Wait for phase spawns");
        battle.spawnsInitialized = true;
        ResourcesManager.isLoadingScene = true; driver.LateUpdate(); ResourcesManager.isLoadingScene = false;
        Pause.Paused = true; driver.LateUpdate(); Pause.Paused = false;
        RespawnPanel.instance = null; driver.LateUpdate(); RespawnPanel.instance = new();
        RespawnPanel.instance.intro_gui.activeInHierarchy = true; driver.LateUpdate();
        RespawnPanel.instance.intro_gui.activeInHierarchy = false;
        MultiPageSelection.MultiPageSelectionMenu.Open = true; driver.LateUpdate();
        MultiPageSelection.MultiPageSelectionMenu.Open = false;
        PlayerController.currentController = null; driver.LateUpdate(); PlayerController.currentController = new();
        RespawnPanel.InRespawningView = true; driver.LateUpdate(); RespawnPanel.InRespawningView = false;
        Check(RespawnPanel.Requests == 0, "Wait for interface and clear screen");
        PlayerGUI.Selecting = true;
        driver.LateUpdate();
        Check(RespawnPanel.Requests == 1 && !PlayerGUI.Selecting && !RespawnPanel.IsFactionSelectionOpen,
              "Return to the full deployment list from squad selection");
        for (int n = 0; n < 8; ++n) driver.LateUpdate();
        Check(RespawnPanel.Requests == 1 && !ManualLogSource.Lines.Exists(s => s.Contains("Deployment ready")),
              "GUIenabled alone does not prove visibility or cause repeated opens");
        RespawnPanel.instance.spawnPanel.gameObject.activeInHierarchy = true;
        driver.LateUpdate();
        Check(ManualLogSource.Lines.Exists(s => s.Contains("Deployment ready for Axis, phase 2")), "Visible panel acknowledged");
        RespawnPanel.GUIenabled = false;
        RespawnPanel.instance.spawnPanel.gameObject.activeInHierarchy = false;
        driver.LateUpdate();
        Check(RespawnPanel.Requests == 1, "No second open after choosing a spawn");

        Retry();
        RespawnPanel.GUIenabled = RespawnPanel.instance.spawnPanel.gameObject.activeInHierarchy = true;
        driver.LateUpdate();
        RespawnPanel.GUIenabled = false; driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "Native panel wins without refresh");
        Retry(); BattleManager.PlayerFaction = "Unknown";
        RespawnPanel.GUIenabled = RespawnPanel.IsFactionSelectionOpen = true;
        driver.LateUpdate();
        Check(RespawnPanel.Requests == 1 && BattleManager.PlayerFaction == "Allies" && !RespawnPanel.IsFactionSelectionOpen,
              "Recover a late faction reset without choosing a soldier");
        RespawnPanel.InRespawningView = true; driver.LateUpdate();
        RespawnPanel.InRespawningView = false; driver.LateUpdate();
        Check(RespawnPanel.Requests == 1, "Do not reopen when a spawn is in progress");
        Retry(); PlayerController.currentController.Controlling = true; driver.LateUpdate();
        PlayerController.currentController.Controlling = false; driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "Do not take control from a player who already spawned");
        Retry(); Advance(); driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "No late opens after further phase advance");
        Retry(); End("Axis"); driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "No late opens after result");
        Retry(); PhotonNetwork.InRoom = true; driver.LateUpdate(); PhotonNetwork.InRoom = false; driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "Cancel permanently on network entry");
        Retry(); match.battles[0] = new() { battle_reference = source }; driver.LateUpdate();
        Check(RespawnPanel.Requests == 0, "Validate match slot before showing menu");
        Retry(); BattleManager.PlayerFaction = "Axis"; driver.LateUpdate();
        Check(RespawnPanel.Requests == 0 && BattleManager.PlayerFaction == "Axis", "Do not reverse a faction switch");
        Retry(); RespawnPanel.instance = null; driver.LateUpdate(); Time.realtimeSinceStartupAsDouble += 46;
        RespawnPanel.instance = new(); driver.LateUpdate();
        Check(RespawnPanel.Requests == 0 && ManualLogSource.Lines.Exists(s => s.Contains("could not confirm deployment")),
              "Bounded wait and clear timeout");
        Retry(); RespawnPanel.ThrowOnEnable = true; driver.LateUpdate(); driver.LateUpdate();
        Check(RespawnPanel.Requests == 1 && End("Allies"), "UI error isolated from practice guard");
        Begin(); Initialize(); Advance(); BattleManager.PlayerFaction = "Unknown"; Press();
        Check(match.Loads == 0, "Avoid retry with an unknown faction");
        Begin(); Initialize(); Advance(); Press(); CreateBattle("different_mission");
        BattleManager.PlayerFaction = "Unknown"; Initialize(); driver.LateUpdate();
        Check(RespawnPanel.Requests == 0 && BattleManager.PlayerFaction == "Unknown", "No faction or menu leak on mismatch");
    }

    public static void Main(string[] args)
    {
        Application.streamingAssetsPath = args[0];
        foreach (string file in new[] { Forest, Station, Flyover, Airfield, EasternNamur })
            Check(File.Exists(Path.Combine(args[0], "Missions", file, file + ".mer2")), "Missing fixture " + file);
        Harmony.FailAt = 3;
        new Plugin().Load();
        Check(!Plugin.Active && Harmony.Patches == 0, "Partial hook cleanup");
        Harmony.FailAt = 8;
        var limited = new Plugin();
        limited.Config.Bind("General", "Diagnostics", false, "").Value = true;
        limited.Load();
        Check(Plugin.Active && !Plugin.RestoreGuns && !Plugin.RestoreVehicles && Plugin.Diagnostics, "No gun or vehicle creation if cleanup protection fails");
        limited.Unload();
        Harmony.FailAt = 0;
        var configured = new Plugin();
        configured.Config.Bind("General", "Diagnostics", false, "").Value = true;
        configured.Load();
        Check(Plugin.Active && Plugin.Diagnostics, "An existing Diagnostics=true setting enables comparison reports");
        configured.Unload();
        var plugin = new Plugin();
        plugin.Load();
        Check(Plugin.Active && Harmony.Patches == 8, "Plugin startup");
        Check(!Plugin.Diagnostics, "A fresh configuration leaves diagnostic reports off");
        Check(Plugin.RestoreGuns && Plugin.RestoreVehicles && Plugin.RestoreEquipment &&
              Plugin.RestoreTickets && Plugin.RestoreFrontlineDelay,
              "A fresh configuration keeps all gameplay restoration features enabled");
        var diagnostics = Path.Combine(BepInEx.Paths.BepInExRootPath, "MissionCheckpoints", "Diagnostics");
        int ReportCount() => Directory.Exists(diagnostics) ? Directory.GetFiles(diagnostics, "*.tsv").Length : 0;
        int previousReports = ReportCount();
        RestartFlow();
        DefeatFlow();
        WholeMissionFlow();
        Check(ReportCount() == previousReports, "Default retries, defeats and full restarts write no comparison files");
        CampaignFlow();
        Eligibility();
        Interruptions();
        InputChecks();
        MenuChecks();
        DeploymentFlow();
        ScriptChecks();
        CampaignChecks(args[1]);
        GunChecks();
        TicketChecks();
        CrewChecks();
        EquipmentChecks();
        VehicleChecks();
        TankDeploymentChecks();
        FollowUpChecks();
        NorthChecks();
        RestartReportChecks();
        KwajCrewChecks();
        FrontlineDelayChecks();
        HoldingLineChecks();
        MachineGunChecks();
        EarlyTicketChecks();
        Check(plugin.Unload() && !Plugin.Active && Harmony.Patches == 0, "Plugin shutdown");
        Console.WriteLine($"PASS: {assertions} assertions. Simulated ER2 callbacks, no Unity process.");
    }
}
