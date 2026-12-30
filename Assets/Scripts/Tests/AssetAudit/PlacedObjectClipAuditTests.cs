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
    /// No clip on a tile object moves the object its Animator is on when that is the placed object itself: the clip's
    /// position is absolute, so playing it takes the object off its tile to the middle of the map (the disposal outlet, every
    /// flush, playtest 2026-12). Delete the clip's root Position curve; animate a child instead.
    /// </summary>
    public sealed class PlacedObjectClipAuditTests
    {
        [Test]
        public void PlacedObjects_AreNotMovedByTheirOwnClips()
        {
            List<string> moved = new();
            int clips = 0;
            foreach (TileObjectSo so in AssetAuditUtilities.AllTileObjectSo())
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id));
                if (prefab == null || !prefab.TryGetComponent(out Animator animator) || animator.runtimeAnimatorController == null)
                {
                    continue;
                }

                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips.Where(clip => clip != null).Distinct())
                {
                    clips++;
                    if (AnimationUtility.GetCurveBindings(clip).Any(curve => curve.path.Length == 0 && curve.type == typeof(Transform)
                        && curve.propertyName.StartsWith("m_LocalPosition")))
                    {
                        moved.Add($"{so.name}: {AssetDatabase.GetAssetPath(clip)}");
                    }
                }
            }

            Assert.Greater(clips, 0, "No tile object with a clip was found, so nothing was checked");
            Assert.IsEmpty(moved, "These clips move the placed object itself:\n" + string.Join("\n", moved));
        }
    }
}
