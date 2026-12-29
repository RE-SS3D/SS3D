using System.Collections.Generic;
using System.Linq;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Furniture a body climbs onto (catalog U45): it is stood on, so its top is flat, level and no higher than
    /// <see cref="ClimbRules.HighestStand"/>, or it becomes a step up onto the walls.
    /// </summary>
    public sealed class ClimbableAuditTests
    {
        [Test]
        public void Climbables_HaveATopABodyMayStandOn()
        {
            GameObject[] climbables = Prefabs().Where(prefab => prefab.TryGetComponent(out Climbable _)).ToArray();
            Assert.IsNotEmpty(climbables, "Run SS3D/Inventory/Run Content Prefab Recipes (ClimbablePrefabSetup).");
            var problems = new List<string>();
            foreach (GameObject prefab in climbables)
            {
                if (!prefab.TryGetComponent(out BoxCollider box) || box.isTrigger)
                {
                    problems.Add($"{prefab.name}: no solid box collider on its root to stand on");
                    continue;
                }

                ClimbSurface top = ClimbSurface.Of(box);
                if (!ClimbRules.IsClimbHeight(top.Height))
                    problems.Add($"{prefab.name}: its top is at {top.Height:F2} m; climbed onto between {ClimbRules.StepHeight} and {ClimbRules.HighestStand}");
                if (Vector3.Angle(prefab.transform.up, Vector3.up) > 0.1f)
                    problems.Add($"{prefab.name}: its top isn't level");
                foreach (Collider other in prefab.GetComponentsInChildren<Collider>())
                {
                    if (other != box && !other.isTrigger)
                        problems.Add($"{prefab.name}: {other.name} is solid too, so its top isn't flat");
                }
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void FinishedTables_AreClimbable_AndOnlyGlassOnesBreak()
        {
            var problems = new List<string>();
            foreach (TileObjectSo so in AssetAuditUtilities.AllTileObjectSo().Where(so => so.genericType == TileObjectGenericType.Table && !so.name.StartsWith("TableFrame")))
            {
                GameObject prefab = PrefabOf(so);
                if (!prefab.TryGetComponent(out Climbable _))
                    problems.Add($"{so.name}: a table nobody can climb onto");
                if (prefab.TryGetComponent(out ShattersUnderfoot _) != so.name.Contains("Glass"))
                    problems.Add($"{so.name}: only a glass table breaks under a body");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        private static IEnumerable<GameObject> Prefabs() => AssetAuditUtilities.AllTileObjectSo().Select(PrefabOf).Where(prefab => prefab != null);

        private static GameObject PrefabOf(TileObjectSo so) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id));
    }
}
