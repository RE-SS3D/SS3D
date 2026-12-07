using SS3D.Systems.Combat.Interactions;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.Combat.Editor
{
    /// <summary>
    /// The Shot Tracer's inspector: its settings, a few presets to start a look from, and a preview of the tracer in the Scene
    /// view, drawn from the gun's muzzle, held still or flying at its speed, and following the values as they are edited. The
    /// preview needs the gun in a scene, so a prefab asset offers to open it first. It is a hidden object and is never saved.
    /// </summary>
    [CustomEditor(typeof(ShotTracer))]
    public sealed class ShotTracerEditor : UnityEditor.Editor
    {
        private const float PauseSeconds = 0.4f;
        private const double RepaintSeconds = 1.0 / 60.0;

        // Kept while moving from one gun to the next.
        private static bool Previewing;
        private static bool Flying;
        private static float Distance = 8f;

        private BulletTracerVfx _preview;
        private double _nextRepaint;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            DrawPresets();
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

        private static readonly string[] PresetNames = { "Plain", "Air Shell", "Corkscrew", "Crackle" };

        /// <summary>
        /// Sets <paramref name="tracer"/>'s shape, air shell and wake to the preset's, leaving colour, width, length and speed.
        /// The extras are cleared first, so a preset looks the same whatever came before.
        /// </summary>
        public static void ApplyPreset(SerializedObject tracer, string presetName)
        {
            tracer.FindProperty("_shape").enumValueIndex = (int)TracerShape.Straight;
            tracer.FindProperty("_airShell").boolValue = false;
            tracer.FindProperty("_wakeSeconds").floatValue = 0f;
            tracer.FindProperty("_brightness").floatValue = 1f;
            tracer.FindProperty("_variation").floatValue = 0f;
            switch (presetName)
            {
                case "Air Shell":
                {
                    tracer.FindProperty("_airShell").boolValue = true;
                    tracer.FindProperty("_shellWidth").floatValue = 0.22f;
                    tracer.FindProperty("_shellColor").colorValue = new Color(0.8f, 0.88f, 1f, 0.18f);
                    tracer.FindProperty("_shellRim").floatValue = 0.85f;
                    tracer.FindProperty("_shellDistortion").floatValue = 0.5f;
                    break;
                }

                case "Corkscrew":
                {
                    Shape(tracer, TracerShape.Spiral, 0.07f, 0.5f, 4f, 0f);
                    tracer.FindProperty("_wakeSeconds").floatValue = 0.25f;
                    tracer.FindProperty("_wakeWidth").floatValue = 0.02f;
                    tracer.FindProperty("_wakeSpread").floatValue = 3f;
                    tracer.FindProperty("_wakeColor").colorValue = new Color(0.9f, 0.9f, 0.9f, 0.4f);
                    break;
                }

                case "Crackle":
                {
                    Shape(tracer, TracerShape.Crackle, 0.06f, 0.2f, 30f, 0.7f);
                    tracer.FindProperty("_brightness").floatValue = 2f;
                    tracer.FindProperty("_variation").floatValue = 0.2f;
                    break;
                }
            }
        }

        private static void Shape(SerializedObject tracer, TracerShape shape, float amplitude, float wavelength, float spin, float headWobble)
        {
            tracer.FindProperty("_shape").enumValueIndex = (int)shape;
            tracer.FindProperty("_amplitude").floatValue = amplitude;
            tracer.FindProperty("_wavelength").floatValue = wavelength;
            tracer.FindProperty("_spin").floatValue = spin;
            tracer.FindProperty("_headWobble").floatValue = headWobble;
        }

        private void DrawPresets()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(new GUIContent("Presets", "Set the shape, air shell and wake. Colour, width, length and speed stay."),
                EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (string presetName in PresetNames)
                {
                    if (GUILayout.Button(presetName))
                    {
                        serializedObject.Update();
                        ApplyPreset(serializedObject, presetName);
                        serializedObject.ApplyModifiedProperties();
                    }
                }
            }
        }

        private void OnEnable() => EditorApplication.update += Tick;

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            RemovePreview();
        }

        private void Tick()
        {
            ShotTracer tracer = target as ShotTracer;
            if (!Previewing || tracer == null || EditorUtility.IsPersistent(tracer))
            {
                RemovePreview();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextRepaint || !tracer.TryGetComponent(out RangedWeaponItemExtension weapon))
            {
                return;
            }

            _nextRepaint = now + RepaintSeconds;
            if (_preview == null)
            {
                MakePreview(tracer.gameObject.scene);
            }

            if (!_preview.Dress(tracer))
            {
                return;
            }

            // Held still, the line sits part way down the shot, with room behind it for a wake.
            float head = Mathf.Min(Distance, Mathf.Max(tracer.Length + 0.3f, Distance * 0.6f));
            float seed = 1f;
            bool shown = true;
            if (Flying)
            {
                float speed = Mathf.Max(1f, tracer.Speed);
                // Long enough for the slowest shot the variation can make, then a pause.
                double period = (2.0 * (Distance + Mathf.Max(tracer.Length, speed * tracer.WakeSeconds)) / speed) + PauseSeconds;
                double shot = Math.Floor(now / period);
                seed = (float)(shot % 997) * 0.731f;
                head = (float)(now - (shot * period)) * speed * BulletTracerVfx.Scale(tracer, seed);
                shown = head < BulletTracerVfx.Reach(tracer, Distance, seed);
            }

            weapon.GetMuzzleWorldPose(out Vector3 from, out Vector3 forward);
            _preview.Draw(from, forward, Distance, head, (float)(now % 1000.0), seed);
            _preview.SetShown(shown);
            SceneView.RepaintAll();
        }

        private void MakePreview(Scene scene)
        {
            GameObject host = new("Tracer Preview");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.hideFlags = HideFlags.HideAndDontSave;
            _preview = host.AddComponent<BulletTracerVfx>();
        }

        private void RemovePreview()
        {
            if (_preview == null)
            {
                return;
            }

            DestroyImmediate(_preview.gameObject);
            _preview = null;
            SceneView.RepaintAll();
        }
    }
}
