using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// The procedural animation viewer's Inspector for the Item holds mode: the mode's toggle, the item shown, and its saving.
    /// The item is edited in the panel in the Game view, the one path that knows which hold is edited and keeps every edit as
    /// an undo step. The Inspector used to edit too: it set the edited hand on every repaint (which dropped a WEAPON pick in the
    /// panel while the viewer was selected), and its grip numbers, its split and join buttons and its Scene view handle skipped
    /// undo and moved the carry grip whatever hold the panel showed.
    /// </summary>
    internal static class ViewerHoldEditorTools
    {
        internal static void DrawInspector(ProceduralAnimationViewer viewer)
        {
            EditorGUILayout.LabelField("Item holds", EditorStyles.boldLabel);
            ViewerWorkbench bench = viewer.Workbench;
            if (!Application.isPlaying || bench == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode and switch the panel's Mode to Item holds (or tick the box here) to set up how items are held.", MessageType.Info);
                return;
            }

            // What is drawn follows the state at the start of this event, not what a click in it changes: IMGUI needs the
            // same controls in the Layout event and in the click's, or it throws.
            bool active = bench.Active;
            ViewerHoldSetup hold = bench.Holds;
            ViewerHoldEdit edit = hold.Edit;
            bool hasStatus = !string.IsNullOrEmpty(bench.Status);
            bool toggled = EditorGUILayout.ToggleLeft("Item holds mode (the body stands holding one item at a time)", active);
            if (toggled != active)
            {
                bench.Active = toggled;
            }

            if (!active || edit == null)
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(edit.Dirty ? $"{edit.Name}  (not saved)" : edit.Name, EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Held as", HoldAnimation.StateName(hold.Style) ?? hold.Style.ToString());
                EditorGUILayout.LabelField("Edit the grips and hand poses in the Item holds panel in the Game view (H shows it): it has the gizmo, the numbers and undo.",
                    EditorStyles.wordWrappedMiniLabel);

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

                    int dirty = bench.DirtyCount();
                    using (new EditorGUI.DisabledScope(dirty == 0))
                    {
                        if (GUILayout.Button($"Save all ({dirty})"))
                        {
                            bench.SaveAll();
                        }
                    }
                }

                if (hasStatus)
                {
                    EditorGUILayout.LabelField(bench.Status, EditorStyles.wordWrappedMiniLabel);
                }
            }
        }
    }
}
