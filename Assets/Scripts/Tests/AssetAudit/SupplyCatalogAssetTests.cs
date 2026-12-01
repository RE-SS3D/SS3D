using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEditor;

namespace AssetAudit
{
    /// <summary>
    /// Reads the shipped catalog asset, not one built in code: the access settings were a ulong-backed enum Unity
    /// can't save, so every pack shipped unlocked and approval fell back to its default (cargo first pass until
    /// 2026-12), while the code-built catalogs in the tests still had them.
    /// </summary>
    public class SupplyCatalogAssetTests
    {
        private const string CatalogPath = "Assets/Content/Data/Cargo/SupplyCatalog.asset";

        [Test]
        public void ShippedCatalog_KeepsItsAccessSettings()
        {
            SupplyCatalog catalog = AssetDatabase.LoadAssetAtPath<SupplyCatalog>(CatalogPath);
            Assert.IsNotNull(catalog, CatalogPath);
            Assert.AreEqual(AccessLevel.Command, catalog.ApprovalAccess, "Approval needs Command access");

            SupplyPack[] locked = catalog.Packs.Where(pack => pack.Description != null && pack.Description.Contains("Locked:")).ToArray();
            Assert.IsNotEmpty(locked, "Some packs say they're locked to a department");
            foreach (SupplyPack pack in locked)
            {
                Assert.AreNotEqual(AccessLevel.None, pack.LockAccess, $"{pack.Name} says it's locked but saved no access");
                StringAssert.Contains($"Locked: {pack.LockAccess} access", pack.Description, $"{pack.Name}'s description names its lock");
            }
        }
    }
}
