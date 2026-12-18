using System.Collections.Generic;
using System.Linq;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Tabletop machines and the tables under them (<see cref="FurnitureStacking"/>). A machine whose prefab carries the
    /// table's height itself hangs in the air without one, as the booze dispenser did.
    /// </summary>
    public sealed class TabletopAuditTests
    {
        private const float Tolerance = 0.03f;

        [Test]
        public void TabletopMachines_AreOnTheUpperLayer_WithTheirBaseAtTheirOrigin()
        {
            TileObjectSo[] machines = AssetAuditUtilities.AllTileObjectSo().Where(so => so.tabletop).ToArray();
            Assert.IsNotEmpty(machines);
            var problems = new List<string>();
            foreach (TileObjectSo so in machines)
            {
                if (so.layer != TileLayer.FurnitureTop)
                    problems.Add($"{so.name}: tabletop, but on {so.layer}");
                if (so.IsMultiTile)
                    problems.Add($"{so.name}: tabletop machines cover one tile");

                (float bottom, _) = HeightsOf(so);
                if (Mathf.Abs(bottom) > Tolerance)
                    problems.Add($"{so.name}: its model starts at y = {bottom:F3}; move it down to 0, the table's height is added when it is placed");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void Tables_SayHowHighTheirTopIs()
        {
            var problems = new List<string>();
            foreach (TileObjectSo so in AssetAuditUtilities.AllTileObjectSo())
            {
                bool table = so.genericType == TileObjectGenericType.Table && !so.name.StartsWith("TableFrame");
                if (table != so.surfaceHeight > 0f)
                    problems.Add($"{so.name}: surfaceHeight is {so.surfaceHeight}; finished tables need one and nothing else does");
                else if (table && Mathf.Abs(HeightsOf(so).Top - so.surfaceHeight) > Tolerance)
                    problems.Add($"{so.name}: surfaceHeight is {so.surfaceHeight}, but its model ends at {HeightsOf(so).Top:F3}");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        private static (float Bottom, float Top) HeightsOf(TileObjectSo so)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id));
            float bottom = float.PositiveInfinity;
            float top = float.NegativeInfinity;
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>())
            {
                Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null)
                    continue;

                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) * 2 - 1, ((corner >> 1) & 1) * 2 - 1, ((corner >> 2) & 1) * 2 - 1);
                    float y = renderer.transform.TransformPoint(mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, sign)).y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }
            }

            return (bottom, top);
        }
    }
}
