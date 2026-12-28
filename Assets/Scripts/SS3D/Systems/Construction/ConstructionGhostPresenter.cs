#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using SS3D.Core;
using SS3D.Data;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.TileMapCreator;
using SS3D.UI.Shell;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Owns the client-side placement hologram and overlay cost/reason label shown under the cursor
    /// by <see cref="ConstructionPlacementSubSystem"/>.
    /// </summary>
    internal sealed class ConstructionGhostPresenter
    {
        private const float GhostLift = 0.02f;

        /// <summary>How often a ghost that stays put is shaped again, seconds: a neighbour may have been built or torn down.</summary>
        private const float ReshapeInterval = 0.25f;

        private ConstructionHologram _hologram;
        private object _hologramSource;
        private readonly List<ConstructionHologram> _shaped = new(1);
        private Vector3 _shapedAt;
        private TileMap _joins;
        private float _nextShape;
        private Label _ghostLabel;
        private Vector3 _labelAt;
        private Camera _labelCamera;

        /// <param name="heading">Which way the tile's grid faces in the world (degrees): a shuttle's turns.</param>
        /// <param name="joins">The map whose walls and cables the ghost joins (<see cref="ConstructionGhostAdjacency"/>); null shows it alone.</param>
        public void Show(TileObjectSo result, Vector3 grid, float heading, string text, bool valid, Camera camera, TileMap joins)
        {
            ShowHologram(result, grid, heading, valid, joins);
            ShowLabel(grid, text, valid, camera);
        }

        /// <summary>
        /// As <see cref="Show"/> for a ghost that isn't a tile's prefab: <paramref name="build"/> makes it anew when
        /// <paramref name="source"/> changes. The model's root goes to <paramref name="position"/>, the text over
        /// <paramref name="labelAt"/>. <paramref name="facing"/> is on a grid that faces <paramref name="heading"/> in the world.
        /// </summary>
        public void ShowModel(object source, System.Func<GameObject> build, Vector3 position, Direction facing, float heading, Vector3 labelAt,
            string text, bool valid, Camera camera)
        {
            if (_hologram == null || !Equals(_hologramSource, source))
            {
                DestroyHologram();
                GameObject model = build();
                if (model != null)
                {
                    model.transform.position = position;
                    _hologram = new ConstructionHologram(model, position, facing);
                    _hologram.SetHeading(heading + TileHelper.GetRotationAngle(facing));
                    model.transform.rotation = _hologram.TargetWorldRotation;
                    _hologramSource = source;
                }
            }

            if (_hologram != null)
            {
                _hologram.SetHeading(heading + TileHelper.GetRotationAngle(facing));
                _hologram.TargetPosition = position;
                _hologram.ChangeHologramColor(valid ? ConstructionMode.Valid : ConstructionMode.Invalid);
                _hologram.UpdateRotationAndPosition();
            }

            ShowLabel(labelAt, text, valid, camera);
        }

        public void Hide()
        {
            DestroyHologram();
            _labelCamera = null;
            if (_ghostLabel != null)
            {
                _ghostLabel.style.display = DisplayStyle.None;
            }
        }

        private void ShowHologram(TileObjectSo result, Vector3 grid, float heading, bool valid, TileMap joins)
        {
            if (result == null)
            {
                DestroyHologram();
                return;
            }

            // From the station onto a shuttle, where nothing joins, a new ghost drops the old one's joined shape.
            if (_hologram == null || !Equals(_hologramSource, result) || _joins != joins)
            {
                DestroyHologram();
                _joins = joins;
                GameObject prefab = Assets.Get<GameObject>(result.PrefabAsset);
                if (prefab == null)
                {
                    return;
                }

                GameObject ghost = Object.Instantiate(prefab);
                // PlacedTileObject.Create places tiles with yaw only; match it (tile map Pitfall).
                ghost.transform.localRotation = Quaternion.identity;
                _hologram = new ConstructionHologram(ghost, grid, Direction.North, result.placementYOffset + GhostLift);
                _hologram.SetHeading(heading);
                ghost.transform.position = grid + Vector3.up * (result.placementYOffset + GhostLift);
                ghost.transform.rotation = _hologram.TargetWorldRotation;
                _hologramSource = result;
            }

            _hologram.SetHeading(heading);
            _hologram.TargetPosition = grid;
            if (joins != null && (_shaped.Count == 0 || _shapedAt != grid || Time.time >= _nextShape))
            {
                _shaped.Clear();
                _shaped.Add(_hologram);
                _shapedAt = grid;
                _nextShape = Time.time + ReshapeInterval;
                ConstructionGhostAdjacency.Apply(joins, result, _shaped);
            }

            _hologram.ChangeHologramColor(valid ? ConstructionMode.Valid : ConstructionMode.Invalid);
            _hologram.UpdateRotationAndPosition();
        }

        private void ShowLabel(Vector3 grid, string text, bool valid, Camera camera)
        {
            if (!EnsureLabel())
            {
                return;
            }

            _labelAt = grid + Vector3.up * 0.6f;
            _labelCamera = string.IsNullOrEmpty(text) ? null : camera;
            _ghostLabel.text = text;
            _ghostLabel.style.color = valid ? new Color(0.75f, 1f, 0.75f) : new Color(1f, 0.6f, 0.55f);
        }

        /// <summary>Hangs the text over the ghost: the owner passes it to <see cref="ScreenProjector.EachFrame"/>.</summary>
        public void PlaceLabel(ScreenProjector screen)
        {
            if (_ghostLabel == null)
            {
                return;
            }

            IPanel panel = _ghostLabel.panel;
            if (panel == null || !screen.TryProject(_labelCamera, _labelAt, out Vector2 pixels))
            {
                _ghostLabel.style.display = DisplayStyle.None;
                return;
            }

            Vector2 point = InputInterface.ScreenToPanel(panel, pixels);
            _ghostLabel.style.left = point.x - 150f;
            _ghostLabel.style.top = point.y - 24f;
            _ghostLabel.style.display = DisplayStyle.Flex;
        }

        private bool EnsureLabel()
        {
            if (_ghostLabel != null && _ghostLabel.panel != null)
            {
                return true;
            }

            if (!SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Overlay, out VisualElement layer))
            {
                return false;
            }

            _ghostLabel = new Label { name = "construction-ghost-label", pickingMode = PickingMode.Ignore };
            _ghostLabel.style.position = UnityEngine.UIElements.Position.Absolute;
            _ghostLabel.style.width = 300f;
            _ghostLabel.style.unityTextAlign = TextAnchor.LowerCenter;
            _ghostLabel.style.fontSize = 13f;
            _ghostLabel.style.textShadow = new TextShadow { offset = new Vector2(1f, 1f), blurRadius = 2f, color = new Color(0f, 0f, 0f, 0.85f) };
            layer.Add(_ghostLabel);
            return true;
        }

        private void DestroyHologram()
        {
            if (_hologram != null && _hologram.Hologram != null)
            {
                _hologram.Destroy();
            }

            _hologram = null;
            _hologramSource = null;
            _shaped.Clear();
        }
    }
}
