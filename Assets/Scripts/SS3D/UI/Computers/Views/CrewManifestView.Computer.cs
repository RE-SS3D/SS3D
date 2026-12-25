using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>On a computer, a table, sorted by the column whose name was clicked.</summary>
    public sealed partial class CrewManifestView
    {
        private static readonly string[] Columns = { "Name", "Job", "Department" };

        private int _sortedBy = 2;

        private void DrawTable(ComputerPage page)
        {
            VisualElement body = ComputerProgramParts.Program(page);
            PullList lines = ComputerProgramParts.Table(body, Columns.Select(Heading).ToArray());
            foreach ((Department department, string name, string job) in Sorted())
            {
                VisualElement line = ComputerParts.Box("pda-table__line");
                line.Add(ComputerProgramParts.Cell(name));
                line.Add(ComputerProgramParts.Cell(job));
                line.Add(ComputerProgramParts.Cell(NameOf(department)));
                lines.Add(line);
            }

            body.Add(ComputerProgramParts.Status(ComputerParts.Text(_crew.Count + " crew"), ComputerParts.Text("Wired")));
        }

        private VisualElement Heading(string name, int column)
        {
            ComputerTap heading = new(() =>
            {
                _sortedBy = column;
                Redraw();
            }, "pda-table__sort");
            heading.Add(ComputerProgramParts.Cell(name));
            if (column == _sortedBy)
            {
                heading.Add(ComputerParts.Icon("down", "pda-table__down"));
            }

            return heading;
        }

        private IEnumerable<(Department Department, string Name, string Job)> Sorted() => _sortedBy switch
        {
            0 => _crew.OrderBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase),
            1 => _crew.OrderBy(member => member.Job, StringComparer.CurrentCultureIgnoreCase),
            _ => _crew.OrderBy(member => member.Department == Department.None ? int.MaxValue : (int)member.Department),
        };
    }
}
