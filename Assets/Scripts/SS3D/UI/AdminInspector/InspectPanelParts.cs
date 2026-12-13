using System;
using SS3D.Systems.Admin.Inspector;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// The panel's parts that hold no state (<see cref="AdminInspectorView"/> keeps what is built and when): the footer's
    /// buttons, the Log tab's lines, the empty and omitted notes, a category's colour, and the signatures that say whether a
    /// part must be drawn again.
    /// </summary>
    internal static class InspectPanelParts
    {
        /// <summary>The class that colours a badge's or section's icon for <paramref name="category"/> (access when unknown).</summary>
        public static string CategoryClass(string category) => category switch
        {
            "power" => "insp-cat--power",
            "atmos" => "insp-cat--atmos",
            "medical" => "insp-cat--medical",
            "trade" => "insp-cat--trade",
            "danger" => "insp-cat--danger",
            _ => "insp-cat--access",
        };

        /// <summary>Fills <paramref name="foot"/> with the footer's buttons (Jump to, Duplicate…), the first danger one (Delete) pushed right.</summary>
        public static void FillFoot(VisualElement foot, InspectRow[] rows, IInspectRowHost host)
        {
            foot.Clear();
            foot.style.display = rows.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            bool pushed = false;
            foreach (InspectRow row in rows)
            {
                if (!pushed && (row.Flags & InspectRowFlags.Danger) != 0)
                {
                    foot.Add(Ui.Box("insp-row__fill"));
                    pushed = true;
                }

                foot.Add(InspectRowRenderer.FootButton(row, host));
            }
        }

        public static int FootSignature(InspectRow[] rows)
        {
            HashCode hash = new();
            foreach (InspectRow row in rows)
            {
                hash.Add(row.Key);
                hash.Add(row.Label);
                hash.Add(row.Flags);
                hash.Add(row.Hint);
                hash.Add(row.Icon);
            }

            return hash.ToHashCode();
        }

        /// <summary>The Log tab: each change with its time, what and who, and an Undo button or an Undone tag.</summary>
        public static VisualElement Log(InspectLogLine[] lines, Action<int> undo)
        {
            VisualElement box = Ui.Box("insp-log");
            box.name = "insp-log";
            if (lines.Length == 0)
            {
                box.Add(Empty("No admin has changed this yet this round"));
            }

            foreach (InspectLogLine line in lines)
            {
                VisualElement row = Ui.Row("insp-log__line");
                row.name = "insp-log-" + line.Id;
                row.EnableInClassList("insp-log__line--undone", line.Undo == InspectUndoState.Undone);
                row.Add(Ui.Text(line.Time, "insp-log__time"));
                VisualElement col = Ui.Box("insp-log__col");
                col.Add(Ui.Text(line.Text, "insp-log__what"));
                col.Add(Ui.Text(line.Admin, "insp-log__who"));
                row.Add(col);
                if (line.Undo == InspectUndoState.Available)
                {
                    int id = line.Id;
                    Button button = Ui.TextButton("undo", "Undo", () => undo(id));
                    button.name = "insp-log-undo-" + id;
                    button.AddToClassList("insp-btn--small");
                    row.Add(button);
                }
                else if (line.Undo == InspectUndoState.Undone)
                {
                    row.Add(Ui.Tag("check", "Undone", null));
                }

                box.Add(row);
            }

            if (lines.Length > 0)
            {
                box.Add(Ui.Text("Every change made in this panel is logged here and in the admin log. What players did to it is in the round log.", "insp-log__note"));
            }

            return box;
        }

        public static int LogSignature(InspectLogLine[] lines)
        {
            HashCode hash = new();
            foreach (InspectLogLine line in lines)
            {
                hash.Add(line.Id);
                hash.Add(line.Undo);
                hash.Add(line.Text);
            }

            return hash.ToHashCode();
        }

        public static VisualElement Empty(string text)
        {
            VisualElement box = Ui.Box("insp-empty");
            box.Add(Ui.Text(text, "insp-empty__text"));
            return box;
        }

        public static void AddOmitted(VisualElement box, int omitted)
        {
            if (omitted > 0)
            {
                box.Add(Ui.Text($"+{omitted} more not shown", "insp-omitted"));
            }
        }

        /// <summary>Everything a section draws from: when it is unchanged, the section on screen is kept.</summary>
        public static int Signature(InspectSection section, string filter, bool shut)
        {
            HashCode hash = new();
            hash.Add(section.Title);
            hash.Add(section.Icon);
            hash.Add(section.Category);
            hash.Add(section.Omitted);
            hash.Add(filter);
            hash.Add(shut);
            foreach (InspectRow row in section.Rows ?? Array.Empty<InspectRow>())
            {
                hash.Add(row.Type);
                hash.Add(row.Key);
                hash.Add(row.Label);
                hash.Add(row.Value);
                hash.Add(row.Hint);
                hash.Add(row.Fraction);
                hash.Add(row.Flags);
                hash.Add(row.UndoId);
                hash.Add(row.Link);
                hash.Add(row.Icon);
                hash.Add(row.Tone);
                if (row.Options != null)
                {
                    foreach (string option in row.Options)
                    {
                        hash.Add(option);
                    }
                }
            }

            return hash.ToHashCode();
        }
    }
}
