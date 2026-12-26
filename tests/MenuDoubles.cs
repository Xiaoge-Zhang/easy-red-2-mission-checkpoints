// Test-only subset of the Unity hierarchy, clone semantics and button events.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public sealed class LocalizationManager : Component { public bool enabled = true; }
public sealed class EndBattleGUI : UnityEngine.Object
{
    public GameObject gameObject = new();
    public UnityEngine.UI.Text resoultText;
}

namespace UnityEngine
{
    public class Object
    {
        private bool destroyed;
        public string name;
        public static implicit operator bool(Object obj) => obj != null && !obj.destroyed;
        public static void Destroy(Object obj)
        {
            if (!obj) return;
            if (obj is GameObject go) go.TearDown();
            obj.destroyed = true;
        }
        public static void DestroyImmediate(Object obj) => Destroy(obj);
        public static GameObject Instantiate(GameObject source) => source.Copy(null);
        public static GameObject Instantiate(GameObject source, Transform parent, bool keepWorld) => source.Copy(parent);
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public T GetComponentInChildren<T>(bool inactive = false) where T : Component =>
            gameObject.GetComponentInChildren<T>(inactive);
        public T[] GetComponentsInChildren<T>(bool inactive = false) where T : Component =>
            gameObject.GetComponentsInChildren<T>(inactive);
        internal virtual Component Copy() => (Component)MemberwiseClone();
    }

    public class GameObject : Object
    {
        private readonly List<Component> parts = new();
        public readonly RectTransform transform;
        public bool activeSelf { get; private set; } = true;
        public bool activeInHierarchy
        {
            get => this && activeSelf && (!transform.parent || transform.parent.gameObject.activeInHierarchy);
            set => SetActive(value);
        }
        public GameObject(string label = "") { name = label; transform = AddComponent<RectTransform>(); }
        public void SetActive(bool active) => activeSelf = active;
        private T Attach<T>(T part) where T : Component
        {
            part.gameObject = this;
            parts.Add(part);
            return part;
        }
        public T AddComponent<T>() where T : Component, new() => Attach(new T());
        public T GetComponent<T>() where T : Component => parts.Find(p => p && p is T) as T;
        public T GetComponentInChildren<T>(bool inactive = false) where T : Component =>
            Array.Find(GetComponentsInChildren<T>(inactive), value => value);
        public T[] GetComponentsInChildren<T>(bool inactive = false) where T : Component
        {
            var result = new List<T>();
            foreach (var part in parts) if (part && part is T item) result.Add(item);
            foreach (var child in transform.children)
                if (inactive || child.gameObject.activeInHierarchy)
                    result.AddRange(child.gameObject.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
        internal GameObject Copy(Transform parent)
        {
            var go = new GameObject(name + "(Clone)");
            go.SetActive(activeSelf);
            go.transform.SetParent(parent, false);
            go.transform.CopyLayout(transform);
            foreach (var part in parts)
                if (part && part != transform) go.Attach(part.Copy());
            foreach (var child in transform.children) child.gameObject.Copy(go.transform).name = child.gameObject.name;
            return go;
        }
        internal void TearDown()
        {
            SetActive(false);
            transform.SetParent(null);
            foreach (var child in transform.children.ToArray()) Destroy(child.gameObject);
            foreach (var part in parts) Destroy(part);
        }
    }

    public class Transform : Component
    {
        internal readonly List<Transform> children = new();
        public new string name { get => gameObject.name; set => gameObject.name = value; }
        public Transform parent { get; private set; }
        public int childCount => children.Count;
        public Transform GetChild(int index) => children[index];
        public Transform Find(string label) => children.Find(t => t.name == label);
        public void SetParent(Transform owner, bool keepWorld = true)
        {
            parent?.children.Remove(this);
            parent = owner;
            owner?.children.Add(this);
        }
        public int GetSiblingIndex() => parent?.children.IndexOf(this) ?? 0;
        public void SetSiblingIndex(int index)
        {
            if (!parent) return;
            parent.children.Remove(this);
            parent.children.Insert(Math.Clamp(index, 0, parent.childCount), this);
        }
        public void SetAsLastSibling() => SetSiblingIndex(int.MaxValue);
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => default;
        public static Vector2 one => new(1, 1);
    }
    public readonly record struct Rect(float width, float height, float pivotY = 0)
    {
        public float yMin => -height * pivotY;
        public float yMax => yMin + height;
    }
    public class RectTransform : Transform
    {
        public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta = new(300, 44);
        public Rect rect => new(sizeDelta.x, sizeDelta.y, pivot.y);
        internal void CopyLayout(RectTransform source)
        {
            anchorMin = source.anchorMin; anchorMax = source.anchorMax; pivot = source.pivot;
            anchoredPosition = source.anchoredPosition; sizeDelta = source.sizeDelta;
        }
    }
    public class Canvas : Component { public Canvas rootCanvas { get; set; } public Canvas() { rootCanvas = this; } }
    public class Font : Object { }
    public class Sprite : Object { }
    public readonly record struct Color(float r, float g, float b, float a)
    {
        public static Color white => new(1, 1, 1, 1);
    }
    public enum CursorLockMode { None, Locked, Confined }
    public static class Cursor { public static bool visible; public static CursorLockMode lockState; }
}

namespace UnityEngine.Events
{
    public sealed class UnityAction
    {
        private Action action;
        public static implicit operator UnityAction(Action action) => new() { action = action };
        public void Invoke() => action();
    }
}
namespace UnityEngine.UI
{
    public class Image : Component
    {
        public Sprite sprite;
        public bool preserveAspect;
    }
    public class Text : Component
    {
        public string text = "";
        public Color color;
        public Font font = new();
        public int fontSize = 22;
        public bool resizeTextForBestFit;
        public float preferredWidth = 180;
        public RectTransform rectTransform => gameObject.transform;
        private Canvas assigned;
        public Canvas canvas
        {
            get
            {
                if (assigned) return assigned;
                for (var t = transform; t; t = t.parent)
                    if (t.GetComponent<Canvas>() is Canvas found) return found;
                return null;
            }
            set => assigned = value;
        }
    }
    public class Button : Component
    {
        public sealed class ButtonClickedEvent
        {
            private readonly List<UnityAction> listeners = new();
            private readonly List<UnityAction> persistent = new();
            public void AddListener(UnityAction action) => listeners.Add(action);
            public void RemoveListener(UnityAction action) => listeners.Remove(action);
            public void RemoveAllListeners() => listeners.Clear();
            public void Invoke()
            {
                foreach (var action in persistent.ToArray()) action.Invoke();
                foreach (var action in listeners.ToArray()) action.Invoke();
            }
            // Treat fixture listeners as inspector-bound, so only replacing the
            // event removes the original Redeploy action from a cloned button.
            internal ButtonClickedEvent Copy()
            {
                var copy = new ButtonClickedEvent();
                copy.persistent.AddRange(persistent);
                copy.persistent.AddRange(listeners);
                return copy;
            }
        }
        public bool enabled = true, interactable = true;
        public ButtonClickedEvent onClick = new();
        internal override Component Copy()
        {
            var button = (Button)base.Copy();
            button.onClick = onClick.Copy();
            return button;
        }
    }
}
