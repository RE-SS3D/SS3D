#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// Draws a <see cref="InspectRowType.Search"/> row: a name, a field searching the catalog the row's Hint names (this
    /// client's Items database, <see cref="InspectItemCatalog"/>, or its tiles, <see cref="InspectTileCatalog"/>), a count when the row allows more than one, and the hits under it. Clicking a hit
    /// (or Enter, for the first) sends its id and the count; the server checks both. Escape leaves the field.
    /// </summary>
    internal static class InspectSearchField
    {
        public const int MaxHits = 6;

        public static VisualElement Build(InspectRow row, IInspectRowHost host) => Build(row, host, EntriesFor(row.Hint));

        /// <summary>The entries a search row's catalog names (<see cref="InspectCatalogs"/>): items, access levels, bodies, or tiles.</summary>
        public static IReadOnlyList<InspectItemCatalog.Entry> EntriesFor(string catalog)
        {
            if (catalog == InspectCatalogs.Access)
            {
                return AccessEntries ??= AccessLevelCatalog.AllEditableLevels
                    .Select(level => new InspectItemCatalog.Entry(level.Level.ToString(), level.DisplayName)).ToList();
            }

            if (catalog == InspectCatalogs.Bodies)
            {
                return EntityKinds.All().ConvertAll(kind => new InspectItemCatalog.Entry(kind.Id, kind.Name));
            }

            return InspectCatalogs.TryParseTiles(catalog, out _) ? InspectTileCatalog.For(catalog) : InspectItemCatalog.All;
        }

        private static List<InspectItemCatalog.Entry> AccessEntries;

        private static string HitIcon(string catalog)
        {
            if (catalog == InspectCatalogs.Access)
            {
                return "insp-icon--card";
            }

            if (catalog == InspectCatalogs.Bodies)
            {
                return "insp-icon--user";
            }

            return InspectCatalogs.TryParseTiles(catalog, out _) ? "insp-icon--hatch" : "insp-icon--box";
        }

        public static VisualElement Build(InspectRow row, IInspectRowHost host, IReadOnlyList<InspectItemCatalog.Entry> entries)
        {
            string key = row.Key;
            string hitIcon = HitIcon(row.Hint);
            int max = Mathf.Max(1, Mathf.RoundToInt(row.Max));
            VisualElement find = Ui.Box("insp-find");
            find.name = "insp-find-" + key;
            find.pickingMode = PickingMode.Position;

            VisualElement line = Ui.Row("insp-row");
            line.Add(Ui.Box("insp-row__dot"));
            line.Add(Ui.Text(row.Label, "insp-row__name"));
            line.Add(Ui.Box("insp-row__fill"));
            VisualElement box = Ui.Row("insp-val");
            box.AddToClassList("insp-val--text");
            box.AddToClassList("insp-find__bar");
            box.pickingMode = PickingMode.Position;
            box.Add(Ui.Icon("insp-find__icon", "insp-icon--search"));
            TextField query = new() { name = "insp-search-" + key, isDelayed = false };
            query.AddToClassList("insp-field");
            query.maxLength = InspectEdit.MaxTextLength;
            box.Add(query);
            line.Add(box);

            TextField count = null;
            if (max > 1)
            {
                VisualElement countBox = Ui.Row("insp-val");
                countBox.AddToClassList("insp-val--count");
                countBox.pickingMode = PickingMode.Position;
                countBox.Add(Ui.Text("×", "insp-val__unit"));
                count = new TextField { name = "insp-count-" + key, value = "1", isDelayed = false };
                count.AddToClassList("insp-field");
                countBox.Add(count);
                line.Add(countBox);
            }

            find.Add(line);
            VisualElement hits = Ui.Box("insp-find__hits");
            hits.AddToClassList("insp-find__hits--empty");
            find.Add(hits);
            string verb = row.Label;

            List<InspectItemCatalog.Entry> shown = new();
            void Pick(InspectItemCatalog.Entry entry)
            {
                int amount = 1;
                if (count != null && int.TryParse(count.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    amount = Mathf.Clamp(parsed, 1, max);
                }

                host.Edit(key, new InspectValue { Text = entry.Id, Int = amount });
                query.SetValueWithoutNotify(string.Empty);
                Show(string.Empty);
            }

            void Show(string text)
            {
                hits.Clear();
                shown.Clear();
                shown.AddRange(InspectItemCatalog.Search(entries, text, MaxHits));
                foreach (InspectItemCatalog.Entry entry in shown)
                {
                    InspectItemCatalog.Entry picked = entry;
                    Button hit = new(() => Pick(picked)) { name = "insp-hit-" + entry.Id, text = string.Empty };
                    hit.AddToClassList("insp-hit");
                    hit.Add(Ui.Icon("insp-hit__icon", hitIcon));
                    hit.Add(Ui.Text(entry.Name, "insp-hit__name"));
                    hit.Add(Ui.Text(entry.Id, "insp-hit__id"));
                    hit.Add(Ui.Box("insp-row__fill"));
                    hit.Add(PickPlate(verb));
                    hits.Add(hit);
                }

                if (shown.Count == 0 && text.Trim().Length > 0)
                {
                    hits.Add(Ui.Text("Nothing matches", "insp-hit__none"));
                }

                hits.EnableInClassList("insp-find__hits--empty", hits.childCount == 0);
            }

            query.RegisterValueChangedCallback(e => Show(e.newValue));
            Watch(query, box, host, () =>
            {
                if (shown.Count > 0)
                {
                    Pick(shown[0]);
                }
            }, () =>
            {
                query.SetValueWithoutNotify(string.Empty);
                Show(string.Empty);
            });
            if (count != null)
            {
                Watch(count, count.parent, host, null, () => count.SetValueWithoutNotify("1"));
            }

            return find;
        }

        /// <summary>
        /// The white plate a hovered hit shows (bible n-hit's blue button): drawn as a button, but it lets the click through to
        /// the hit, which picks.
        /// </summary>
        private static VisualElement PickPlate(string verb)
        {
            VisualElement plate = Ui.Row("insp-btn");
            plate.AddToClassList("insp-btn--primary");
            plate.Add(Ui.Icon("insp-btn__icon", "insp-icon--plus"));
            plate.Add(Ui.Text(verb, "insp-btn__text"));
            return plate;
        }

        /// <summary>Focus marks and keys for a field: Enter runs <paramref name="enter"/>, Escape runs <paramref name="escape"/> and leaves.</summary>
        private static void Watch(TextField field, VisualElement box, IInspectRowHost host, System.Action enter, System.Action escape)
        {
            field.RegisterCallback<FocusInEvent>(_ =>
            {
                box.AddToClassList("insp-val--focus");
                host.FieldFocus(field, true);
            });
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                box.RemoveFromClassList("insp-val--focus");
                host.FieldFocus(field, false);
            });
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    enter?.Invoke();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    escape?.Invoke();
                    field.Blur();
                    host.FieldEscaped();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
        }
    }
}
