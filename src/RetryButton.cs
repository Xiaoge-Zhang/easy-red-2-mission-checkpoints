using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ER2MissionCheckpoints;

// Own the two controls as a pair. Only the copies get new actions and text.
internal sealed class RetryMenu
{
    private readonly RetryButton retry = new(RestartChoice.Checkpoint, "Mission Checkpoints Retry");
    private readonly RetryButton restart = new(RestartChoice.Mission, "Mission Checkpoints Restart");
    private GameObject source;
    private BattleRun owner;
    private bool results, failed;
    private int phase;

    internal void Show(BattleRun current, bool defeat)
    {
        if (failed) return;
        var pause = Pause.instance;
        var template = pause ? pause.respawnButton : null;
        var parent = Parent(template, defeat);
        if (!parent) { Clear(); return; }
        int saved = current.CurrentPhase;
        if (source != template || owner != current || results != defeat || phase != saved ||
            !retry.Attached(parent) || !restart.Attached(parent))
        {
            Clear();
            source = template;
            results = defeat;
            owner = current;
            phase = saved;
            retry.Create(this, parent);
            restart.Create(this, parent);
            if (results)
            {
                // The results table animates. Keep both actions on the steady canvas.
                float offset = (retry.Rect.rect.width + 10f) / 2f;
                retry.PlaceOnResults(-offset);
                restart.PlaceOnResults(offset);
            }
        }
        if (!results) PlaceBelowRedeploy(parent);
        bool enabled = GameBridge.CanRestart(current, results);
        retry.Refresh(current.Queued, enabled && GameBridge.HasCheckpoint(current));
        restart.Refresh(current.Queued, enabled);
    }

    private static Transform Parent(GameObject template, bool defeat)
    {
        if (!template) return null;
        if (!defeat)
        {
            var pause = Pause.instance;
            return pause && pause.pauseMenu && pause.pauseMenu.activeInHierarchy &&
                   template.transform.parent && template.transform.parent.gameObject.activeInHierarchy
                ? template.transform.parent : null;
        }
        var end = BattleManager.endBattleGUI;
        if (!end || !end.gameObject.activeInHierarchy || !end.resoultText) return null;
        var canvas = end.resoultText.canvas;
        return canvas && canvas.rootCanvas ? canvas.rootCanvas.transform : null;
    }

    private void PlaceBelowRedeploy(Transform parent)
    {
        // The pause rows are positioned manually, with a 10-unit gap.
        Transform anchor = source.transform;
        if (!source.activeSelf)
        {
            var artillery = parent.Find("Artillery Redeploy");
            if (artillery && artillery.gameObject.activeSelf) anchor = artillery;
        }
        var origin = anchor.GetComponent<RectTransform>();
        if (!origin) throw new InvalidOperationException("Missing pause row rectangle.");
        var position = origin.anchoredPosition;
        float step = origin.rect.height + 10f;
        // Use the vacant first row if neither Redeploy button is visible.
        if (anchor.gameObject.activeSelf) position.y -= step;
        PlaceRow(retry.Rect, anchor, parent, ref position, step);
        PlaceRow(restart.Rect, retry.Rect, parent, ref position, step);
    }

    private void PlaceRow(RectTransform row, Transform anchor, Transform parent, ref Vector2 position, float step)
    {
        int index = row.GetSiblingIndex();
        int after = anchor.GetSiblingIndex();
        if (index > after) after++;
        if (index != after) row.SetSiblingIndex(after);
        for (int i = 0; i < parent.childCount && Occupied(parent, row, position); i++)
            position.y -= step;
        if (row.anchoredPosition.x != position.x || row.anchoredPosition.y != position.y)
            row.anchoredPosition = position;
        position.y -= step;
    }

    private bool Occupied(Transform parent, RectTransform row, Vector2 position)
    {
        // Resume, Exit and Wiki use bottom anchors. Only compare rows in
        // the same top-right stack, including Next Match and Switch Faction.
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (!child.gameObject.activeSelf) continue;
            var other = child.GetComponent<RectTransform>();
            if (!other || other == retry.Rect || other == restart.Rect ||
                other.anchorMin.x != row.anchorMin.x || other.anchorMin.y != row.anchorMin.y ||
                other.anchorMax.x != row.anchorMax.x || other.anchorMax.y != row.anchorMax.y) continue;
            var p = other.anchoredPosition;
            if (Math.Abs(p.x - position.x) < (row.rect.width + other.rect.width) * .5f &&
                Math.Abs(p.y - position.y) < (row.rect.height + other.rect.height) * .5f) return true;
        }
        return false;
    }

    private void Click(RestartChoice choice, GameObject created)
    {
        try
        {
            if (!created || !created.activeInHierarchy || !source || !Pause.instance ||
                Pause.instance.respawnButton != source || owner == null || owner.CurrentPhase != phase) return;
            var parent = Parent(source, results);
            if (!parent || !retry.Attached(parent) || !restart.Attached(parent)) return;
            var target = choice == RestartChoice.Checkpoint ? retry : restart;
            if (!target.Accepts(created)) return;

            // Lock both actions immediately, including during a synchronous scene change.
            retry.Disable();
            restart.Disable();
            if (GameBridge.RequestRetry(owner, results, choice) && !results) Clear();
        }
        catch (Exception ex) { Fault(ex); }
    }

    internal void Fault(Exception ex)
    {
        Clear();
        failed = true;
        Plugin.Warn("Restart controls unavailable for this menu. " + ex);
    }

    internal void Clear()
    {
        failed = false;
        retry.Clear();
        restart.Clear();
        owner = null;
        source = null;
    }

    private sealed class RetryButton
    {
        private readonly RestartChoice choice;
        private readonly string name;
        private GameObject copy;
        private Button button;
        private Text label;
        private UnityAction listener;
        internal RectTransform Rect { get; private set; }

        internal RetryButton(RestartChoice choice, string name)
        {
            this.choice = choice;
            this.name = name;
        }

        internal bool Attached(Transform parent) => copy && button && label && Rect && Rect.parent == parent;
        internal bool Accepts(GameObject clicked) => clicked == copy && button.interactable;
        internal void Disable() => button.interactable = false;

        internal void Create(RetryMenu menu, Transform parent)
        {
            copy = Object.Instantiate(menu.source, parent, false);
            copy.SetActive(false);
            copy.name = name;
            Rect = copy.GetComponent<RectTransform>();
            button = copy.GetComponentInChildren<Button>(true);
            label = copy.GetComponentInChildren<Text>(true);
            if (!Rect || !button || !label) throw new InvalidOperationException("Unrecognized Redeploy control.");
            // Removing runtime listeners alone would keep the serialized Surrender action.
            button.onClick = new Button.ButtonClickedEvent();
            foreach (var localization in copy.GetComponentsInChildren<LocalizationManager>(true))
                if (localization) localization.enabled = false;
            var created = copy;
            Action press = () => menu.Click(choice, created);
            listener = press;
            button.onClick.AddListener(listener);
            button.enabled = true;
            Disable();
            copy.SetActive(true);
        }

        internal void PlaceOnResults(float offset)
        {
            Rect.anchorMin = Rect.anchorMax = new Vector2(.5f, 0);
            Rect.pivot = new Vector2(.5f, .5f);
            Rect.anchoredPosition = new Vector2(offset, 70);
            Rect.SetAsLastSibling();
        }

        internal void Refresh(RestartChoice? queued, bool enabled)
        {
            bool selected = queued == choice;
            bool full = choice == RestartChoice.Mission;
            string caption = Language.currentlanguage switch
            {
                Languages.ChineseSimplified => full
                    ? (selected ? "已安排重新开始" : "重新开始任务")
                    : (selected ? "已安排重试" : "从检查点重试"),
                Languages.ChineseTraditional => full
                    ? (selected ? "已安排重新開始" : "重新開始任務")
                    : (selected ? "已安排重試" : "從檢查點重試"),
                _ => full
                    ? (selected ? "RESTART QUEUED" : "RESTART MISSION")
                    : (selected ? "RETRY QUEUED" : "RETRY LAST CHECKPOINT")
            };
            if (label.text != caption) label.text = caption;
            if (button.interactable != enabled) button.interactable = enabled;
        }

        internal void Clear()
        {
            if (button && listener != null) button.onClick.RemoveListener(listener);
            if (copy)
            {
                copy.SetActive(false);
                Object.Destroy(copy);
            }
            listener = null;
            button = null;
            label = null;
            Rect = null;
            copy = null;
        }
    }
}
