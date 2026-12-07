using SS3D.Systems.Combat.Interactions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.Combat.Editor
{
    /// <summary>
    /// The Shot Tracer's inspector, with a preview of the tracer in the Scene view: drawn from the gun's muzzle, held still to
    /// judge its look or flying at its speed, and following the values as they are edited. It needs the gun in a scene, so a
    /// prefab asset offers to open it first. The preview is a hidden object of its own and is never saved.
    /// </summary>
    [CustomEditor(typeof(ShotTracer))]
    public sealed class ShotTracerEditor : UnityEditor.Editor
    {
        private const float PauseSeconds = 0.5f;
        private const double RepaintSeconds = 1.0 / 60.0;

        // Kept while moving from one gun to the next.
        private static bool Previewing;
        private static bool Flying;
        private static float Distance = 8f;

        private LineRenderer _line;
        private double _nextRepaint;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            if (EditorUtility.IsPersistent(target))
            {
                EditorGUILayout.HelpBox("Open the prefab to see its tracer in the Scene view.", MessageType.Info);
                if (GUILayout.Button("Open Prefab"))
                {
                    AssetDatabase.OpenAsset(((ShotTracer)target).gameObject);
                }

                return;
            }

            Previewing = EditorGUILayout.Toggle("Show in Scene View", Previewing);
            using (new EditorGUI.DisabledScope(!Previewing))
            {
                Flying = EditorGUILayout.Toggle(new GUIContent("Flying", "One shot after another at the gun's speed."), Flying);
                Distance = EditorGUILayout.Slider("Shot Distance", Distance, 2f, 30f);
            }
        }

        private void OnEnable() => EditorApplication.update += Tick;

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            RemoveLine();
        }

        private void Tick()
        {
            ShotTracer tracer = target as ShotTracer;
            if (!Previewing || tracer == null || EditorUtility.IsPersistent(tracer))
            {
                RemoveLine();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextRepaint || !tracer.TryGetComponent(out RangedWeaponItemExtension weapon))
            {
                return;
            }

            _nextRepaint = now + RepaintSeconds;
            if (_line == null)
            {
                MakeLine(tracer.gameObject.scene);
            }

            if (!BulletTracerVfx.Dress(_line, tracer))
            {
                return;
            }

            // Held still, the whole line sits just clear of the muzzle.
            float head = tracer.Length + 0.3f;
            if (Flying)
            {
                float speed = Mathf.Max(1f, tracer.Speed);
                float flightSeconds = (Distance + tracer.Length) / speed;
                float since = (float)(now % (flightSeconds + PauseSeconds));
                head = since * speed;
                _line.enabled = since < flightSeconds;
            }
            else
            {
                _line.enabled = true;
            }

            weapon.GetMuzzleWorldPose(out Vector3 from, out Vector3 forward);
            BulletTracerVfx.Place(_line, from, forward, Distance, head, tracer.Length);
            SceneView.RepaintAll();
        }

        private void MakeLine(Scene scene)
        {
            GameObject host = new("Tracer Preview");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.hideFlags = HideFlags.HideAndDontSave;
            _line = host.AddComponent<LineRenderer>();
        }

        private void RemoveLine()
        {
            if (_line == null)
            {
                return;
            }

            DestroyImmediate(_line.gameObject);
            _line = null;
            SceneView.RepaintAll();
        }
    }
}
