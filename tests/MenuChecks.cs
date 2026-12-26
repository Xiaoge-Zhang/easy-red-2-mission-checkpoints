using System;
using UnityEngine;
using UnityEngine.UI;

internal static partial class Simulation
{
    private static GameObject panel, resultsCanvas, nextMatch, switchFaction;
    private static int redeployClicks;
    private static readonly ER2MissionCheckpoints.CheckpointDriver uiDriver = new(IntPtr.Zero);

    // Reproduce ER2 2.1.2's manually positioned top-right pause rows.
    private static GameObject Row(string name, float y, bool enabled)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(panel.transform, false);
        obj.transform.anchorMin = obj.transform.anchorMax = new Vector2(1, 1);
        obj.transform.anchoredPosition = new Vector2(-147, y);
        obj.transform.sizeDelta = new Vector2(250, 40);
        obj.SetActive(enabled);
        return obj;
    }

    private static void CreateMenus()
    {
        Pause.Paused = false;
        redeployClicks = 0;
        panel = new GameObject("PausePanel");
        var redeploy = Row("Surrender", -50, true);
        var button = redeploy.AddComponent<Button>();
        button.onClick.AddListener((Action)(() => redeployClicks++));
        var caption = new GameObject("Text");
        caption.transform.SetParent(redeploy.transform, false);
        caption.AddComponent<LocalizationManager>();
        var text = caption.AddComponent<Text>();
        text.fontSize = 14;
        text.resizeTextForBestFit = true;
        text.text = "REDEPLOY";
        nextMatch = Row("NextMatch", -100, false);
        switchFaction = Row("SwitchFaction", -150, false);
        var bottom = Row("Resume", 100, true).transform;
        bottom.anchorMin = bottom.anchorMax = new Vector2(1, 0);
        Pause.instance = new Pause { pauseMenu = panel, respawnButton = redeploy };
        panel.SetActive(false);

        resultsCanvas = new GameObject("HUD");
        resultsCanvas.AddComponent<Canvas>();
        var end = BattleManager.endBattleGUI = new EndBattleGUI();
        end.gameObject.transform.SetParent(resultsCanvas.transform, false);
        end.resoultText = end.gameObject.AddComponent<Text>();
        end.gameObject.SetActive(false);
    }

    private static void OpenPause()
    {
        Pause.Paused = true;
        panel.SetActive(true);
    }

    private static Button RetryControl() => MenuControl("Mission Checkpoints Retry");
    private static Button RestartControl() => MenuControl("Mission Checkpoints Restart");

    private static Button MenuControl(string name)
    {
        var root = BattleManager.isBattleEnded ? resultsCanvas : panel;
        var row = root.transform.Find(name);
        return row ? row.GetComponentInChildren<Button>(true) : null;
    }

    private static bool NoMenuActions() => !RetryControl() && !RestartControl();

    private static bool RestartOnlyEnabled() =>
        RetryControl() && RetryControl().gameObject.activeInHierarchy && !RetryControl().interactable &&
        RestartControl() && RestartControl().gameObject.activeInHierarchy && RestartControl().interactable;

    private static void MenuChecks()
    {
        Begin(); Initialize(); OpenPause(); uiDriver.LateUpdate();
        Check(RestartOnlyEnabled(), "First phase shows both pause controls with only Restart enabled");
        RetryControl().onClick.Invoke();
        Check(match.Loads == 0, "Disabled checkpoint cannot load the mission");
        RestartControl().onClick.Invoke();
        Check(match.Loads == 1 && !Pause.Paused && redeployClicks == 0 && NoMenuActions(),
              "Restart works before a checkpoint exists");

        Begin(); Initialize(); Advance(); OpenPause();
        for (int i = 0; i < 10; i++) uiDriver.LateUpdate();
        var original = Pause.instance.respawnButton;
        var retry = RetryControl();
        var restart = RestartControl();
        var row = retry.GetComponent<RectTransform>();
        var restartRow = restart.GetComponent<RectTransform>();
        var sourceLabel = original.GetComponentInChildren<Text>(true);
        var caption = retry.GetComponentInChildren<Text>(true);
        var restartCaption = restart.GetComponentInChildren<Text>(true);
        Check(panel.transform.childCount == 6 && retry.interactable && restart.interactable, "Exactly two pause actions after repeated updates");
        Check(row.GetSiblingIndex() == original.transform.GetSiblingIndex() + 1 &&
              row.anchoredPosition.x == -147 && row.anchoredPosition.y == -100, "Below native Redeploy");
        Check(restartRow.GetSiblingIndex() == row.GetSiblingIndex() + 1 &&
              restartRow.anchoredPosition.x == -147 && restartRow.anchoredPosition.y == -150, "Restart follows Retry");
        Check(row.rect.width == 250 && row.rect.height == 40 && caption.font == sourceLabel.font &&
              caption.fontSize == sourceLabel.fontSize && caption.resizeTextForBestFit == sourceLabel.resizeTextForBestFit,
              "Native rectangle, font, size and best fit retained");
        Check(restartRow.rect.width == 250 && restartRow.rect.height == 40 && restartCaption.font == sourceLabel.font &&
              restartCaption.fontSize == sourceLabel.fontSize && restartCaption.resizeTextForBestFit == sourceLabel.resizeTextForBestFit,
              "Restart retains the same native styling");
        Check(caption.text == "RETRY LAST CHECKPOINT" && restartCaption.text == "RESTART MISSION" && sourceLabel.text == "REDEPLOY" &&
              sourceLabel.GetComponent<LocalizationManager>().enabled &&
              !caption.GetComponent<LocalizationManager>().enabled &&
              !restartCaption.GetComponent<LocalizationManager>().enabled, "Separate localized captions");
        Language.currentlanguage = Languages.ChineseSimplified;
        uiDriver.LateUpdate();
        Check(caption.text == "从检查点重试" && restartCaption.text == "重新开始任务", "Simplified Chinese actions");
        Language.currentlanguage = Languages.ChineseTraditional;
        uiDriver.LateUpdate();
        Check(caption.text == "從檢查點重試" && restartCaption.text == "重新開始任務", "Traditional Chinese actions");
        nextMatch.SetActive(true); uiDriver.LateUpdate();
        Check(row.anchoredPosition.y == -150 && restartRow.anchoredPosition.y == -200 &&
              nextMatch.transform.anchoredPosition.y == -100, "Avoid Next Match");
        switchFaction.SetActive(true); uiDriver.LateUpdate();
        Check(row.anchoredPosition.y == -200 && restartRow.anchoredPosition.y == -250 &&
              switchFaction.transform.anchoredPosition.y == -150, "Avoid Switch Faction");
        nextMatch.SetActive(false); uiDriver.LateUpdate();
        Check(row.anchoredPosition.y == -100 && restartRow.anchoredPosition.y == -200,
              "Use the two available rows around an occupied slot");
        switchFaction.SetActive(false);
        original.SetActive(false); uiDriver.LateUpdate();
        Check(row.anchoredPosition.y == -50 && restartRow.anchoredPosition.y == -100, "Use empty slot when no redeploy row exists");
        var artillery = Row("Artillery Redeploy", -50, true);
        artillery.transform.SetSiblingIndex(1);
        uiDriver.LateUpdate();
        Check(row.GetSiblingIndex() == 2 && restartRow.GetSiblingIndex() == 3 && row.anchoredPosition.y == -100 &&
              restartRow.anchoredPosition.y == -150 && artillery.transform.anchoredPosition.y == -50,
              "Follow Artillery Crew's late insertion without touching it");
        var oldEvent = retry.onClick;
        var oldRestart = restart.onClick;
        Pause.Paused = false; panel.SetActive(false);
        uiDriver.LateUpdate();
        Check(NoMenuActions() && !retry && !restart && artillery && panel.transform.childCount == 5, "Remove only mod buttons on unpause");
        OpenPause(); uiDriver.LateUpdate();
        oldEvent.Invoke(); oldRestart.Invoke();
        Check(match.Loads == 0, "Closed menu event cannot reload");
        original.GetComponent<Button>().onClick.Invoke();
        Check(redeployClicks == 1 && match.Loads == 0, "Original action still intact");
        var retryEvent = RetryControl().onClick;
        var restartEvent = RestartControl().onClick;
        retryEvent.Invoke(); retryEvent.Invoke(); restartEvent.Invoke();
        Check(match.Loads == 1 && redeployClicks == 1 && NoMenuActions(), "Single retry without inherited Surrender");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 1, "Stale Restart cannot override paused Retry");

        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        retryEvent = RetryControl().onClick;
        restartEvent = RestartControl().onClick;
        restartEvent.Invoke(); restartEvent.Invoke(); retryEvent.Invoke();
        Check(match.Loads == 1 && redeployClicks == 0 && NoMenuActions(), "Single restart without inherited Surrender");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0, "Stale Retry cannot override paused Restart");

        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        retryEvent = RetryControl().onClick;
        restartEvent = RestartControl().onClick;
        match.isMultiplayer = true;
        retryEvent.Invoke(); restartEvent.Invoke(); uiDriver.LateUpdate();
        Check(match.Loads == 0 && NoMenuActions(), "Reject network change between display and click");
        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        Advance(); RetryControl().onClick.Invoke();
        Check(match.Loads == 0, "Stale button cannot retry a different phase");
        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        retryEvent = RetryControl().onClick;
        restartEvent = RestartControl().onClick;
        Pause.Paused = false;
        retryEvent.Invoke(); restartEvent.Invoke();
        Check(match.Loads == 0, "Reject a click after pause ends");
        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        End("Axis"); uiDriver.LateUpdate();
        Check(!panel.transform.Find("Mission Checkpoints Retry") && !panel.transform.Find("Mission Checkpoints Restart") &&
              RetryControl().interactable && RestartControl().interactable && resultsCanvas.transform.childCount == 3,
              "Switch cleanly from pause to results");
        var resultButton = RetryControl();
        var resultRestart = RestartControl();
        var resultRect = resultButton.GetComponent<RectTransform>();
        var restartRect = resultRestart.GetComponent<RectTransform>();
        Check(resultRect.anchorMin.x == .5f && resultRect.anchorMin.y == 0 &&
              resultRect.anchoredPosition.x == -130 && resultRect.anchoredPosition.y == 70 &&
              restartRect.anchorMin.x == .5f && restartRect.anchorMin.y == 0 &&
              restartRect.anchoredPosition.x == 130 && restartRect.anchoredPosition.y == 70,
              "Defeat controls side by side on stationary canvas");
        resultButton.onClick.Invoke(); resultButton.onClick.Invoke(); resultRestart.onClick.Invoke(); uiDriver.LateUpdate();
        Check(!resultButton.interactable && !resultRestart.interactable &&
              resultButton.GetComponentInChildren<Text>(true).text == "RETRY QUEUED" &&
              match.Loads == 0 && redeployClicks == 0, "Show queued status and wait for results to finish");
        Check(!ER2MissionCheckpoints.GameBridge.BeforeMenu() && match.Loads == 1, "Defeat action performs one reload");
        Check(NoMenuActions() && !resultButton && !resultRestart, "Remove both buttons before leaving the results canvas");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 1, "Competing Restart cannot override queued Retry");

        Begin(); Initialize(); End("Axis"); uiDriver.LateUpdate();
        Check(RestartOnlyEnabled(), "First phase defeat still allows Restart");
        Begin(); Initialize(); Advance(); End("Axis"); uiDriver.LateUpdate();
        resultButton = RetryControl();
        resultRestart = RestartControl();
        resultRestart.onClick.Invoke(); resultRestart.onClick.Invoke(); resultButton.onClick.Invoke(); uiDriver.LateUpdate();
        Check(!resultButton.interactable && !resultRestart.interactable &&
              resultRestart.GetComponentInChildren<Text>(true).text == "RESTART QUEUED" &&
              match.Loads == 0 && redeployClicks == 0, "Show queued full restart and wait for results to finish");
        Check(!ER2MissionCheckpoints.GameBridge.BeforeMenu() && match.Loads == 1 && NoMenuActions(),
              "One full restart at the menu boundary");
        CreateBattle(); Initialize();
        Check(battle.currentPhaseNum == 0, "Competing Retry cannot override queued Restart");
        Begin(); Initialize(); Advance(); End("Allies"); uiDriver.LateUpdate();
        Check(NoMenuActions(), "No victory buttons");
        Begin(); Initialize(); Advance(); OpenPause(); uiDriver.LateUpdate();
        var liveSource = Pause.instance.respawnButton;
        uiDriver.OnDisable();
        Check(NoMenuActions() && liveSource && liveSource == Pause.instance.respawnButton && liveSource.activeInHierarchy,
              "Driver cleanup removes only its own buttons");
    }
}
