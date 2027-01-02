using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Systems.Computers;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Makes a station computer a department's, to order from Cargo with (cargo.md §3, /tg/ <c>preset/cargochat</c>): the
    /// Department orders app is on it and up when it is turned on, and orders for that department. The rest of the computer
    /// is as ever. A mapper picks the department.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public sealed class DepartmentConsole : NetworkActor, IEditableSetup, IExamineContentProvider
    {
        private readonly SyncVar<int> _department = new();

        /// <summary>The departments Cargo ships to for free.</summary>
        private enum Choice
        {
            None = Department.None,
            Security = Department.Security,
            Engineering = Department.Engineering,
            Medical = Department.Medical,
            Science = Department.Science,
            Service = Department.Service,
        }

        /// <summary>Whose it is; None for an ordinary computer.</summary>
        public Department Department => (Department)_department.Value;

        string IPersistentSetup.SetupKey => "computer.department";

        string IEditableSetup.SetupTitle => "Computer";

        string IPersistentSetup.CaptureSetup() => Department == Department.None ? null : JsonUtility.ToJson(Describe());

        void IPersistentSetup.RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            ServerSet(string.IsNullOrEmpty(json) ? Department.None : (Department)JsonUtility.FromJson<ConsoleSetup>(json).department);
        }

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup)
        {
            if (this.RefuseOnClient()) return;
            ServerSet((Department)((ConsoleSetup)setup).department);
        }

        /// <summary>Server: makes it <paramref name="department"/>'s, or an ordinary computer for None.</summary>
        public void ServerSet(Department department)
        {
            if (this.RefuseOnClient()) return;
            _department.Value = (int)department;
            GetComponent<ComputerDevice>().ServerDedicate(DepartmentOrdersApp.AppId, department != Department.None);
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (Department != Department.None)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.DepartmentComputer,
                    ExamineCargoKeys.DepartmentComputerFallback, DepartmentDisplay.GetName(Department))));
            }
        }

        private ConsoleSetup Describe() => new() { department = _department.Value };

        [System.Serializable]
        private sealed class ConsoleSetup
        {
            [SetupField("Department", Choices = typeof(Choice))]
            public int department;
        }
    }
}
