using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The Select tool's mark on the object a click picked (owner, 2026-12-20: "4 L shaped corners around the object",
    /// "without blocking the vision"): four corner brackets on the editor's HUD round the object's outline on screen,
    /// so nothing is drawn over the object itself and the mark still shows behind a wall. Follows the camera each frame.
    /// </summary>
    public sealed class MapEditorSelectionBrackets : IDisposable
    {
        /// <summary>Space between the object's outline and the brackets, in panel pixels.</summary>
        private const float Padding = 6f;

        private const float MaxArm = 18f;
        private const float MinArm = 6f;

        private static readonly string[] Corners = { "tl", "tr", "bl", "br" };

        private readonly VisualElement _root;
        private readonly VisualElement[] _corners = new VisualElement[4];
        private readonly List<Renderer> _renderers = new();
        private GameObject _target;

        public MapEditorSelectionBrackets(VisualElement layer)
        {
            _root = new VisualElement { name = "select-brackets", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("map-editor-select-brackets");
            for (int i = 0; i < Corners.Length; i++)
            {
                VisualElement corner = new() { name = "select-bracket-" + Corners[i], pickingMode = PickingMode.Ignore };
                corner.AddToClassList("map-editor-select-bracket");
                corner.AddToClassList("map-editor-select-bracket--" + Corners[i]);
                _corners[i] = corner;
                _root.Add(corner);
            }

            _root.style.display = DisplayStyle.None;
            layer?.Add(_root);
        }

        /// <summary>Whether the brackets are still in the editor's view (a reopened editor builds a new one).</summary>
        public bool IsAttached => _root.panel != null;

        /// <summary>The object marked, or null.</summary>
        public GameObject Target => _target;

        /// <summary>Marks <paramref name="target"/>: its own renderers, not those of what it holds.</summary>
        public void Show(GameObject target)
        {
            _target = target;
            _renderers.Clear();
            if (target == null)
            {
                Hide();
                return;
            }

            Item ownItem = target.GetComponent<Item>();
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer or TrailRenderer or LineRenderer)
                    continue;

                if (renderer.GetComponentInParent<Item>(true) != ownItem)
                    continue;

                _renderers.Add(renderer);
            }
        }

        public void Hide()
        {
            _target = null;
            _renderers.Clear();
            _root.style.display = DisplayStyle.None;
        }

        /// <summary>Every frame: places the brackets round the target as <paramref name="camera"/> sees it.</summary>
        public void Update(Camera camera)
        {
            if (_target == null || camera == null || _root.panel == null || !TryGetScreenRect(camera, out Rect rect))
            {
                _root.style.display = DisplayStyle.None;
                return;
            }

            _root.style.display = DisplayStyle.Flex;
            float arm = Mathf.Clamp(Mathf.Min(rect.width, rect.height) / 3f, MinArm, MaxArm);
            Place(_corners[0], rect.xMin, rect.yMin, arm);
            Place(_corners[1], rect.xMax - arm, rect.yMin, arm);
            Place(_corners[2], rect.xMin, rect.yMax - arm, arm);
            Place(_corners[3], rect.xMax - arm, rect.yMax - arm, arm);
        }

        public void Dispose() => _root.RemoveFromHierarchy();

        private static void Place(VisualElement corner, float x, float y, float arm)
        {
            corner.style.left = x;
            corner.style.top = y;
            corner.style.width = arm;
            corner.style.height = arm;
        }

        /// <summary>The target's outline in the brackets' own coordinates, padded; false when it is off screen or behind the camera.</summary>
        private bool TryGetScreenRect(Camera camera, out Rect rect)
        {
            rect = default;
            if (!TryGetBounds(out Bounds bounds))
                return false;

            Vector2 min = new(float.MaxValue, float.MaxValue);
            Vector2 max = new(float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 screen = camera.WorldToScreenPoint(corner);
                if (screen.z <= 0f)
                    return false;

                // Screen space starts bottom left; the panel's top left.
                Vector2 panel = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
                Vector2 local = _root.WorldToLocal(panel);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            rect = Rect.MinMaxRect(min.x - Padding, min.y - Padding, max.x + Padding, max.y + Padding);
            return true;
        }

        private bool TryGetBounds(out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                if (any)
                {
                    bounds.Encapsulate(renderer.bounds);
                }
                else
                {
                    bounds = renderer.bounds;
                    any = true;
                }
            }

            if (!any && _target.TryGetComponent(out Collider collider))
            {
                bounds = collider.bounds;
                any = true;
            }

            return any;
        }
    }
}
