using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's light and camera.</summary>
    internal sealed class ViewerView
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerView(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>The viewer's orbit camera (made by <see cref="CreateCamera"/>).</summary>
        internal ViewerOrbitCamera Orbit { get; private set; }

        /// <summary>The viewer's camera (made by <see cref="CreateCamera"/>).</summary>
        internal Camera Camera { get; private set; }

        /// <summary>What the camera follows: both bodies, the procedural one or the twin.</summary>
        internal int Focus { get; set; }

        internal void Update()
        {
            // The two item modes look at the hands; otherwise the camera follows the bodies.
            if (_viewer.HoldSetup.Framing.TryGetFocus(out Vector3 hands) || _viewer.ItemPositioning.TryGetFocus(out hands))
            {
                Orbit.Target = hands;
                return;
            }

            Vector3 procedural = _viewer.Procedural.transform.position;
            Vector3 twin = _viewer.Twin.Body.transform.position;
            Vector3 target = Focus switch
            {
                1 => procedural,
                2 => twin,
                _ => _viewer.ShowTwin ? (procedural + twin) * 0.5f : procedural,
            };
            Orbit.Target = target + (Vector3.up * 0.9f);
        }

        internal void CreateLight()
        {
            GameObject lightObject = new("Sun");
            lightObject.transform.SetParent(_viewer.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.7f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.42f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.22f);
        }

        internal void CreateCamera()
        {
            GameObject cameraObject = new("Viewer Camera") { tag = "MainCamera" };
            cameraObject.transform.SetParent(_viewer.transform, false);
            Camera viewerCamera = cameraObject.AddComponent<Camera>();
            viewerCamera.clearFlags = CameraClearFlags.SolidColor;
            viewerCamera.backgroundColor = new Color(0.16f, 0.18f, 0.21f);
            viewerCamera.nearClipPlane = 0.05f;
            viewerCamera.fieldOfView = 45f;
            Camera = viewerCamera;
            Orbit = cameraObject.AddComponent<ViewerOrbitCamera>();
            // The wheel scrolls the panels' lists, not the zoom, while the pointer is over one.
            Orbit.IsPointerBlocked = _viewer.Panel.IsOver;
        }
    }
}
