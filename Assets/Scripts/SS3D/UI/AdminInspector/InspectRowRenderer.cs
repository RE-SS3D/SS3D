using System.Collections.Generic;
using System.Globalization;
using SS3D.Systems.Admin.Inspector;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>What a drawn row asks of the panel that owns it.</summary>
    internal interface IInspectRowHost
    {
        void Edit(string key, InspectValue value);

        void Undo(int entryId);

        void Inspect(InspectTarget target);

        void ShowLine(string text, bool warn);

        /// <summary>A text or number field took or left focus (gameplay keys off while one has it).</summary>
        void FieldFocus(TextField field, bool focused);

        /// <summary>Escape left a field: that press must not also close the panel.</summary>
        void FieldEscaped();

        /// <summary>A Danger action was clicked: true on the second click in time, which runs it.</summary>
        bool ConfirmDanger(Button button, InspectRow row);
    }

    /// <summary>
    /// Draws one <see cref="InspectRow"/> of a snapshot as the UI bible's <c>inspect</c> card does: a name on the left and,
    /// on the right, the control its <see cref="InspectRowType"/> names (a switch, a segmented choice, a value field, a link
    /// chip, a bar). The client never knows what the thing is (Decision 3); editable rows send their key and a value, and
    /// the server bounds it. Edited rows show the dot and an undo arrow for their log line; read-only ones are dimmed with a
    /// lock.
    /// </summary>
    internal static class InspectRowRenderer
    {
        private const int SegmentedMaxOptions = 3;
        private const int SegmentedMaxChars = 22;

        public static VisualElement Build(InspectRow row, IInspectRowHost host, bool fieldsTab)
        {
            switch (row.Type)
            {
                case InspectRowType.Action:
                    return ActionButton(row, host);
                case InspectRowType.Search:
                    return InspectSearchField.Build(row, host);
                case InspectRowType.Cell:
                    return row.Options != null && row.Options.Length > 0 ? WornSlot(row, host) : Cell(row, host);
                case InspectRowType.Layer:
                    return InspectLayerRow.Build(row, host);
                case InspectRowType.Tag:
                    return Tag(row, host);
            }

            bool editable = (row.Flags & InspectRowFlags.Editable) != 0;
            bool edited = (row.Flags & InspectRowFlags.Edited) != 0;
            bool readOnly = !editable && row.Type != InspectRowType.Link && row.Type != InspectRowType.Meter;
            VisualElement line = Ui.Row(fieldsTab ? "insp-fv" : "insp-row");
            line.EnableInClassList("insp-row--edited", edited);
            line.EnableInClassList("insp-row--ro", readOnly);
            line.Add(Ui.Box("insp-row__dot"));
            if (!fieldsTab && !string.IsNullOrEmpty(row.Icon))
            {
                line.Add(Ui.Icon("insp-row__icon", Ui.IconClass(row.Icon)));
            }

            line.Add(Ui.Text(row.Label, "insp-row__name"));
            if (fieldsTab && !string.IsNullOrEmpty(row.Hint))
            {
                line.Add(Ui.Text(row.Hint, "insp-row__type"));
            }

            // A value row with a tone carries a bar between its name and its value (the bible's damage rows).
            bool bar = !fieldsTab && row.Type != InspectRowType.Meter && !string.IsNullOrEmpty(row.Tone);
            if (bar)
            {
                line.AddToClassList("insp-row--dmg");
                line.Add(Ui.Bar(row.Fraction, row.Tone));
            }
            else
            {
                line.Add(Ui.Box("insp-row__fill"));
            }

            VisualElement control = Control(row, editable, fieldsTab, host);
            control.EnableInClassList("insp-val--sm", bar);
            line.Add(control);
            if (edited && row.UndoId != 0)
            {
                int undoId = row.UndoId;
                Button undo = Ui.IconButton("insp-row__undo", "insp-icon--undo", () => host.Undo(undoId));
                undo.name = "insp-undo-" + row.Key;
                line.Add(undo);
            }
            else if (readOnly)
            {
                line.Add(Ui.Icon("insp-row__lock", "insp-icon--lock"));
            }

            if (fieldsTab)
            {
                bool synced = (row.Flags & InspectRowFlags.Synced) != 0;
                VisualElement where = Ui.Icon("insp-row__where", synced ? "insp-icon--refresh" : "insp-icon--chip");
                where.EnableInClassList("insp-row__where--sync", synced);
                line.Add(where);
            }

            return line;
        }

        private static VisualElement Control(InspectRow row, bool editable, bool fieldsTab, IInspectRowHost host)
        {
            switch (row.Type)
            {
                case InspectRowType.Toggle:
                    return Switch(row, editable, host);
                case InspectRowType.Choice:
                    return Choice(row, editable, host);
                case InspectRowType.Number:
                    return editable ? Field(row, host, numeric: true) : Value(row.Value, row.Hint);
                case InspectRowType.Link:
                    return Link(row, host);
                case InspectRowType.Meter:
                    return Meter(row);
                default:
                    return editable ? Field(row, host, numeric: false) : Value(row.Value, fieldsTab ? null : row.Hint);
            }
        }

        /// <summary>A read-only value in its box (dimmed by the row): a number with its unit, or words.</summary>
        private static VisualElement Value(string value, string unit)
        {
            VisualElement box = Ui.Row("insp-val");
            box.AddToClassList(string.IsNullOrEmpty(unit) && !IsNumber(value) ? "insp-val--text" : "insp-val--num");
            box.Add(Ui.Text(value, "insp-val__v"));
            if (!string.IsNullOrEmpty(unit))
            {
                box.Add(Ui.Text(unit, "insp-val__unit"));
            }

            return box;
        }

        private static bool IsNumber(string value) => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        private static VisualElement Switch(InspectRow row, bool editable, IInspectRowHost host)
        {
            bool on = row.Value == "1";
            VisualElement sw = Ui.Box("insp-sw");
            sw.name = "insp-switch-" + row.Key;
            sw.pickingMode = editable ? PickingMode.Position : PickingMode.Ignore;
            sw.EnableInClassList("insp-sw--on", on);
            sw.Add(Ui.Box("insp-sw__thumb"));
            if (editable)
            {
                string key = row.Key;
                sw.RegisterCallback<ClickEvent>(_ =>
                {
                    // Drawn at once; the next snapshot confirms or puts it back.
                    bool next = !sw.ClassListContains("insp-sw--on");
                    sw.EnableInClassList("insp-sw--on", next);
                    host.Edit(key, InspectValue.Of(next));
                });
            }

            return sw;
        }

        private static VisualElement Choice(InspectRow row, bool editable, IInspectRowHost host)
        {
            string[] options = row.Options ?? System.Array.Empty<string>();
            int.TryParse(row.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index);
            string shown = index >= 0 && index < options.Length ? options[index] : row.Value;
            if (!editable)
            {
                return Value(shown, null);
            }

            string key = row.Key;
            if (options.Length <= SegmentedMaxOptions && string.Concat(options).Length <= SegmentedMaxChars)
            {
                VisualElement seg = Ui.Row("insp-seg");
                seg.name = "insp-choice-" + key;
                for (int i = 0; i < options.Length; i++)
                {
                    int pick = i;
                    Button item = new(() => host.Edit(key, InspectValue.Of(pick))) { name = "insp-choice-" + key + "-" + i, text = string.Empty };
                    item.AddToClassList("insp-seg__item");
                    item.EnableInClassList("insp-seg__item--on", i == index);
                    item.Add(Ui.Text(options[i], "insp-seg__text"));
                    seg.Add(item);
                }

                return seg;
            }

            UiSelect select = new() { name = "insp-choice-" + key };
            select.AddToClassList("insp-select");
            select.Choices = new List<string>(options);
            select.SetValueWithoutNotify(shown);
            select.RegisterValueChangedCallback(e =>
            {
                int pick = System.Array.IndexOf(options, e.newValue);
                if (pick >= 0)
                {
                    host.Edit(key, InspectValue.Of(pick));
                }
            });
            return select;
        }

        private static VisualElement Field(InspectRow row, IInspectRowHost host, bool numeric)
        {
            VisualElement box = Ui.Row("insp-val");
            box.AddToClassList(numeric ? "insp-val--num" : "insp-val--text");
            box.pickingMode = PickingMode.Position;
            TextField field = new() { name = "insp-field-" + row.Key, value = row.Value, isDelayed = false };
            field.AddToClassList("insp-field");
            field.maxLength = InspectEdit.MaxTextLength;
            box.Add(field);
            if (numeric && !string.IsNullOrEmpty(row.Hint))
            {
                box.Add(Ui.Text(row.Hint, "insp-val__unit"));
            }

            string key = row.Key;
            string original = row.Value;
            bool committed = false;
            void Commit()
            {
                if (committed || field.value == original)
                {
                    return;
                }

                committed = true;
                if (!numeric)
                {
                    host.Edit(key, InspectValue.Of(field.value));
                    return;
                }

                if (float.TryParse(field.value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                    && !float.IsNaN(number) && !float.IsInfinity(number))
                {
                    host.Edit(key, InspectValue.Of(number));
                    return;
                }

                host.ShowLine($"\"{field.value}\" isn't a number", true);
                field.SetValueWithoutNotify(original);
                committed = false;
            }

            field.RegisterCallback<FocusInEvent>(_ =>
            {
                committed = false;
                box.AddToClassList("insp-val--focus");
                box.parent?.AddToClassList("insp-fv--editing");
                host.FieldFocus(field, true);
            });
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                box.RemoveFromClassList("insp-val--focus");
                box.parent?.RemoveFromClassList("insp-fv--editing");
                Commit();
                host.FieldFocus(field, false);
            });
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Commit();
                    field.Blur();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    // Escape leaves the field without sending; the next Escape closes the panel.
                    committed = true;
                    field.SetValueWithoutNotify(original);
                    field.Blur();
                    host.FieldEscaped();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            return box;
        }

        /// <summary>Another thing: what it is, its name and an arrow; a click inspects it here (bible n-ref).</summary>
        private static VisualElement Link(InspectRow row, IInspectRowHost host)
        {
            if (!row.Link.IsValid)
            {
                return Value(row.Value, null);
            }

            InspectTarget target = row.Link;
            Button chip = new(() => host.Inspect(target)) { name = "insp-link-" + row.Label, text = string.Empty };
            chip.AddToClassList("insp-ref");
            if (!string.IsNullOrEmpty(row.Icon))
            {
                chip.Add(Ui.Icon("insp-ref__icon", Ui.IconClass(row.Icon)));
            }

            chip.Add(Ui.Text(row.Value, "insp-ref__name"));
            chip.Add(Ui.Icon("insp-ref__arrow", "insp-icon--arrow"));
            return chip;
        }

        private static VisualElement Meter(InspectRow row)
        {
            VisualElement meter = Ui.Row("insp-meter");
            meter.Add(Ui.Bar(row.Fraction, string.IsNullOrEmpty(row.Tone) ? "ok" : row.Tone));
            meter.Add(Ui.Text(row.Value, "insp-meter__words"));
            return meter;
        }

        /// <summary>The class of the box consecutive rows of <paramref name="type"/> share (actions in a row, cells in a grid), or null.</summary>
        public static string GroupClass(InspectRowType type) => type switch
        {
            InspectRowType.Action => "insp-acts",
            InspectRowType.Cell => "insp-cells",
            InspectRowType.Layer => "insp-slots",
            InspectRowType.Tag => "insp-tags",
            _ => null,
        };

        /// <summary>A tag in its tone; with a key, an × that sends it (removes the tag).</summary>
        private static VisualElement Tag(InspectRow row, IInspectRowHost host)
        {
            VisualElement tag = Ui.Tag(row.Icon, row.Label, row.Tone);
            tag.name = "insp-tag-" + (string.IsNullOrEmpty(row.Key) ? row.Label : row.Key);
            if (!string.IsNullOrEmpty(row.Key))
            {
                string key = row.Key;
                Button remove = Ui.IconButton("insp-tag__x", "insp-icon--x", () => host.Edit(key, default));
                remove.name = "insp-tagx-" + key;
                tag.Add(remove);
            }

            return tag;
        }

        /// <summary>A thing held, with its own picture: a click inspects it; its × (when the row has a key) removes it, without asking.</summary>
        private static VisualElement Cell(InspectRow row, IInspectRowHost host)
        {
            VisualElement cell = Ui.Box("insp-cell");
            cell.name = "insp-cell-" + row.Key;
            cell.pickingMode = PickingMode.Position;
            VisualElement well = Ui.Box("insp-cell__well");
            InspectItemPictures.Fill(well, row.Link, "insp-cell__pic");
            if (!string.IsNullOrEmpty(row.Value))
            {
                well.Add(Ui.Text("×" + row.Value, "insp-cell__n"));
            }

            Button remove = null;
            if (!string.IsNullOrEmpty(row.Key))
            {
                string key = row.Key;
                remove = Ui.IconButton("insp-cell__x", "insp-icon--x", () => host.Edit(key, default));
                remove.name = "insp-cellx-" + key;
                well.Add(remove);
            }

            cell.Add(well);
            cell.Add(Ui.Text(row.Label, "insp-cell__name"));
            InspectTarget target = row.Link;
            cell.RegisterCallback<ClickEvent>(e =>
            {
                // The × is inside the cell: its click removes, not inspects.
                if (target.IsValid && !(remove != null && e.target is VisualElement hit && (hit == remove || remove.Contains(hit))))
                {
                    host.Inspect(target);
                }
            });
            return cell;
        }

        /// <summary>A worn slot (bible n-oslot): the item's picture in a well, the slot's name, what is in it; a click inspects it.</summary>
        private static VisualElement WornSlot(InspectRow row, IInspectRowHost host)
        {
            bool empty = !row.Link.IsValid;
            VisualElement slot = Ui.Box("insp-oslot");
            slot.name = "insp-oslot-" + row.Options[0];
            slot.pickingMode = PickingMode.Position;
            slot.EnableInClassList("insp-oslot--empty", empty);
            VisualElement well = Ui.Box("insp-oslot__well");
            if (!empty)
            {
                InspectItemPictures.Fill(well, row.Link, "insp-oslot__pic");
            }

            slot.Add(well);
            slot.Add(Ui.Text(row.Options[0], "insp-oslot__name"));
            slot.Add(Ui.Text(empty ? "empty" : row.Label, "insp-oslot__item"));
            if (!empty)
            {
                InspectTarget target = row.Link;
                slot.RegisterCallback<ClickEvent>(_ => host.Inspect(target));
            }

            return slot;
        }

        private static Button ActionButton(InspectRow row, IInspectRowHost host)
        {
            bool disabled = (row.Flags & InspectRowFlags.Disabled) != 0;
            bool danger = (row.Flags & InspectRowFlags.Danger) != 0;
            Button button = Ui.TextButton(row.Icon, row.Label, null);
            button.name = "insp-action-" + row.Key;
            button.EnableInClassList("insp-btn--danger", danger);
            button.EnableInClassList("insp-btn--primary", (row.Flags & InspectRowFlags.Primary) != 0 && !danger);
            button.EnableInClassList("insp-btn--disabled", disabled);
            InspectRow captured = row;
            button.clicked += () =>
            {
                if (disabled)
                {
                    // Unavailable now: say why rather than doing nothing.
                    host.ShowLine(string.IsNullOrEmpty(captured.Hint) ? captured.Label + " isn't available" : captured.Hint, true);
                    return;
                }

                if (danger && !host.ConfirmDanger(button, captured))
                {
                    return;
                }

                host.Edit(captured.Key, default);
            };
            return button;
        }

        /// <summary>An action button for the footer (the same as a section's).</summary>
        public static Button FootButton(InspectRow row, IInspectRowHost host) => ActionButton(row, host);
    }

    /// <summary>Small element factories shared by the panel's parts.</summary>
    internal static class Ui
    {
        /// <summary>The icon names the stylesheet draws (the bible's set, gameplay/dress.js); an unknown name gets the cube.</summary>
        private static readonly HashSet<string> Icons = new()
        {
            "cube", "user", "card", "sliders", "grid4", "lock", "refresh", "chip", "eye", "copy", "duplicate", "trash", "arrow",
            "back", "check", "warn", "xCircle", "plus", "swap", "hand", "search", "x", "chevron", "undo", "heartSolid", "door", "bolt",
            "heartOrgan", "brute", "burn", "biohazard", "lungs", "blood", "medkit", "gib", "explode", "skull", "crate", "box",
            "backpack", "hatch", "plug", "pipe", "gas", "wind", "teleport", "wrench", "gears",
        };

        public static VisualElement Box(string cls)
        {
            VisualElement box = new() { pickingMode = PickingMode.Ignore };
            box.AddToClassList(cls);
            return box;
        }

        public static VisualElement Row(string cls)
        {
            VisualElement row = Box(cls);
            row.AddToClassList("insp-flexrow");
            return row;
        }

        public static VisualElement Icon(string cls, string iconClass)
        {
            VisualElement icon = Box(cls);
            icon.AddToClassList("insp-icon");
            if (!string.IsNullOrEmpty(iconClass))
            {
                icon.AddToClassList(iconClass);
            }

            return icon;
        }

        public static Label Text(string text, string cls)
        {
            Label label = new(text ?? string.Empty) { pickingMode = PickingMode.Ignore };
            if (cls != null)
            {
                label.AddToClassList(cls);
            }

            return label;
        }

        public static Button IconButton(string cls, string iconClass, System.Action clicked)
        {
            Button button = new(clicked) { text = string.Empty };
            button.AddToClassList(cls);
            button.AddToClassList("insp-iconbtn");
            button.Add(Icon(cls + "-icon", iconClass));
            return button;
        }

        /// <summary>The machines' steel button: an icon (when named) before a Disket label (<c>insp-btn__text</c>).</summary>
        public static Button TextButton(string icon, string text, System.Action clicked)
        {
            Button button = clicked != null ? new Button(clicked) : new Button();
            button.text = string.Empty;
            button.AddToClassList("insp-btn");
            if (!string.IsNullOrEmpty(icon))
            {
                button.Add(Icon("insp-btn__icon", IconClass(icon)));
            }

            button.Add(Text(text, "insp-btn__text"));
            return button;
        }

        /// <summary>The words of a button made by <see cref="TextButton"/>.</summary>
        public static Label ButtonText(Button button) => button.Q<Label>(className: "insp-btn__text");

        /// <summary>A tag (bible n-tag): an icon and a few words, in a tone (ok, warn, danger, info) or neutral.</summary>
        public static VisualElement Tag(string icon, string text, string tone)
        {
            VisualElement tag = Row("insp-tag");
            if (!string.IsNullOrEmpty(tone))
            {
                tag.AddToClassList("insp-tag--" + tone);
            }

            if (!string.IsNullOrEmpty(icon))
            {
                tag.Add(Icon("insp-tag__icon", IconClass(icon)));
            }

            tag.Add(Text(text, "insp-tag__text"));
            return tag;
        }

        /// <summary>A bar <paramref name="fraction"/> full in <paramref name="tone"/> (bible n-bar).</summary>
        public static VisualElement Bar(float fraction, string tone)
        {
            VisualElement bar = Box("insp-bar");
            if (!string.IsNullOrEmpty(tone))
            {
                bar.AddToClassList("insp-bar--" + tone);
            }

            VisualElement fill = Box("insp-bar__fill");
            fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            bar.Add(fill);
            return bar;
        }

        /// <summary>The icon class for an icon name the server sends (<c>door</c>, <c>bolt</c>, <c>crate</c>…); unknown names get the cube.</summary>
        public static string IconClass(string name) =>
            !string.IsNullOrEmpty(name) && Icons.Contains(name) ? "insp-icon--" + name : "insp-icon--cube";
    }
}
