using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// What a computer's programs are made of besides <see cref="ComputerParts"/> (ui-bible, gameplay/pda-os): tabs, lists to
    /// pick from, tables, and the line at the bottom that says how things stand.
    /// </summary>
    public static class ComputerProgramParts
    {
        /// <summary>The page is a program that fills its window.</summary>
        public static VisualElement Program(ComputerPage page)
        {
            page.Body.AddToClassList("pda-program");
            return page.Body;
        }

        /// <summary>Tabs, and under them the sheet of the one that is open, which is returned to be filled.</summary>
        public static VisualElement Tabs(VisualElement into, IReadOnlyList<string> names, int open, Action<int> pick)
        {
            VisualElement sheet = ComputerParts.Box("pda-sheet");
            into.Add(TabBar(names, open, pick));
            into.Add(sheet);
            return sheet;
        }

        /// <summary>Only the tabs.</summary>
        public static VisualElement TabBar(IReadOnlyList<string> names, int open, Action<int> pick)
        {
            VisualElement tabs = ComputerParts.Box("pda-tabs");
            for (int i = 0; i < names.Count; i++)
            {
                int tab = i;
                ComputerTap one = new(() => pick(tab), "pda-tab");
                one.EnableInClassList("is-on", i == open);
                one.Add(ComputerParts.Text(names[i]));
                tabs.Add(one);
            }

            return tabs;
        }

        /// <summary>A line of a list to pick from.</summary>
        public static ComputerTap Item(bool on, Action pick, params VisualElement[] holds)
        {
            ComputerTap item = new(pick, "pda-item");
            item.EnableInClassList("is-on", on);
            foreach (VisualElement held in holds)
            {
                item.Add(held);
            }

            return item;
        }

        /// <summary>A framed list whose first line names its columns; its lines go in what is returned.</summary>
        public static PullList Table(VisualElement into, params VisualElement[] columns)
        {
            VisualElement head = ComputerParts.Box("pda-table__head");
            foreach (VisualElement column in columns)
            {
                head.Add(column);
            }

            VisualElement table = ComputerParts.Box("pda-table");
            PullList lines = new("pda-table__lines");
            table.Add(head);
            table.Add(lines);
            into.Add(table);
            return lines;
        }

        /// <summary>A cell of a table, which takes what room is left unless a class gives it a width.</summary>
        public static Label Cell(string text, params string[] classNames)
        {
            Label cell = ComputerParts.Text(text, classNames);
            cell.AddToClassList("pda-cell");
            return cell;
        }

        /// <summary>A frame with a name in its top edge.</summary>
        public static VisualElement Group(string name)
        {
            VisualElement group = ComputerParts.Box("pda-group");
            group.Add(ComputerParts.Text(name, "pda-group__name"));
            return group;
        }

        /// <summary>The bottom line, a cell for each thing it says.</summary>
        public static VisualElement Status(params VisualElement[] cells)
        {
            VisualElement status = ComputerParts.Box("pda-status");
            foreach (VisualElement cell in cells)
            {
                cell.AddToClassList("pda-status__cell");
                cell.EnableInClassList("is-last", cell == cells[^1]);
                status.Add(cell);
            }

            return status;
        }
    }
}
