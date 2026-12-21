using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    // Views share one canvas and stack by sibling order; lifting a child into its own sorted
    // canvas draws it (and keeps it tappable) above later views such as a popup's dark backdrop.
    public static class CanvasLift
    {
        /// <summary>Temporarily draw only these HUD groups through the popup's camera and canvas.</summary>
        public static IDisposable IntoPopup(Transform popup, params GameObject[] targets)
            => new PopupLift(popup, targets);

        private sealed class PopupLift : IDisposable
        {
            private readonly List<Placement> _placements = new List<Placement>();
            private bool _disposed;

            public PopupLift(Transform popup, GameObject[] targets)
            {
                // Capture all sibling indices before moving the first group.
                foreach (var target in targets)
                    if (target != null) _placements.Add(new Placement(target));
                foreach (var placement in _placements) placement.Lift(popup);
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _placements.Sort((a, b) => a.Sibling.CompareTo(b.Sibling));
                foreach (var placement in _placements) placement.Restore();
            }
        }

        private sealed class Placement
        {
            private readonly RectTransform _rect;
            private readonly Transform _parent;
            public readonly int Sibling;
            private readonly Vector2 _anchorMin, _anchorMax, _pivot, _size;
            private readonly Vector3 _position, _scale;
            private readonly Quaternion _rotation;
            private readonly Transform[] _children;
            private readonly int[] _layers;

            public Placement(GameObject target)
            {
                _rect = target.GetComponent<RectTransform>();
                _parent = _rect.parent;
                Sibling = _rect.GetSiblingIndex();
                _anchorMin = _rect.anchorMin; _anchorMax = _rect.anchorMax;
                _pivot = _rect.pivot; _size = _rect.sizeDelta;
                _position = _rect.anchoredPosition3D; _scale = _rect.localScale; _rotation = _rect.localRotation;
                _children = target.GetComponentsInChildren<Transform>(true);
                _layers = new int[_children.Length];
                for (int i = 0; i < _children.Length; i++) _layers[i] = _children[i].gameObject.layer;
            }

            public void Lift(Transform popup)
            {
                _rect.SetParent(popup, true);
                _rect.SetAsLastSibling();
                foreach (var child in _children) child.gameObject.layer = popup.gameObject.layer;
            }

            public void Restore()
            {
                if (_rect == null) return;
                if (_parent == null) { UnityEngine.Object.Destroy(_rect.gameObject); return; }
                _rect.SetParent(_parent, false);
                _rect.anchorMin = _anchorMin; _rect.anchorMax = _anchorMax; _rect.pivot = _pivot;
                _rect.sizeDelta = _size; _rect.anchoredPosition3D = _position;
                _rect.localRotation = _rotation; _rect.localScale = _scale;
                _rect.SetSiblingIndex(Sibling);
                for (int i = 0; i < _children.Length; i++)
                    if (_children[i] != null) _children[i].gameObject.layer = _layers[i];
            }
        }

        public static void Set(GameObject target, bool lifted)
        {
            if (target == null)
                return;
            var canvas = target.GetComponent<Canvas>();
            if (canvas == null)
            {
                if (!lifted)
                    return;
                canvas = target.AddComponent<Canvas>();
                target.AddComponent<GraphicRaycaster>();
            }
            if (canvas.overrideSorting == lifted)
                return;
            var root = canvas.rootCanvas;
            canvas.overrideSorting = lifted;
            canvas.sortingLayerID = root.sortingLayerID;
            canvas.sortingOrder = root.sortingOrder + 1;
        }
    }
}
