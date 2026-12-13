using SS3D.Systems.Admin.Inspector;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// Draws a <see cref="InspectRowType.Layer"/> row, as the bible's tile card does: the slot, what stands there (a click
    /// inspects it), then swap and × (or + on an empty row). Swap and + open a search of the row's catalog under it; a pick
    /// sends the row's key with the picked id, × sends the key plus <see cref="InspectCatalogs.RemoveSuffix"/>.
    /// </summary>
    internal static class InspectLayerRow
    {
        public static VisualElement Build(InspectRow row, IInspectRowHost host)
        {
            string key = row.Key;
            bool empty = string.IsNullOrEmpty(row.Value);
            VisualElement slot = Ui.Box("insp-slot");
            slot.name = "insp-slot-" + key;
            slot.EnableInClassList("insp-slot--empty", empty);

            VisualElement line = Ui.Row("insp-slot__line");
            line.Add(Ui.Icon("insp-slot__icon", Ui.IconClass(string.IsNullOrEmpty(row.Icon) ? "cube" : row.Icon)));
            line.Add(Ui.Text(row.Label, "insp-slot__name"));
            Label what = Ui.Text(empty ? "nothing" : row.Value, "insp-slot__what");
            InspectTarget target = row.Link;
            if (target.IsValid)
            {
                what.AddToClassList("insp-slot__what--link");
                what.RegisterCallback<ClickEvent>(_ => host.Inspect(target));
            }

            line.Add(what);
            line.Add(Ui.Box("insp-row__fill"));

            InspectRow search = new()
            {
                Type = InspectRowType.Search, Key = key, Label = empty ? "Add" : "Swap for", Min = 1, Max = 1, Hint = row.Hint,
                Options = System.Array.Empty<string>(),
            };
            VisualElement find = InspectSearchField.Build(search, host);
            find.AddToClassList("insp-slot__find");
            find.style.display = DisplayStyle.None;

            Button open = Ui.IconButton("insp-slot__act", empty ? "insp-icon--plus" : "insp-icon--swap", () =>
            {
                bool show = find.style.display == DisplayStyle.None;
                find.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show)
                {
                    find.Q<TextField>("insp-search-" + key)?.Focus();
                }
            });
            open.name = "insp-slotswap-" + key;
            open.EnableInClassList("insp-slot__act--add", empty);
            line.Add(open);
            if (!empty)
            {
                Button remove = Ui.IconButton("insp-slot__act", "insp-icon--x",
                    () => host.Edit(key + InspectCatalogs.RemoveSuffix, default));
                remove.name = "insp-slotx-" + key;
                line.Add(remove);
            }

            if ((row.Flags & InspectRowFlags.Edited) != 0 && row.UndoId != 0)
            {
                int undoId = row.UndoId;
                Button undo = Ui.IconButton("insp-row__undo", "insp-icon--undo", () => host.Undo(undoId));
                undo.name = "insp-undo-" + key;
                line.Add(undo);
            }

            slot.Add(line);
            slot.Add(find);
            return slot;
        }
    }
}
