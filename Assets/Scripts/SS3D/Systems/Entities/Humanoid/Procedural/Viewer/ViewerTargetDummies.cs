using System.Collections.Generic;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A target dummy with the seven hit zones in each lane (Manual): what swings are pulled onto and the Dummy aim.</summary>
    internal sealed class ViewerTargetDummies
    {
        /// <summary>The dummy stands this far in front of where the bodies start, lane space.</summary>
        private const float DummyZ = 3.05f;

        private static readonly string[] ZoneNames = { "Head", "Chest", "Left arm", "Right arm", "Left leg", "Right leg", "Groin" };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTargetDummies(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private bool _showDummy = true;
        private BodyZone _dummyZone = BodyZone.Chest;
        private readonly Dictionary<BodyZone, Transform> _zonesProcedural = new();
        private readonly Dictionary<BodyZone, Transform> _zonesTwin = new();
        private GameObject _dummyProcedural;
        private GameObject _dummyTwin;

        /// <summary>The procedural body's swings are pulled onto the selected zone.</summary>
        internal bool StrikePull { get; private set; } = true;

        /// <summary>Hidden in the Item holds mode: the dummy stands between the camera and the hands.</summary>
        internal bool Visible => _showDummy && _viewer.Program == ViewerProgram.Manual && !_viewer.HoldSetup.Active && _dummyProcedural != null;

        /// <summary>The selected zone's centre on the procedural body's dummy, world space.</summary>
        internal Vector3 ProceduralZonePoint => ZonePoint(_zonesProcedural);

        /// <summary>The selected zone's centre on a lane's dummy, world space.</summary>
        private Vector3 ZonePoint(Dictionary<BodyZone, Transform> zones)
        {
            return zones.TryGetValue(_dummyZone, out Transform zone) && zone != null ? zone.position : Vector3.zero;
        }

        /// <summary>The selected zone in lane space (the aim in Dummy aim mode).</summary>
        internal bool TryGetAim(out Vector3 lanePoint)
        {
            lanePoint = ZonePoint(_zonesProcedural) - ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            return Visible;
        }

        internal void Update()
        {
            bool show = Visible;
            if (_dummyProcedural != null)
            {
                _dummyProcedural.SetActive(show);
            }

            if (_dummyTwin != null)
            {
                _dummyTwin.SetActive(show && _viewer.ShowTwin);
            }

            foreach (Dictionary<BodyZone, Transform> zones in new[] { _zonesProcedural, _zonesTwin })
            {
                foreach (KeyValuePair<BodyZone, Transform> zone in zones)
                {
                    ViewerScene.SetColor(zone.Value.GetComponent<Renderer>(), zone.Key == _dummyZone ? new Color(0.95f, 0.3f, 0.25f) : new Color(0.62f, 0.6f, 0.55f));
                }
            }
        }

        /// <summary>A target dummy in each lane, facing the bodies: one primitive per hit zone, no colliders.</summary>
        internal void Build()
        {
            _dummyProcedural = BuildDummy("Target Dummy (procedural)", ViewerScene.ProceduralLaneX, _zonesProcedural);
            _dummyTwin = BuildDummy("Target Dummy (twin)", ViewerScene.TwinLaneX, _zonesTwin);
        }

        private GameObject BuildDummy(string dummyName, float laneX, Dictionary<BodyZone, Transform> zones)
        {
            GameObject dummy = new(dummyName);
            dummy.transform.SetParent(_viewer.transform, false);
            dummy.transform.SetPositionAndRotation(ViewerScene.LaneOffset(laneX) + new Vector3(0f, 0f, DummyZ), Quaternion.Euler(0f, 180f, 0f));
            // The dummy faces the bodies (-Z), so its left side is the world's +X.
            AddZone(dummy.transform, zones, BodyZone.Head, PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), new Vector3(0.22f, 0.24f, 0.22f));
            AddZone(dummy.transform, zones, BodyZone.Chest, PrimitiveType.Cube, new Vector3(0f, 1.27f, 0f), new Vector3(0.38f, 0.44f, 0.22f));
            AddZone(dummy.transform, zones, BodyZone.Groin, PrimitiveType.Cube, new Vector3(0f, 0.97f, 0f), new Vector3(0.34f, 0.16f, 0.2f));
            AddZone(dummy.transform, zones, BodyZone.LeftArm, PrimitiveType.Capsule, new Vector3(-0.27f, 1.2f, 0f), new Vector3(0.11f, 0.3f, 0.11f));
            AddZone(dummy.transform, zones, BodyZone.RightArm, PrimitiveType.Capsule, new Vector3(0.27f, 1.2f, 0f), new Vector3(0.11f, 0.3f, 0.11f));
            AddZone(dummy.transform, zones, BodyZone.LeftLeg, PrimitiveType.Capsule, new Vector3(-0.11f, 0.45f, 0f), new Vector3(0.15f, 0.43f, 0.15f));
            AddZone(dummy.transform, zones, BodyZone.RightLeg, PrimitiveType.Capsule, new Vector3(0.11f, 0.45f, 0f), new Vector3(0.15f, 0.43f, 0.15f));
            dummy.SetActive(false);
            return dummy;
        }

        private static void AddZone(Transform dummy, Dictionary<BodyZone, Transform> zones, BodyZone zone, PrimitiveType shape, Vector3 position, Vector3 scale)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = zone.ToString();
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(dummy, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            zones[zone] = part.transform;
        }

        internal void DrawSection()
        {
            GUILayout.BeginHorizontal();
            _showDummy = GUILayout.Toggle(_showDummy, "Target dummy (Manual)");
            StrikePull = GUILayout.Toggle(StrikePull, "Strike pull");
            GUILayout.EndHorizontal();
            _dummyZone = (BodyZone)GUILayout.SelectionGrid((int)_dummyZone, ZoneNames, 4);
        }
    }
}
