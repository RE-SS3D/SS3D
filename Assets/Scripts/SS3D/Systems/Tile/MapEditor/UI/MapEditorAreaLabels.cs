using System;
using System.Collections.Generic;
using SS3D.Systems.Area;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>The room names over the map, shown with the Areas layer (<see cref="MapEditorView"/>).</summary>
    internal sealed class MapEditorAreaLabels
    {
        private readonly Func<ushort, Label> _create;
        private VisualElement _areaLabelsLayer;
        private readonly Dictionary<ushort, Label> _areaNameLabels = new();

        public MapEditorAreaLabels(Func<ushort, Label> create) => _create = create;

        public void Update(ScreenProjector projector, VisualElement root, IReadOnlyDictionary<ushort, Vector3> anchors,
            AreaFloorVisualCache cache, Camera camera, bool visible)
        {
            if (_areaLabelsLayer == null)
            {
                _areaLabelsLayer = new VisualElement { name = "area-name-labels", pickingMode = PickingMode.Ignore };
                _areaLabelsLayer.style.position = Position.Absolute;
                _areaLabelsLayer.style.left = _areaLabelsLayer.style.top = 0;
                _areaLabelsLayer.style.right = _areaLabelsLayer.style.bottom = 0;
                root.Insert(0, _areaLabelsLayer);
            }
            _areaLabelsLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible || camera == null || cache == null || root.panel == null) return;
            foreach (Label label in _areaNameLabels.Values) label.style.display = DisplayStyle.None;
            foreach (KeyValuePair<ushort, Vector3> anchor in anchors)
            {
                if (!projector.TryProject(camera, anchor.Value, out Vector2 screen) || !camera.pixelRect.Contains(screen)) continue;
                if (!_areaNameLabels.TryGetValue(anchor.Key, out Label label))
                {
                    label = _create(anchor.Key);
                    _areaNameLabels[anchor.Key] = label;
                    _areaLabelsLayer.Add(label);
                }
                label.text = cache.GetAreaName(anchor.Key);
                Vector2 point = InputInterface.ScreenToPanel(root.panel, screen);
                label.style.left = point.x;
                label.style.top = point.y;
                label.style.display = DisplayStyle.Flex;
            }
        }
    }
}
