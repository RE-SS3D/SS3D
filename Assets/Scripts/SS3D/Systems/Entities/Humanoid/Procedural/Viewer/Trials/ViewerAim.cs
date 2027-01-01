using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The aim point both bodies share, by <see cref="ViewerAimMode"/>, and its markers.</summary>
    public sealed class ViewerAim
    {
        private static readonly Vector3 FixedAimPoint = new(0f, 1.4f, 7.5f);

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerAim(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Vector3 _aimLane;
        private bool _hasAim;
        private float _aimTime;
        private Transform _aimMarkerProcedural;
        private Transform _aimMarkerTwin;

        /// <summary>The aim point in lane space (the same point in each lane).</summary>
        internal Vector3 LanePoint => _aimLane;

        internal bool HasAim => _hasAim;

        /// <summary>The aim point in the procedural body's lane, world space; false when nothing is aimed at.</summary>
        public bool TryGetAimPoint(out Vector3 point)
        {
            point = _aimLane + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            return _hasAim;
        }

        internal void BuildMarkers()
        {
            _aimMarkerProcedural = CreateAimMarker("Aim Target (procedural)");
            _aimMarkerTwin = CreateAimMarker("Aim Target (twin)");
        }

        /// <summary>Starts the sweep again (a restart).</summary>
        internal void ResetSweep()
        {
            _aimTime = 0f;
        }

        internal void Update(float dt)
        {
            _aimTime += dt;
            switch (_viewer.AimMode)
            {
                case ViewerAimMode.Off:
                    _hasAim = false;
                    break;
                case ViewerAimMode.Mouse:
                    UpdateMouseAim();
                    break;
                case ViewerAimMode.Sweep:
                {
                    float yaw = 100f * Mathf.Sin(0.55f * _aimTime);
                    float height = 1.35f + (0.9f * Mathf.Sin((0.37f * _aimTime) + 1f));
                    _aimLane = _viewer.Driver.Position + (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 4f) + (Vector3.up * height);
                    _hasAim = true;
                    break;
                }

                case ViewerAimMode.Fixed:
                    _aimLane = FixedAimPoint;
                    _hasAim = true;
                    break;
                case ViewerAimMode.Dummy:
                    _hasAim = _viewer.Dummies.TryGetAim(out _aimLane);
                    break;
            }
        }

        private void UpdateMouseAim()
        {
            Mouse mouse = Mouse.current;
            Camera viewCamera = _viewer.View.Orbit != null ? _viewer.View.Orbit.GetComponent<Camera>() : null;
            if (mouse == null || viewCamera == null)
            {
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            if (_viewer.Panel.IsOver(screen))
            {
                return;
            }

            Ray ray = viewCamera.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out RaycastHit hit, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Into lane space from whichever lane the cursor is over.
            float laneX = Mathf.Abs(hit.point.x - ViewerScene.ProceduralLaneX) <= Mathf.Abs(hit.point.x - ViewerScene.TwinLaneX) ? ViewerScene.ProceduralLaneX : ViewerScene.TwinLaneX;
            _aimLane = hit.point - ViewerScene.LaneOffset(laneX);
            if (hit.normal.y > 0.7f)
            {
                _aimLane.y += _viewer.AimHeight;
            }

            _hasAim = true;
        }

        /// <summary>In a combat stance the body faces its aim (strafing), as the game faces the mouse in combat.</summary>
        internal float? CombatFacingYaw()
        {
            if (_viewer.Stance == ViewerStance.Peaceful || !_hasAim || !string.IsNullOrEmpty(_viewer.Panel.PreviewPose))
            {
                return null;
            }

            Vector3 toAim = _aimLane - _viewer.Driver.Position;
            toAim.y = 0f;
            return toAim.sqrMagnitude > 0.09f ? Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg : _viewer.Driver.Yaw;
        }

        internal void UpdateMarkers()
        {
            bool show = _hasAim && _viewer.AimMode != ViewerAimMode.Off && _viewer.Stance != ViewerStance.Peaceful;
            _aimMarkerProcedural.gameObject.SetActive(show);
            _aimMarkerTwin.gameObject.SetActive(show && _viewer.ShowTwin);
            _aimMarkerProcedural.position = _aimLane + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            _aimMarkerTwin.position = _aimLane + ViewerScene.LaneOffset(ViewerScene.TwinLaneX);
        }

        private Transform CreateAimMarker(string markerName)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = markerName;
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(_viewer.transform, false);
            marker.transform.localScale = Vector3.one * 0.09f;
            Renderer markerRenderer = marker.GetComponent<Renderer>();
            Material material = markerRenderer.material;
            material.color = new Color(1f, 0.2f, 0.8f);
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", new Color(1f, 0.2f, 0.8f));
            }

            marker.SetActive(false);
            return marker.transform;
        }
    }
}
