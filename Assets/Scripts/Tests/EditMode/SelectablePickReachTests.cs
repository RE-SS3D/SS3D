using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The hover pick skips fixed objects whose centre is over <see cref="SelectionPickContext.FixedSourceReach"/> from the
    /// cursor, so a mesh reaching further than that could not be hovered or clicked at its far end.
    /// </summary>
    public class SelectablePickReachTests
    {
        [Test]
        public void EverySelectablesMeshesStayWithinThePicksReach()
        {
            List<string> tooFar = new();
            int checkedCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (Selectable selectable in prefab.GetComponentsInChildren<Selectable>(true))
                {
                    checkedCount++;
                    float reach = Reach(selectable);
                    if (reach > SelectionPickContext.FixedSourceReach)
                    {
                        tooFar.Add($"{path}: {selectable.name} reaches {reach:F1} m");
                    }
                }
            }

            Assert.That(checkedCount, Is.GreaterThan(0));
            Assert.That(tooFar, Is.Empty, "raise SelectionPickContext.FixedSourceReach, or split the object");
        }

        private static float Reach(Selectable selectable)
        {
            float reach = 0f;
            foreach (MeshRenderer renderer in selectable.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds bounds = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 side = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = filter.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, side));
                    reach = Mathf.Max(reach, Vector3.Distance(point, selectable.transform.position));
                }
            }

            return reach;
        }
    }
}
