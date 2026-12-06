using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// The Inspector and Scene view tools of the procedural animation viewer's Item holds mode: the hold style, each hand's
    /// grip as numbers, saving into the prefab, and a handle that moves or turns the item in the hand. They edit the same
    /// <see cref="ViewerHoldEdit"/> the panel does (live; nothing reaches the prefab until Save). The panel in the Game view
    /// has the same gizmo, the item browser and the hand pose editor; these are for working in the Scene view.
    /// </summary>
    internal static class ViewerHoldEditorTools
    {
        private static readonly string[] HandNames = { "Right hand", "Left hand" };
        private static readonly string[] ToolNames = { "Move", "Rotate" };

        private static bool Rotate;

        // What the handle has been dragged since it was grabbed. The handle is given its own start plus this, so it tracks the
        // item as it follows the drag; both go back to nothing when the handle is let go.
        private static Vector3 DraggedMove;
        private static Quaternion DraggedTurn = Quaternion.identity;

        internal static void DrawInspector(ProceduralAnimationViewer viewer)
        {
            EditorGUILayout.LabelField("Item holds", EditorStyles.boldLabel);
            ViewerHoldSetup hold = viewer.HoldSetup;
            if (!Application.isPlaying || hold == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode and switch the panel's Mode to Item holds (or tick the box here) to set up how items are held.", MessageType.Info);
                return;
            }

            // What is drawn follows the state at the start of this event, not what a click in it changes: IMGUI needs the
            // same controls in the Layout event and in the click's, or it throws.
            bool active = hold.Active;
            ViewerHoldEdit edit = hold.Edit;
            bool hasStatus = !string.IsNullOrEmpty(hold.Status);
            bool toggled = EditorGUILayout.ToggleLeft("Item holds mode (the body stands holding one item at a time)", active);
            if (toggled != active)
            {
                hold.Active = toggled;
            }

            if (!active || edit == null)
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(edit.Dirty ? $"{edit.Name}  (not saved)" : edit.Name, EditorStyles.boldLabel);
                DrawStyle(hold, edit);
                DrawGrip(hold, edit);

                EditorGUILayout.LabelField("Scene view handle", EditorStyles.miniBoldLabel);
                Rotate = GUILayout.Toolbar(Rotate ? 1 : 0, ToolNames) == 1;
                EditorGUILayout.LabelField("The handle sits on the grip (the red, green and blue axes) and moves or turns the item in the hand.", EditorStyles.wordWrappedMiniLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!edit.Dirty))
                    {
                        if (GUILayout.Button("Revert"))
                        {
                            hold.Revert();
                        }

                        if (GUILayout.Button("Save item"))
                        {
                            hold.Save(edit);
                        }
                    }

                    int dirty = hold.DirtyCount();
                    using (new EditorGUI.DisabledScope(dirty == 0))
                    {
                        if (GUILayout.Button($"Save all ({dirty})"))
                        {
                            hold.SaveAll();
                        }
                    }
                }

                if (hasStatus)
                {
                    EditorGUILayout.LabelField(hold.Status, EditorStyles.wordWrappedMiniLabel);
                }
            }
        }

        private static void DrawStyle(ViewerHoldSetup hold, ViewerHoldEdit edit)
        {
            HoldStyle own = (HoldStyle)EditorGUILayout.EnumPopup(
                new GUIContent("Hold style", "How the arms carry it. Auto: by the hold table, else by the item's size."), edit.OwnStyle);
            if (own != edit.OwnStyle)
            {
                hold.SetStyle(own);
            }

            EditorGUILayout.LabelField("Held as", HoldAnimation.StateName(hold.Style) ?? hold.Style.ToString());
        }

        private static void DrawGrip(ViewerHoldSetup hold, ViewerHoldEdit edit)
        {
            bool editLeft = hold.EditLeft;
            bool leftOwn = edit.LeftOwn;
            hold.EditLeft = GUILayout.Toolbar(editLeft ? 1 : 0, HandNames) == 1;
            if (leftOwn)
            {
                if (GUILayout.Button("Left hand: share the right grip again (mirrored)"))
                {
                    edit.JoinLeft();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("The left hand holds the right grip mirrored: editing either one moves both. Give it its own grip to move it apart.", MessageType.None);
                if (GUILayout.Button("Give the left hand its own grip"))
                {
                    edit.SplitLeft();
                }
            }

            ItemGrip grip = edit.GripOf(editLeft);
            EditorGUI.BeginChangeCheck();
            Vector3 position = EditorGUILayout.Vector3Field(new GUIContent("Grip position (m)", "Where the hand takes the item, in the item's own frame."), grip.Position);
            Vector3 euler = EditorGUILayout.Vector3Field(new GUIContent("Grip rotation (°)", "The hand's axes on the item (knuckles out -X on the right hand, thumb +Z)."), grip.Rotation.eulerAngles);
            if (EditorGUI.EndChangeCheck())
            {
                edit.SetGrip(editLeft, new ItemGrip(position, Quaternion.Euler(euler)));
            }
        }

        /// <summary>The handle on the edited hand's grip; hides Unity's own tool while it shows.</summary>
        internal static void DrawScene(SceneView sceneView, ProceduralAnimationViewer viewer)
        {
            ViewerHoldSetup hold = viewer.HoldSetup;
            ViewerHoldEdit edit = hold.Edit;
            Transform socket = hold.SocketOf(hold.EditLeft);
            // Unity's own tool would sit on the viewer object at the origin.
            Tools.hidden = UnityEditor.Selection.activeGameObject == viewer.gameObject;
            if (!hold.Active || edit == null || socket == null || hold.Tab != ViewerHoldTab.Grip)
            {
                return;
            }

            sceneView.Repaint();
            if (GUIUtility.hotControl == 0)
            {
                DraggedMove = Vector3.zero;
                DraggedTurn = Quaternion.identity;
            }

            Handles.Label(socket.position + (Vector3.up * 0.06f), hold.EditLeft ? "left hand grip" : "right hand grip", EditorStyles.helpBox);
            Quaternion axes = socket.rotation;
            EditorGUI.BeginChangeCheck();
            if (Rotate)
            {
                Quaternion given = DraggedTurn * axes;
                Quaternion turned = Handles.RotationHandle(given, socket.position);
                if (EditorGUI.EndChangeCheck())
                {
                    Quaternion step = turned * Quaternion.Inverse(given);
                    DraggedTurn = step * DraggedTurn;
                    hold.ShiftWorld(Vector3.zero, step);
                }
            }
            else
            {
                Vector3 given = socket.position + DraggedMove;
                Vector3 moved = Handles.PositionHandle(given, axes);
                if (EditorGUI.EndChangeCheck())
                {
                    DraggedMove += moved - given;
                    hold.ShiftWorld(moved - given, Quaternion.identity);
                }
            }
        }
    }
}
