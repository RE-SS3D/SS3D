using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The pieces of the panel that the Item holds, Objects and Floor modes all have: the bar's tools, and revert, save and the status.</summary>
    internal static class ViewerPanelParts
    {
        /// <summary>MOVE and TURN, the axes, the camera's focus, GIZMOS, UNDO and REDO; the tool is locked while <paramref name="turnsOnly"/>.</summary>
        internal static void Tools(VisualElement bar, ViewerWidgets ui, ViewerWorkbench bench, Func<bool> turnsOnly, IViewerUndoable edits)
        {
            List<Action> refreshers = ui.Refreshers;
            Group(bar, "TOOL", column =>
            {
                VisualElement seg = ui.Segmented(column, new[] { "MOVE", "TURN" }, () => bench.Tools.Tool == ViewerGizmo.Tool.Move ? 0 : 1,
                    index => bench.Tools.Tool = index == 0 ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate, new[] { "ih-hue-move", "ih-hue-turn" });
                refreshers.Add(() => seg.EnableInClassList("is-locked", turnsOnly()));
                return seg;
            });

            // The axes of the gizmo, and of the grip numbers in the panel: the item's own, or the world's.
            Group(bar, "AXES", column => ui.Segmented(column, new[] { "LOCAL", "WORLD" }, () => bench.Tools.Local ? 0 : 1, index => bench.Tools.Local = index == 0,
                new[] { "ih-hue-local", "ih-hue-world" }));

            // What the camera looks at: the point being edited, the item, or the whole character.
            Group(bar, "FOCUS", column => ui.Segmented(column, new[] { "POINT", "ITEM", "CHAR" }, () => (int)bench.Framing.Focus, index => bench.Framing.Focus = (ViewerFocus)index,
                new[] { "ih-hue-point", "ih-hue-item", "ih-hue-char" }));
            Btn(bar, "FRAME", () => bench.Framing.Frame(), "ih-btn--bar", "ih-hue-frame");

            // Off, the model shows alone: no gizmo, item outline, grip marks or joints (Q does the same).
            Label gizmos = Btn(bar, "GIZMOS", () => bench.Tools.Shown = !bench.Tools.Shown, "ih-btn--bar", "ih-btn--toggle", "ih-hue-gizmos");
            refreshers.Add(() => gizmos.EnableInClassList("is-on", bench.Tools.Shown));
            Label undo = Btn(bar, "UNDO", edits.Undo, "ih-btn--bar", "ih-hue-undo");
            Label redo = Btn(bar, "REDO", edits.Redo, "ih-btn--bar", "ih-hue-redo");
            refreshers.Add(() =>
            {
                undo.EnableInClassList("is-off", !edits.CanUndo);
                redo.EnableInClassList("is-off", !edits.CanRedo);
            });
        }

        /// <summary>
        /// REVERT and SAVE for <paramref name="what"/> is open (ITEM, POSE, SEAT), lit while <paramref name="dirty"/>; SAVE ALL, which
        /// counts everything the viewer edits; and what the last save said.
        /// </summary>
        internal static void Saving(VisualElement plate, ViewerWidgets ui, ViewerWorkbench bench, Func<string> what, Func<bool> dirty, Action revertOpen, Action saveOpen)
        {
            VisualElement actions = El(plate, "ih-actions");
            Label revert = Btn(actions, "REVERT", revertOpen, "ih-btn--wide", "ih-hue-revert");
            Label save = Btn(actions, "SAVE", saveOpen, "ih-btn--wide", "ih-btn--primary");
            Label all = Btn(actions, "SAVE ALL", bench.SaveAll, "ih-btn--wide");
            Label status = Txt(plate, string.Empty, "ih-status");
            ui.Refreshers.Add(() =>
            {
                string open = what();
                bool unsaved = dirty();
                revert.text = "REVERT " + open;
                save.text = "SAVE " + open;
                revert.EnableInClassList("is-off", !unsaved);
                save.EnableInClassList("is-off", !unsaved);
                int count = bench.DirtyCount();
                all.text = count > 0 ? $"SAVE ALL {count}" : "SAVE ALL";
                all.EnableInClassList("is-off", count == 0);

                string text = bench.Status ?? string.Empty;
                if (status.text != text)
                {
                    status.text = text;
                }

                status.EnableInClassList("is-ok", bench.StatusKind == ViewerStatusKind.Ok);
                status.EnableInClassList("is-error", bench.StatusKind == ViewerStatusKind.Error);
                status.EnableInClassList("is-hidden", text.Length == 0);
            });
        }
    }
}
