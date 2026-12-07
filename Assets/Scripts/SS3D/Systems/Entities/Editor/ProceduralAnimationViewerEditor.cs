using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// The procedural animation viewer's Inspector and Scene view tools for Item positioning, edited on the viewer's working copy
    /// of the <see cref="HeldItemPoseLibrary"/> asset, which the procedural body reads each frame (live in Play Mode, with Undo;
    /// Save asset writes the item's grips into the asset, <see cref="ViewerPoseStore"/>):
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

        private static ProceduralAnimationViewer SceneViewer;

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
            // The hold mode replaces the weapon grips below; decided before its toggle can change it mid-event (IMGUI control count).
            bool holdsActive = viewer.HoldSetup != null && viewer.HoldSetup.Active;
            ViewerHoldEditorTools.DrawInspector(viewer);
            EditorGUILayout.Space();
            if (!holdsActive)
            {
                DrawItemPositioning(viewer);
            }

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
            ViewerItemPositioning positioning = viewer.ItemPositioning;
            if (!Application.isPlaying || positioning == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode, pick Melee, Rifle or Pistol and a weapon in the viewer's panel (H), and turn on Item positioning.", MessageType.Info);
                return;
            }

            positioning.Active = EditorGUILayout.ToggleLeft("Item positioning mode (the body stands still)", positioning.Active);
            HeldItemPoseLibrary library = viewer.HeldItemPoses;
            int index = library != null && positioning.HeldItemPrefab != null ? library.IndexOf(positioning.HeldItemPrefab) : -1;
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

            HeldItemPose pose = positioning.HeldPose;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(positioning.HeldItemPrefab.name, EditorStyles.boldLabel);
                if (positioning.PrimaryHandLeft)
                {
                    EditorGUILayout.HelpBox("The item is in the left hand, which holds the right hand's grip mirrored. Untick In left hand to capture or move the grips.", MessageType.Info);
                }

                EditorGUILayout.LabelField(pose.CapturedFromAnimation ? "Starting point: the twin's animation" : "Starting point: the game's attachment (capture pending)", EditorStyles.miniLabel);
                if (GUILayout.Button("Capture from the twin's animation (placement, both hands, fingers)", GUILayout.Height(26f)))
                {
                    Undo.RecordObject(library, "Capture hold from twin");
                    positioning.CaptureFromTwin();
                }
            }

            ViewerStanceCapture stances = viewer.StanceCapture;
            using (new EditorGUI.DisabledScope(stances.IsCapturing))
            {
                if (GUILayout.Button(stances.IsCapturing ? "Capturing the stances and grips from the twin..." : "Capture the armed stances and grips from the twin (melee, rifle, pistol; about 3.5 min)"))
                {
                    stances.CaptureStancesFromTwin();
                }
            }

            if (!string.IsNullOrEmpty(stances.Status))
            {
                EditorGUILayout.LabelField(stances.Status, EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.LabelField("Scene view handle", EditorStyles.miniBoldLabel);
            positioning.EditTarget = (ViewerGripTarget)GUILayout.Toolbar((int)positioning.EditTarget, TargetNames);
            positioning.EditRotation = GUILayout.Toolbar(positioning.EditRotation ? 1 : 0, ToolNames) == 1;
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
                positioning.SaveHeldItemPoses();
            }

            EditorGUILayout.LabelField("Edits apply live to the viewer's copy; Undo works; Save asset writes this item's grips into HeldItemPoses.asset.", EditorStyles.wordWrappedMiniLabel);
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
                SceneViewer = null;
                // The grip tools hide Unity's own while they show; leaving Play must not leave it hidden.
                Tools.hidden = false;
                return;
            }

            if (SceneViewer == null)
            {
                SceneViewer = Object.FindFirstObjectByType<ProceduralAnimationViewer>();
                if (SceneViewer == null)
                {
                    return;
                }
            }

            ProceduralAnimationViewer viewer = SceneViewer;
            if (viewer.HoldSetup != null && viewer.HoldSetup.Active)
            {
                // The Item holds mode is edited in its panel (the Game view), which has its own gizmo: no Scene view handle,
                // and Unity's own tool comes back if Item positioning hid it.
                Tools.hidden = false;
                return;
            }

            ViewerItemPositioning positioning = viewer.ItemPositioning;
            if (positioning == null)
            {
                return;
            }

            HeldItemPoseLibrary library = viewer.HeldItemPoses;
            HeldItemPose pose = positioning.HeldPose;
            Transform item = positioning.HeldItemRoot;
            // A left-handed hold shows the right hand's grips mirrored: the handles would write mirrored numbers back.
            bool active = Application.isPlaying && positioning.Active && library != null && pose != null && item != null && !positioning.PrimaryHandLeft;
            // Unity's own tool would sit on the viewer object at the origin: hide it while positioning.
            Tools.hidden = active && UnityEditor.Selection.activeGameObject == viewer.gameObject;
            if (!active)
            {
                return;
            }

            sceneView.Repaint();

            bool bodyPlaced = pose.Anchor != HeldItemAnchor.PrimaryHand;
            Transform primary = bodyPlaced ? positioning.PrimaryGrip : positioning.PrimaryHand;
            ProceduralRig rig = viewer.ProceduralAnimator.Rig;
            HandAxes primaryAxes = positioning.PrimaryHandLeft ? rig.HandAxesLeft : rig.HandAxesRight;
            HandAxes secondaryAxes = positioning.PrimaryHandLeft ? rig.HandAxesRight : rig.HandAxesLeft;
            DrawHand(primary, primaryAxes, new Color(1f, 0.8f, 0.15f), "primary hand", positioning.EditTarget == ViewerGripTarget.PrimaryGrip);
            if (pose.HasSecondary && positioning.SecondaryGrip != null)
            {
                DrawHand(positioning.SecondaryGrip, secondaryAxes, new Color(0.25f, 0.85f, 1f), "secondary hand", positioning.EditTarget == ViewerGripTarget.SecondaryGrip);
            }

            Badge(item.position, "item", Color.white, positioning.EditTarget == ViewerGripTarget.Item);

            Transform handle = positioning.EditTarget switch
            {
                ViewerGripTarget.PrimaryGrip => primary,
                ViewerGripTarget.SecondaryGrip => pose.HasSecondary ? positioning.SecondaryGrip : null,
                _ => item,
            };
            if (handle == null)
            {
                return;
            }

            Vector3 position = handle.position;
            Quaternion rotation = handle.rotation;
            EditorGUI.BeginChangeCheck();
            if (positioning.EditRotation)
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
            switch (positioning.EditTarget)
            {
                case ViewerGripTarget.Item when bodyPlaced && positioning.PlacementFrame != null:
                {
                    pose.ItemPlacement = ViewerItemPositioning.PoseIn(positioning.PlacementFrame, position, rotation);
                    break;
                }

                case ViewerGripTarget.Item:
                {
                    // Hung from the hand: moving the item changes where the hand holds it.
                    Quaternion toItem = Quaternion.Inverse(rotation);
                    Transform hand = positioning.PrimaryHand;
                    pose.Primary = HandGrip.FromHandInItem(toItem * (hand.position - position), toItem * hand.rotation);
                    break;
                }

                case ViewerGripTarget.PrimaryGrip:
                {
                    pose.Primary = ViewerItemPositioning.PoseIn(item, position, rotation);
                    break;
                }

                case ViewerGripTarget.SecondaryGrip:
                {
                    pose.Secondary = ViewerItemPositioning.PoseIn(item, position, rotation);
                    break;
                }
            }

            EditorUtility.SetDirty(library);
        }
    }
}
