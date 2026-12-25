using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>Everyone on the crew and their job, by department, Command first.</summary>
    public sealed partial class CrewManifestView : ComputerAppView
    {
        private List<(Department Department, string Name, string Job)> _crew = new();

        public override string Id => CrewManifestApp.AppId;

        protected override void Read(BinaryReader data) => _crew = CrewManifestApp.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (OnComputer)
            {
                DrawTable(page);
                return;
            }

            foreach (IGrouping<Department, (Department Department, string Name, string Job)> department in _crew
                .GroupBy(member => member.Department)
                .OrderBy(group => group.Key == Department.None ? int.MaxValue : (int)group.Key))
            {
                page.AddRow(ComputerParts.Head(NameOf(department.Key)));
                foreach ((Department _, string name, string job) in department)
                {
                    VisualElement member = ComputerParts.Box("pda-fact", "pda-fact--crew");
                    member.Add(ComputerParts.Text(name, "pda-row__name"));
                    member.Add(ComputerParts.Text(job, "pda-row__now"));
                    page.AddRow(member);
                }
            }

            if (_crew.Count == 0)
            {
                page.AddRow(ComputerParts.Head("Nobody yet"));
            }
        }

        private static string NameOf(Department department) => department == Department.None ? "Other" : DepartmentDisplay.GetName(department);
    }
}
