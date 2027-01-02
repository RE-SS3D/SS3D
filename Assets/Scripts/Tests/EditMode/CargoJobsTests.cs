using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
using UnityEditor;

namespace SS3D.Tests.EditMode
{
    /// <summary>The two Cargo jobs as /tg/'s cargo_technician.dm and quartermaster.dm have them.</summary>
    public sealed class CargoJobsTests
    {
        private const AccessLevel Technician = AccessLevel.Cargo | AccessLevel.Maintenance | AccessLevel.Crew;

        [TestCase("Cargo Technician", 5, PayGrade.Crew, Technician, "JumpsuitCargoAlt", "HeadsetSupply")]
        [TestCase("Quartermaster", 1, PayGrade.Head, Technician | AccessLevel.Command | AccessLevel.EVA, "JumpsuitQuartermaster", "HeadsetQuartermaster")]
        public void CargoJob_HasItsSlotsPayAccessAndClothes(string job, int slots, PayGrade grade, AccessLevel access, string jumpsuit, string headset)
        {
            RolesData offer = AssetDatabase.LoadAssetAtPath<RolesAvailable>("Assets/Content/Data/Roles/StartingRoles.asset")
                .Roles.Single(each => each.Data.Name == job);
            RoleData role = offer.Data;

            Assert.AreEqual(slots, offer.AvailableRoles);
            Assert.IsFalse(role.IsAntagonist);
            Assert.AreEqual(grade, role.PayGrade);
            Assert.AreEqual(Department.Cargo, role.PayDepartment);
            Assert.AreEqual(Department.Cargo, IdAccessSubSystem.DepartmentForRole(job));
            Assert.AreEqual((ulong)access, role.StartingAccess.Value);
            Assert.AreEqual(jumpsuit, role.Loadout.EquipmentAssets[ContainerType.Jumpsuit].name);
            Assert.AreEqual(headset, role.Loadout.EquipmentAssets[ContainerType.EarLeft].name);
        }
    }
}
