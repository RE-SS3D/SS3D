using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Maps gameplay zones to nested body-part prefabs and executes severance visuals and world drops.
    /// </summary>
    public class HumanAnatomyController : MonoBehaviour
    {
        private static readonly Dictionary<BodyZone, string> DefaultRootObjectNames = new()
        {
            { BodyZone.Head, "HumanHead" },
            { BodyZone.LeftArm, "HumanArmLeft" },
            { BodyZone.RightArm, "HumanArmRight" },
            { BodyZone.LeftLeg, "HumanLegLeft" },
            { BodyZone.RightLeg, "HumanLegRight" },
        };

        private static readonly Dictionary<BodyZone, string> DefaultSeveredItemIds = new()
        {
            { BodyZone.Head, Items.HumanHead },
            { BodyZone.LeftArm, Items.HumanArmLeft },
            { BodyZone.RightArm, Items.HumanArmRight },
            { BodyZone.LeftLeg, Items.HumanLegLeft },
            { BodyZone.RightLeg, Items.HumanLegRight },
        };

        // The bone each severable zone hangs from. Hiding the part's renderers leaves the clothes over it (one jumpsuit
        // mesh spans five zones, and gloves and shoes sit outside the part), so severing also collapses this bone, which
        // takes everything skinned or parented below it: a stopgap until the body has proper stumps (owner 2026-12-15).
        private static readonly Dictionary<BodyZone, string> ZoneBoneNames = new()
        {
            { BodyZone.Head, "head" },
            { BodyZone.LeftArm, "upper_arm_l" },
            { BodyZone.RightArm, "upper_arm_r" },
            { BodyZone.LeftLeg, "thigh_l" },
            { BodyZone.RightLeg, "thigh_r" },
        };

        // Almost nothing rather than zero, so code that inverts a bone's matrix or measures it never divides by zero.
        private const float CollapsedBoneScale = 0.001f;

        private HumanHealthController _health;
        private readonly Dictionary<BodyZone, AnatomyNode> _zoneRoots = new();
        private readonly HashSet<BodyZone> _visualSeverApplied = new();

        public void Initialize(HumanHealthController health)
        {
            _health = health;
            BuildZoneRootMap();
        }

        public static bool IsSeverableZone(BodyZone zone)
        {
            return zone is BodyZone.Head
                or BodyZone.LeftArm
                or BodyZone.RightArm
                or BodyZone.LeftLeg
                or BodyZone.RightLeg;
        }

        public void ApplyVisualSeverance(BodyZone zone)
        {
            if (!IsSeverableZone(zone) || _visualSeverApplied.Contains(zone))
            {
                return;
            }

            _visualSeverApplied.Add(zone);

            BodyPhysics physics = BodyPhysics.Of(_health.gameObject);
            if (_zoneRoots.TryGetValue(zone, out AnatomyNode root))
            {
                root.ApplySeveredVisuals(physics);
            }

            SeverZoneColliders(zone, physics);
            CollapseZoneBone(FindChildTransform(_health.transform, "HumanArmature"), zone);
        }

        public void ExecuteServerSeverance(BodyZone zone)
        {
            ApplyVisualSeverance(zone);
            SpawnSeveredDrop(zone);

            // Losing the head is death (health.md): the player leaves for a ghost, and the head is only an item.
            if (zone == BodyZone.Head)
            {
                _health.ForceBrainDeath();
            }
        }

        private void BuildZoneRootMap()
        {
            _zoneRoots.Clear();
            AnatomyNode[] nodes = _health.GetComponentsInChildren<AnatomyNode>(true);
            for (int i = 0; i < nodes.Length; i++)
            {
                AnatomyNode node = nodes[i];
                if (!node.IsDetachable || !IsSeverableZone(node.PrimaryZone) || IsChildOfSameZone(node))
                {
                    continue;
                }

                _zoneRoots.TryAdd(node.PrimaryZone, node);
            }

            foreach (KeyValuePair<BodyZone, string> entry in DefaultRootObjectNames)
            {
                if (_zoneRoots.ContainsKey(entry.Key))
                {
                    continue;
                }

                Transform child = FindChildTransform(_health.transform, entry.Value);
                if (child != null && child.TryGetComponent(out AnatomyNode node))
                {
                    _zoneRoots[entry.Key] = node;
                }
            }
        }

        private bool IsChildOfSameZone(AnatomyNode node)
        {
            Transform parent = node.transform.parent;
            while (parent != null && parent != _health.transform)
            {
                if (parent.TryGetComponent(out AnatomyNode parentNode)
                    && parentNode.IsDetachable
                    && parentNode.PrimaryZone == node.PrimaryZone)
                {
                    return true;
                }

                parent = parent.parent;
            }

            return false;
        }

        private static Transform FindChildTransform(Transform root, string objectName)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name == objectName)
                {
                    return transforms[i];
                }
            }

            return null;
        }

        // Searched under the armature only: the parts nested in the body name their own bones "Bone <name>", but a held
        // item or a garment could still be called "head".
        /// <summary>Collapses the bone <paramref name="zone"/> hangs from under <paramref name="armature"/>, and returns it; null for none.</summary>
        internal static Transform CollapseZoneBone(Transform armature, BodyZone zone)
        {
            if (armature == null || !ZoneBoneNames.TryGetValue(zone, out string boneName))
            {
                return null;
            }

            Transform bone = FindChildTransform(armature, boneName);
            if (bone != null)
            {
                bone.localScale = Vector3.one * CollapsedBoneScale;
            }

            return bone;
        }

        private void SeverZoneColliders(BodyZone zone, BodyPhysics physics)
        {
            ZoneTargetCollider[] colliders = _health.GetComponentsInChildren<ZoneTargetCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i].Zone != zone)
                {
                    continue;
                }

                Collider physicsCollider = colliders[i].GetComponent<Collider>();
                if (physicsCollider != null)
                {
                    physics.Sever(physicsCollider);
                }
            }
        }

        private void SpawnSeveredDrop(BodyZone zone)
        {
            if (!_zoneRoots.TryGetValue(zone, out AnatomyNode root))
            {
                return;
            }

            Transform anchor = root.SeverAnchor;
            Vector3 position = anchor.position;
            Quaternion rotation = anchor.rotation;

            ItemSubSystem itemSystem = SubSystems.Get<ItemSubSystem>();
            Item dropPrefab = root.ResolveSeveredDropPrefab();
            if (dropPrefab != null && dropPrefab.Asset)
            {
                BodyPartLook.ServerCopy(itemSystem.SpawnItem(dropPrefab.Asset.Id, position, rotation), _health.gameObject);
                return;
            }

            if (DefaultSeveredItemIds.TryGetValue(zone, out string itemId))
            {
                BodyPartLook.ServerCopy(itemSystem.SpawnItem(itemId, position, rotation), _health.gameObject);
            }
        }
    }
}
