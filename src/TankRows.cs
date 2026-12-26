using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ER2MissionCheckpoints;

// Append only our own controls to the deployment scroll area. ER2 owns the
// spawn list, native expanded loadouts, and every actual control transfer.
internal sealed class TankRows
{
    internal readonly record struct Option(Vehicle Tank, int Seat, int SoldierId, bool Expanded);
    private sealed record Row(Option Option, RectTransform Rect, Button Button, UnityAction Press);
    private readonly List<Row> rows = new();
    private RectTransform content;
    private int generation;
    private float initialHeight, appliedHeight;

    internal bool Attached(RespawnPanel panel) => panel && content &&
        generation == RespawnPanel.build_generation && panel.contentPanel == content;

    internal void Attach(RespawnPanel panel)
    {
        content = panel.contentPanel.GetComponent<RectTransform>();
        if (!content) throw new InvalidOperationException("Unknown deployment panel.");
        generation = RespawnPanel.build_generation;
        initialHeight = appliedHeight = content.sizeDelta.y;
    }

    internal void Draw(RespawnPanel panel, List<Option> choices, bool busy, Action<Option> click)
    {
        for (int i = 0; i < choices.Count; ++i)
        {
            if (i < rows.Count && (rows[i].Option != choices[i] || !rows[i].Rect ||
                rows[i].Rect.parent != content || !rows[i].Button)) Trim(i);
            if (i == rows.Count) rows.Add(Create(panel.respawnButtonPrefab, choices[i], click));
            if (rows[i].Button.interactable == busy) rows[i].Button.interactable = !busy;
        }
        Trim(choices.Count);
        if (Math.Abs(content.sizeDelta.y - appliedHeight) > .01f) initialHeight = content.sizeDelta.y;
        if (rows.Count == 0) { Height(initialHeight); return; }

        // Artillery Crew lays out its rows in Update. Measure them here in
        // LateUpdate without changing sibling indices or the scroll offset.
        float bottom = 0;
        for (int i = 0; i < content.childCount; i++)
        {
            var child = content.GetChild(i);
            if (!child.gameObject.activeSelf || !child.GetComponent<Button>() ||
                child.name.StartsWith("CheckpointTank_", StringComparison.Ordinal)) continue;
            var rect = child.GetComponent<RectTransform>();
            if (rect) bottom = Math.Max(bottom, -rect.anchoredPosition.y - rect.rect.yMin);
        }
        float first = RespawnPanel.GetSquadButtonY(0, -1, 0);
        float gap = Math.Max(0, first - RespawnPanel.GetSquadButtonY(1, -1, 0) - rows[0].Rect.rect.height);
        foreach (var row in rows)
        {
            var rt = row.Rect;
            float y = bottom > 0 ? -bottom - gap - rt.rect.yMax : first;
            if (Math.Abs(rt.anchoredPosition.y - y) > .01f)
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
            bottom = -y - rt.rect.yMin;
        }
        Height(Math.Max(initialHeight, bottom + gap));
    }

    private static string Caption(Option option)
    {
        if (option.Seat < 0)
        {
            string title = Language.currentlanguage switch
            {
                Languages.ChineseSimplified => "幸存坦克",
                Languages.ChineseTraditional => "倖存戰車",
                _ => "Surviving tank"
            };
            return (option.Expanded ? "−  " : "+  ") + title + "  " + option.Tank.name_id;
        }
        string key = option.Tank.GetSeatRoleLocalizationKey(option.Seat);
        string role = string.IsNullOrWhiteSpace(key) ? null : Language.GetText(key);
        return $"    {option.Seat + 1}   " + (string.IsNullOrWhiteSpace(role) ? option.Tank.name_id : role);
    }

    private Row Create(GameObject template, Option option, Action<Option> click)
    {
        var clone = Object.Instantiate(template);
        try
        {
            clone.SetActive(false);
            clone.name = "CheckpointTank_" + option.Tank.GetInstanceID() +
                (option.Seat < 0 ? "" : "_" + option.Seat);
            var rect = clone.GetComponent<RectTransform>();
            var text = clone.GetComponentInChildren<Text>(true);
            var button = clone.GetComponent<Button>();
            if (!rect || !button || !text) throw new InvalidOperationException("Unknown deployment button.");
            // Removing runtime listeners alone leaves the prefab's Press event.
            button.onClick = new Button.ButtonClickedEvent();
            var native = clone.GetComponent<RespawnButton>();
            if (native) Object.DestroyImmediate(native);
            foreach (var localization in clone.GetComponentsInChildren<LocalizationManager>(true))
                if (localization) localization.enabled = false;
            var image = clone.transform.Find("Image")?.GetComponent<Image>();
            if (image)
            {
                var sprite = option.Seat < 0 ? null : option.Tank.GetSeatSprite(option.Seat);
                image.sprite = sprite ? sprite : option.Tank.GetSpawnIcon();
                image.preserveAspect = true;
            }
            text.text = Caption(option);
            text.color = Color.white;
            text.resizeTextForBestFit = true;
            Action press = () =>
            {
                if (button && button.interactable && clone && clone.activeInHierarchy && rect.parent == content)
                    click(option);
            };
            UnityAction listener = press;
            button.onClick.AddListener(listener);
            button.enabled = true;
            rect.SetParent(content, false);
            clone.SetActive(true);
            return new(option, rect, button, listener);
        }
        catch { Object.Destroy(clone); throw; }
    }

    private void Height(float height)
    {
        var size = content.sizeDelta;
        if (Math.Abs(size.y - height) > .01f) content.sizeDelta = new Vector2(size.x, height);
        appliedHeight = height;
    }

    private void Trim(int keep)
    {
        while (rows.Count > keep)
        {
            var row = rows[^1];
            rows.RemoveAt(rows.Count - 1);
            if (row.Button) row.Button.onClick.RemoveListener(row.Press);
            if (!row.Rect) continue;
            row.Rect.gameObject.SetActive(false);
            row.Rect.SetParent(null, false);
            Object.Destroy(row.Rect.gameObject);
        }
    }

    internal void Clear()
    {
        Trim(0);
        if (content && Math.Abs(content.sizeDelta.y - appliedHeight) < .01f) Height(initialHeight);
        content = null;
    }
}
