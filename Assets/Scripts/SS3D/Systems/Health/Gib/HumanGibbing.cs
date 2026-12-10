using System.Collections.Generic;
using Coimbra;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: bursts a human body into pieces. It dies first (brain death, the one death trigger), whatever it carried
    /// is thrown loose, its organs and body parts are spawned as items and thrown out, every client that sees it bursts
    /// it (<see cref="GibBroadcast"/>, <see cref="GibRemains"/>: splats and rope guts, only a look), and the body is
    /// taken away a moment later. Each body part starts where its own bone was on the body and takes the body's look
    /// (<see cref="BodyPartLook"/>); an arm comes off with its hand or apart from it, a leg with its foot or apart, by
    /// chance. A part already cut off stays where it lies and is not spawned again.
    /// </summary>
    public static class HumanGibbing
    {
        // Seconds the hidden body stays before it is despawned, so every client has hidden it first.
        private const float BodyLingers = 1.5f;

        private static readonly HashSet<NetworkObject> Bursting = new();

        // The organs a body is thrown apart into, and the zone each comes out of.
        private static readonly (string Id, BodyZone Zone)[] Organs =
        {
            (Items.HumanBrain, BodyZone.Head),
            (Items.HumanEye, BodyZone.Head),
            (Items.HumanEye, BodyZone.Head),
            (Items.HumanHeart, BodyZone.Chest),
            (Items.HumanLungLeft, BodyZone.Chest),
            (Items.HumanLungRight, BodyZone.Chest),
            (Items.HumanLiver, BodyZone.Groin),
            (Items.HumanStomach, BodyZone.Groin),
            (Items.HumanIntestineSmall, BodyZone.Groin),
            (Items.HumanIntestineLarge, BodyZone.Groin),
        };

        // Each limb: the item it is whole, and the two it comes apart into, with the human bone each item's root bone is.
        private static readonly Limb[] Limbs =
        {
            new(BodyZone.LeftArm, (Items.HumanArmLeftHand, "upper_arm_l"), (Items.HumanArmLeft, "upper_arm_l"),
                (Items.HumanHandLeft, "hand_l")),
            new(BodyZone.RightArm, (Items.HumanArmRightHand, "upper_arm_r"), (Items.HumanArmRight, "upper_arm_r"),
                (Items.HumanHandRight, "hand_r")),
            new(BodyZone.LeftLeg, (Items.HumanLegLeftFoot, "thigh_l"), (Items.HumanLegLeft, "thigh_l"),
                (Items.HumanFootLeft, "foot_l")),
            new(BodyZone.RightLeg, (Items.HumanLegRightFoot, "thigh_r"), (Items.HumanLegRight, "thigh_r"),
                (Items.HumanFootRight, "foot_r")),
        };

        private readonly struct Limb
        {
            public Limb(BodyZone zone, (string Id, string Bone) whole, (string Id, string Bone) upper, (string Id, string Bone) end)
            {
                Zone = zone;
                Whole = whole;
                Upper = upper;
                End = end;
            }

            public BodyZone Zone { get; }

            public (string Id, string Bone) Whole { get; }

            public (string Id, string Bone) Upper { get; }

            public (string Id, string Bone) End { get; }
        }

        /// <summary>Server: gibs the body <paramref name="health"/> belongs to; <paramref name="refusal"/> says why not.</summary>
        public static bool TryServerGib(HumanHealthController health, out string refusal)
        {
            using ProfilerMarker.AutoScope scope = GibProfiling.ServerGib.Auto();
            if (health == null || !health.IsServerInitialized)
            {
                refusal = "only the server can gib a body";
                return false;
            }

            NetworkObject body = health.NetworkObject;
            if (body == null || !body.IsSpawned || !Bursting.Add(body))
            {
                refusal = "it is already bursting";
                return false;
            }

            Dictionary<BodyZone, Bounds> zones = ZoneBounds(health, out Bounds whole);
            int seed = Random.Range(int.MinValue, int.MaxValue);
            System.Random random = new(seed);

            if (health.Snapshot.State != HealthState.Dead)
            {
                health.ForceBrainDeath();
            }

            HealthSnapshot snapshot = health.Snapshot;
            Still(health.gameObject);
            ThrowCarried(health.gameObject, whole, random);
            ThrowPieces(health, zones, whole, snapshot, random);
            PourPools(whole, random);

            health.ServerManager.Broadcast(body, new GibBroadcast
            {
                Body = body,
                Centre = whole.center,
                Extents = whole.extents,
                Seed = seed,
            });

            Log.Information(health, "Gibbed {body} at {position}", Logs.ServerOnly, health.name, whole.center);
            GibRunner.DespawnLater(body, BodyLingers);
            refusal = null;
            return true;
        }

        /// <summary>Server: takes a gibbed body away, unless a player is still in it (the ghost hand-off failed).</summary>
        internal static void ServerRemoveBody(NetworkObject body)
        {
            Bursting.Remove(body);
            if (body == null || !body.IsSpawned || !body.IsServerInitialized)
            {
                return;
            }

            if (body.TryGetComponent(out Entity entity) && entity.Mind != null && entity.Mind != Mind.Empty)
            {
                Log.Warning(body, "Gibbed {body} still has a mind; leaving it", Logs.ServerOnly, body.name);
                return;
            }

            // Despawn alone: the body destroys itself once despawned. On a host FishNet keeps it until the host's own
            // client has seen the despawn; destroying it here as well left every gibbed body in that list for good.
            body.ServerManager.Despawn(body);
        }

        // Where each zone of the body is, and the whole of it, from the colliders combat aims at.
        // The blood that was in it: three pools on the floor, the biggest where it stood and two thrown off roughly opposite
        // ways, each stopped short of a wall in its way. The floor liquid spreads them from there.
        private static void PourPools(Bounds whole, System.Random random)
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            if (catalog == null || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            Vector3 feet = new(whole.center.x, whole.min.y + 0.1f, whole.center.z);
            liquids.ServerPour(feet, catalog.PoolLitres.x);

            float turn = GibRemains.Range(random, 0f, 360f);
            for (int pool = 1; pool < 3; pool++)
            {
                float angle = (turn + pool * 180f + GibRemains.Range(random, -50f, 50f)) * Mathf.Deg2Rad;
                Vector3 way = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float reach = GibRemains.Range(random, catalog.PoolReach.x, catalog.PoolReach.y);
                Vector3 low = feet + Vector3.up * 0.2f;
                if (FloorLiquidGround.RaycastSolid(low, way, reach, out RaycastHit wall))
                {
                    reach = Mathf.Max(wall.distance - 0.15f, 0f);
                }

                liquids.ServerPour(feet + way * reach, catalog.PoolLitres[pool]);
            }
        }

        private static Dictionary<BodyZone, Bounds> ZoneBounds(HumanHealthController health, out Bounds whole)
        {
            Dictionary<BodyZone, Bounds> zones = new();
            bool any = false;
            whole = default;
            foreach (ZoneTargetCollider target in health.GetComponentsInChildren<ZoneTargetCollider>())
            {
                if (!target.TryGetComponent(out Collider collider) || !collider.enabled)
                {
                    continue;
                }

                Bounds bounds = collider.bounds;
                zones[target.Zone] = zones.TryGetValue(target.Zone, out Bounds zone) ? Grown(zone, bounds) : bounds;
                whole = any ? Grown(whole, bounds) : bounds;
                any = true;
            }

            if (!any)
            {
                Vector3 feet = health.transform.position;
                whole = new Bounds(feet + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.5f));
            }

            return zones;
        }

        private static Bounds Grown(Bounds bounds, Bounds by)
        {
            bounds.Encapsulate(by);
            return bounds;
        }

        // The body stops colliding and moving, so what is thrown out of it isn't pushed back out of its insides.
        private static void Still(GameObject body)
        {
            foreach (Collider collider in body.GetComponentsInChildren<Collider>())
            {
                if (collider.GetComponentInParent<Item>() == null)
                {
                    collider.enabled = false;
                }
            }

            foreach (Rigidbody rigidbody in body.GetComponentsInChildren<Rigidbody>())
            {
                if (rigidbody.GetComponentInParent<Item>() == null)
                {
                    rigidbody.isKinematic = true;
                }
            }
        }

        // Everything worn and held comes loose and is thrown, gently, out of the burst.
        private static void ThrowCarried(GameObject body, Bounds whole, System.Random random)
        {
            List<Item> carried = new();
            foreach (AttachedContainer container in body.GetComponentsInChildren<AttachedContainer>())
            {
                if (container.GetComponentInParent<Item>() != null)
                {
                    continue;
                }

                foreach (Item item in container.Items)
                {
                    if (item != null)
                    {
                        carried.Add(item);
                    }
                }

                container.ReleaseForDestruction();
            }

            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            Vector2 speed = catalog != null ? catalog.PieceSpeed * 0.5f : new Vector2(1f, 2f);
            foreach (Item item in carried)
            {
                Throw(item, whole.center, speed, 0f, random);
            }
        }

        private static void ThrowPieces(HumanHealthController health, Dictionary<BodyZone, Bounds> zones, Bounds whole,
            HealthSnapshot snapshot, System.Random random)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            Vector2 speed = catalog != null ? catalog.PieceSpeed : new Vector2(2f, 4.5f);
            float spin = catalog != null ? catalog.PieceSpin : 2f;
            bool hasHead = !snapshot.IsZoneSevered(BodyZone.Head);

            foreach ((string id, BodyZone zone) in Organs)
            {
                if (zone != BodyZone.Head || hasHead)
                {
                    Spawn(items, id, zones, zone, whole, speed, spin, random);
                }
            }

            // The body parts, each from where its bone was and bent as the body stood: the head and torso, a limb whole
            // or in two by chance.
            GameObject body = health.gameObject;
            Dictionary<string, Transform> skeleton = Skeleton(health);
            float wholeChance = catalog != null ? catalog.WholeLimbChance : 0.5f;
            List<(string Id, string Bone)> parts = new() { (Items.HumanTorso, "hips") };
            if (hasHead)
            {
                parts.Add((Items.HumanHead, "head"));
            }
            foreach (Limb limb in Limbs)
            {
                if (snapshot.IsZoneSevered(limb.Zone))
                {
                    continue;
                }

                if (random.NextDouble() < wholeChance)
                {
                    parts.Add(limb.Whole);
                }
                else
                {
                    parts.Add(limb.Upper);
                    parts.Add(limb.End);
                }
            }

            Vector2 blood = catalog != null ? catalog.GibbedBlood : new Vector2(0.3f, 0.55f);
            foreach ((string id, string bone) in parts)
            {
                Item item = SpawnAtBone(items, id, skeleton.TryGetValue(bone, out Transform at) ? at : null, bone, whole, random);
                BodyPartLook.ServerCopy(item, body, GibRemains.Range(random, blood.x, blood.y));
                BodyPartBones bones = item != null ? item.GetComponentInChildren<BodyPartBones>(true) : null;
                if (bones != null && at != null)
                {
                    bones.PoseLike(skeleton);
                }

                Throw(item, whole.center, speed, spin, random);
            }
        }

        // The body's own bones by name: only the armature's, not the switched-off bones of the parts nested in it.
        private static Dictionary<string, Transform> Skeleton(HumanHealthController health)
        {
            HumanoidRigReferences rig = health.GetComponent<HumanoidRigReferences>();
            Transform armature = rig != null && rig.ArmatureRoot != null ? rig.ArmatureRoot : health.transform.Find("HumanArmature");
            Dictionary<string, Transform> bones = new();
            if (armature == null)
            {
                return bones;
            }

            foreach (Transform bone in armature.GetComponentsInChildren<Transform>(true))
            {
                bones.TryAdd(bone.name, bone);
            }

            return bones;
        }

        // A body part item put so its root bone lies where the body's bone of that name is: the part comes off the body
        // as it stood. Anywhere in the body when either bone is missing.
        private static Item SpawnAtBone(ItemSubSystem items, string id, Transform bodyBone, string bone, Bounds whole,
            System.Random random)
        {
            Item prefab = Assets.Get<Item>(AssetDatabases.Items, id);
            Transform partBone = prefab != null ? BodyPartBones.FindBone(prefab.transform, bone) : null;
            if (bodyBone == null || partBone == null)
            {
                Vector3 inside = whole.center + Vector3.Scale(GibRemains.InsideSphere(random), whole.extents * 0.5f);
                return items.SpawnItem(id, inside, Quaternion.identity);
            }

            Transform root = prefab.transform;
            Quaternion boneTurn = Quaternion.Inverse(root.rotation) * partBone.rotation;
            Vector3 boneOffset = Quaternion.Inverse(root.rotation) * (partBone.position - root.position);
            Quaternion rotation = bodyBone.rotation * Quaternion.Inverse(boneTurn);
            return items.SpawnItem(id, bodyBone.position - rotation * boneOffset, rotation);
        }

        private static Item Spawn(ItemSubSystem items, string id, Dictionary<BodyZone, Bounds> zones, BodyZone zone,
            Bounds whole, Vector2 speed, float spin, System.Random random)
        {
            Bounds from = zones.TryGetValue(zone, out Bounds bounds) ? bounds : whole;
            Vector3 at = from.center + Vector3.Scale(GibRemains.InsideSphere(random), from.extents * 0.5f);
            Quaternion rotation = Quaternion.Euler(GibRemains.Range(random, 0f, 360f), GibRemains.Range(random, 0f, 360f),
                GibRemains.Range(random, 0f, 360f));
            Item item = items.SpawnItem(id, at, rotation);
            Throw(item, whole.center, speed, spin, random);
            return item;
        }

        // Outwards from the middle of the body and up, at a speed between the two given, spinning up to `spin` turns a second.
        private static void Throw(Item item, Vector3 middle, Vector2 speed, float spin, System.Random random)
        {
            if (item == null || !item.TryGetComponent(out Rigidbody rigidbody))
            {
                return;
            }

            // Some organs are authored kinematic (the brain, heart and lungs); loose, they fall like anything dropped.
            if (rigidbody.isKinematic)
            {
                item.Unfreeze();
                if (rigidbody.isKinematic)
                {
                    return;
                }
            }

            Vector3 outwards = item.transform.position - middle;
            outwards.y = 0f;
            outwards = outwards.sqrMagnitude > 1e-4f ? outwards.normalized : GibRemains.OnSphere(random);
            outwards = (outwards + GibRemains.OnSphere(random) * 0.5f + Vector3.up * 0.8f).normalized;
            rigidbody.linearVelocity = outwards * GibRemains.Range(random, speed.x, speed.y);
            rigidbody.angularVelocity = GibRemains.OnSphere(random) * (spin * Mathf.PI * 2f * (float)random.NextDouble());
            GibSettle.AddLoose(rigidbody);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Bursting.Clear();
        }
    }
}
