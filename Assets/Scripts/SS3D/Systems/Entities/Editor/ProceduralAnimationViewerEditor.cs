using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// The procedural animation viewer's Inspector and Scene view tools for Item positioning, edited straight on the
    /// <see cref="HeldItemPoseLibrary"/> asset the procedural body reads each frame (live in Play Mode, with Undo):
    /// capture an item's hold from the Animator twin, then adjust the item's placement, both hands' grips and every
    /// finger and finger joint. In the Scene view one handle moves or rotates the chosen target.
    /// </summary>
    [CustomEditor(typeof(ProceduralAnimationViewer))]
    [InitializeOnLoad]
    public sealed class ProceduralAnimationViewerEditor : UnityEditor.Editor
    {
        private static readonly string[] FingerFields = { "Thumb", "Index", "Middle", "Ring" };
        private static readonly string[] TargetNames = { "Item", "Primary hand", "Secondary hand" };
        private static readonly string[] ToolNames = { "Move", "Rotate" };

        private bool _primaryFingersOpen = true;
        private bool _secondaryFingersOpen = true;
        private bool _settingsOpen;

        private static ProceduralAnimationViewer _sceneViewer;

        static ProceduralAnimationViewerEditor()
        {
            // The Scene tools run whenever Item positioning is on, whatever is selected (OnSceneGUI only runs while the
            // Inspector shows the viewer).
            SceneView.duringSceneGui += DrawSceneTools;
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            ProceduralAnimationViewer viewer = (ProceduralAnimationViewer)target;
            DrawItemPositioning(viewer);

            EditorGUILayout.Space();
            _settingsOpen = EditorGUILayout.Foldout(_settingsOpen, "Viewer settings", true);
            if (_settingsOpen)
            {
                DrawDefaultInspector();
            }
        }

        /// <summary>A thick wire hand and a badge at a grip; the edited one is drawn brighter.</summary>
        private static void DrawHand(Transform grip, HandAxes axes, Color color, string label, bool selected)
        {
            System.Collections.Generic.List<Vector3> points = ViewerHandGizmo.Segments(grip.position, grip.rotation, axes);
            Handles.color = selected ? color : color * new Color(1f, 1f, 1f, 0.6f);
            for (int i = 0; i + 1 < points.Count; i += 2)
            {
                Handles.DrawAAPolyLine(selected ? 5f : 3f, points[i], points[i + 1]);
            }

            Badge(grip.position, label, color, selected);
        }

        private static void Badge(Vector3 position, string label, Color color, bool selected)
        {
            Handles.color = color;
            float size = HandleUtility.GetHandleSize(position) * 0.06f;
            Handles.SphereHandleCap(0, position, Quaternion.identity, size, EventType.Repaint);
            GUIStyle style = new(EditorStyles.helpBox) { fontStyle = selected ? FontStyle.Bold : FontStyle.Normal };
            style.normal.textColor = selected ? Color.white : color;
            Handles.Label(position + (Vector3.up * (size * 2f)), selected ? $"{label} (editing)" : label, style);
        }

        private void DrawItemPositioning(ProceduralAnimationViewer viewer)
        {
            EditorGUILayout.LabelField("Item positioning", EditorStyles.boldLabel);
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode, pick Melee, Rifle or Pistol and a weapon in the viewer's panel (H), and turn on Item positioning.", MessageType.Info);
                return;
            }

            viewer.ItemPositioning = EditorGUILayout.ToggleLeft("Item positioning mode (the body stands still)", viewer.ItemPositioning);
            HeldItemPoseLibrary library = viewer.HeldItemPoses;
            int index = library != null && viewer.HeldItemPrefab != null ? library.IndexOf(viewer.HeldItemPrefab) : -1;
            if (library == null)
            {
                EditorGUILayout.HelpBox("Assign Held Item Poses under Viewer settings.", MessageType.Warning);
                return;
            }

            if (index < 0)
            {
                EditorGUILayout.HelpBox("The procedural body holds no item: pick Melee, Rifle or Pistol and a weapon.", MessageType.Info);
                return;
            }

            HeldItemPose pose = viewer.HeldPose;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(viewer.HeldItemPrefab.name, EditorStyles.boldLabel);
                if (viewer.PrimaryHandLeft)
                {
                    EditorGUILayout.HelpBox("The item is in the left hand, which holds the right hand's grip mirrored. Untick In left hand to capture or move the grips.", MessageType.Info);
                }

                EditorGUILayout.LabelField(pose.CapturedFromAnimation ? "Starting point: the twin's animation" : "Starting point: the game's attachment (capture pending)", EditorStyles.miniLabel);
                if (GUILayout.Button("Capture from the twin's animation (placement, both hands, fingers)", GUILayout.Height(26f)))
                {
                    Undo.RecordObject(library, "Capture hold from twin");
                    viewer.CaptureFromTwin();
                }
            }

            using (new EditorGUI.DisabledScope(viewer.CapturingStances))
            {
                if (GUILayout.Button(viewer.CapturingStances ? "Capturing the stances and grips from the twin..." : "Capture the armed stances and grips from the twin (melee, rifle, pistol; about 3.5 min)"))
                {
                    viewer.CaptureStancesFromTwin();
                }
            }

            if (!string.IsNullOrEmpty(viewer.StanceCaptureStatus))
            {
                EditorGUILayout.LabelField(viewer.StanceCaptureStatus, EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.LabelField("Scene view handle", EditorStyles.miniBoldLabel);
            viewer.EditTarget = (ViewerGripTarget)GUILayout.Toolbar((int)viewer.EditTarget, TargetNames);
            viewer.EditRotation = GUILayout.Toolbar(viewer.EditRotation ? 1 : 0, ToolNames) == 1;
            EditorGUILayout.LabelField("Yellow wire hand: primary grip. Blue: secondary. White box: the item. Orange line: a hand short of its grip.", EditorStyles.wordWrappedMiniLabel);

            SerializedObject serialized = new(library);
            serialized.Update();
            SerializedProperty entry = serialized.FindProperty("_poses").GetArrayElementAtIndex(index);

            EditorGUILayout.Space();
            SerializedProperty anchor = entry.FindPropertyRelative("Anchor");
            EditorGUILayout.PropertyField(anchor, new GUIContent("Placed from",
                "Chest: the item sits on the chest and turns with the aim; both hands reach it. Body: it stays where the "
                + "animation holds it in the character's frame; both hands reach it. Primary hand: it hangs from the hand."));
            if (anchor.enumValueIndex != (int)HeldItemAnchor.PrimaryHand)
            {
                DrawPose(entry.FindPropertyRelative("ItemPlacement"), anchor.enumValueIndex == (int)HeldItemAnchor.Chest ? "Item on the chest" : "Item on the body");
            }

            DrawPose(entry.FindPropertyRelative("Primary"), "Primary hand on the item");
            SerializedProperty hasSecondary = entry.FindPropertyRelative("HasSecondary");
            EditorGUILayout.PropertyField(hasSecondary, new GUIContent("Secondary hand holds it too"));
            if (hasSecondary.boolValue)
            {
                DrawPose(entry.FindPropertyRelative("Secondary"), "Secondary hand on the item");
            }

            DrawHand(entry.FindPropertyRelative("PrimaryFingers"), "Primary hand fingers", ref _primaryFingersOpen);
            if (hasSecondary.boolValue)
            {
                DrawHand(entry.FindPropertyRelative("SecondaryFingers"), "Secondary hand fingers", ref _secondaryFingersOpen);
            }

            serialized.ApplyModifiedProperties();

            EditorGUILayout.Space();
            if (GUILayout.Button("Save asset"))
            {
                viewer.SaveHeldItemPoses();
            }

            EditorGUILayout.LabelField("Edits apply live; Undo works; Save asset writes HeldItemPoses.asset to disk.", EditorStyles.wordWrappedMiniLabel);
        }

        private static void DrawPose(SerializedProperty pose, string label)
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(pose.FindPropertyRelative("Position"), new GUIContent("Position (m)"));
            EditorGUILayout.PropertyField(pose.FindPropertyRelative("Rotation"), new GUIContent("Rotation (°)"));
            EditorGUI.indentLevel--;
        }

        private static void DrawHand(SerializedProperty hand, string label, ref bool open)
        {
            open = EditorGUILayout.Foldout(open, label, true);
            if (!open)
            {
                return;
            }

            EditorGUI.indentLevel++;
            foreach (string fingerName in FingerFields)
            {
                SerializedProperty finger = hand.FindPropertyRelative(fingerName);
                EditorGUILayout.LabelField(fingerName, EditorStyles.miniBoldLabel);
                EditorGUI.indentLevel++;
                EditorGUILayout.Slider(finger.FindPropertyRelative("Curl"), -45f, 110f, new GUIContent("Curl (all joints)", "Closes every joint toward the palm; negative opens."));
                EditorGUILayout.Slider(finger.FindPropertyRelative("Spread"), -35f, 35f, new GUIContent("Spread", "Sideways at the knuckle, away from the middle finger."));
                EditorGUILayout.Slider(finger.FindPropertyRelative("Joint1"), -60f, 100f, new GUIContent("Knuckle"));
                EditorGUILayout.Slider(finger.FindPropertyRelative("Joint2"), -60f, 100f, new GUIContent("Middle joint"));
                EditorGUILayout.Slider(finger.FindPropertyRelative("Joint3"), -60f, 100f, new GUIContent("Tip joint"));
                EditorGUI.indentLevel--;
            }

            EditorGUI.indentLevel--;
        }

        private static void DrawSceneTools(SceneView sceneView)
        {
            if (!Application.isPlaying)
            {
                _sceneViewer = null;
                return;
            }

            if (_sceneViewer == null)
            {
                _sceneViewer = Object.FindFirstObjectByType<ProceduralAnimationViewer>();
                if (_sceneViewer == null)
                {
                    return;
                }
            }

            ProceduralAnimationViewer viewer = _sceneViewer;
            HeldItemPoseLibrary library = viewer.HeldItemPoses;
            HeldItemPose pose = viewer.HeldPose;
            Transform item = viewer.HeldItemRoot;
            // A left-handed hold shows the right hand's grips mirrored: the handles would write mirrored numbers back.
            bool active = Application.isPlaying && viewer.ItemPositioning && library != null && pose != null && item != null && !viewer.PrimaryHandLeft;
            // Unity's own tool would sit on the viewer object at the origin: hide it while positioning.
            Tools.hidden = active && UnityEditor.Selection.activeGameObject == viewer.gameObject;
            if (!active)
            {
                return;
            }

            sceneView.Repaint();

            bool bodyPlaced = pose.Anchor != HeldItemAnchor.PrimaryHand;
            Transform primary = bodyPlaced ? viewer.PrimaryGrip : viewer.PrimaryHand;
            ProceduralRig rig = viewer.ProceduralAnimator.Rig;
            HandAxes primaryAxes = viewer.PrimaryHandLeft ? rig.HandAxesLeft : rig.HandAxesRight;
            HandAxes secondaryAxes = viewer.PrimaryHandLeft ? rig.HandAxesRight : rig.HandAxesLeft;
            DrawHand(primary, primaryAxes, new Color(1f, 0.8f, 0.15f), "primary hand", viewer.EditTarget == ViewerGripTarget.PrimaryGrip);
            if (pose.HasSecondary && viewer.SecondaryGrip != null)
            {
                DrawHand(viewer.SecondaryGrip, secondaryAxes, new Color(0.25f, 0.85f, 1f), "secondary hand", viewer.EditTarget == ViewerGripTarget.SecondaryGrip);
            }

            Badge(item.position, "item", Color.white, viewer.EditTarget == ViewerGripTarget.Item);

            Transform handle = viewer.EditTarget switch
            {
                ViewerGripTarget.PrimaryGrip => primary,
                ViewerGripTarget.SecondaryGrip => pose.HasSecondary ? viewer.SecondaryGrip : null,
                _ => item,
            };
            if (handle == null)
            {
                return;
            }

            Vector3 position = handle.position;
            Quaternion rotation = handle.rotation;
            EditorGUI.BeginChangeCheck();
            if (viewer.EditRotation)
            {
                rotation = Handles.RotationHandle(rotation, position);
            }
            else
            {
                position = Handles.PositionHandle(position, rotation);
            }

            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            Undo.RecordObject(library, "Item positioning");
            switch (viewer.EditTarget)
            {
                case ViewerGripTarget.Item when bodyPlaced && viewer.PlacementFrame != null:
                {
                    pose.ItemPlacement = ProceduralAnimationViewer.PoseIn(viewer.PlacementFrame, position, rotation);
                    break;
                }

                case ViewerGripTarget.Item:
                {
                    // Hung from the hand: moving the item changes where the hand holds it.
                    Quaternion toItem = Quaternion.Inverse(rotation);
                    Transform hand = viewer.PrimaryHand;
                    pose.Primary = HandGrip.FromHandInItem(toItem * (hand.position - position), toItem * hand.rotation);
                    break;
                }

                case ViewerGripTarget.PrimaryGrip:
                {
                    pose.Primary = ProceduralAnimationViewer.PoseIn(item, position, rotation);
                    break;
                }

                case ViewerGripTarget.SecondaryGrip:
                {
                    pose.Secondary = ProceduralAnimationViewer.PoseIn(item, position, rotation);
                    break;
                }
            }

            EditorUtility.SetDirty(library);
        }
    }
}
