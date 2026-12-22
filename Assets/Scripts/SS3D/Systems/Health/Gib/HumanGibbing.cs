#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Coimbra;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: bursts a human body into pieces. It dies first (brain death, the one death trigger), whatever it carried
    /// is thrown loose, its body parts are spawned as items and thrown out, its organs after them over the next few frames
    /// (<see cref="GibOrgans"/>), its blood is poured on the floor as it comes down (<see cref="GibPools"/>), every client
    /// that sees it bursts it (<see cref="GibBroadcast"/>, <see cref="GibRemains"/>: blood in the body's shape, chunks and
    /// splats, only a look), and the body is taken away a moment later. Each body part starts where its own
    /// bone was on the body and takes the body's look (<see cref="BodyPartLook"/>); an arm comes off with its hand or apart
    /// from it, a leg with its foot or apart, by chance. A part already cut off stays where it lies and is not spawned again.
    /// </summary>
    public static class HumanGibbing
    {
        // Seconds the hidden body stays before it is despawned, so every client has hidden it first.
        private const float BodyLingers = 1.5f;

        // Seconds until a body taken away without a burst despawns: a few network ticks.
        private const float QuietlyLingers = 0.1f;

        private static readonly HashSet<NetworkObject> Bursting = new();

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

            // Dying hands the player to a ghost. Where that failed they are still in there, and bursting the body would leave
            // them in one that is hidden and gone: it stays a plain corpse instead.
            if (body.TryGetComponent(out Entity entity) && entity.HasMind)
            {
                Bursting.Remove(body);
                refusal = "it died, but its player couldn't leave it for a ghost";
                return false;
            }

            HealthSnapshot snapshot = health.Snapshot;
            Still(health.gameObject);
            ThrowCarried(health.gameObject, whole, random);
            int pieces = ThrowPieces(health, zones, whole, snapshot, random);
            GibPools.Add(whole, snapshot.Pools.BloodVolumeRatio, random);

            // What the body held leaves through metabolism; its pools of blood come back out of it (Decision 83).
            if (health.TryGetComponent(out BodyReagents reagents))
            {
                reagents.ServerRelease(MatterAccount.Metabolism);
            }

            health.ServerManager.Broadcast(body, new GibBroadcast
            {
                Body = body,
                Centre = whole.center,
                Extents = whole.extents,
                Seed = seed,
                Share = 1f,
            });

            Log.Information(health, "Gibbed {body} at {position} into {pieces} pieces", Logs.ServerOnly, health.name,
                whole.center, pieces);
            GibRunner.DespawnLater(body, BodyLingers);
            refusal = null;
            return true;
        }

        /// <summary>Server: whether <paramref name="body"/> has burst and is only waiting, hidden, to be taken away.</summary>
        public static bool HasBurst(NetworkObject body) => body != null && Bursting.Contains(body);

        /// <summary>
        /// Server: takes a person's body away without a burst, a moment from now, for a player who was turned into something
        /// else. What it carried is left on the floor.
        /// </summary>
        internal static void ServerRemoveQuietly(NetworkObject body)
        {
            Bursting.Add(body);
            ReleaseCarried(body.gameObject);
            Still(body.gameObject);
            GibRunner.DespawnLater(body, QuietlyLingers);
        }

        /// <summary>Server: takes a gibbed body away.</summary>
        internal static void ServerRemoveBody(NetworkObject body)
        {
            Bursting.Remove(body);
            if (body == null || !body.IsSpawned || !body.IsServerInitialized)
            {
                return;
            }

            // Despawn alone: the body destroys itself once despawned. On a host FishNet keeps it until the host's own
            // client has seen the despawn; destroying it here as well left every gibbed body in that list for good.
            body.ServerManager.Despawn(body);
        }

        // Where each zone of the body is, and the whole of it, from the colliders combat aims at.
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

        // Everything worn and held comes loose where it is.
        private static List<Item> ReleaseCarried(GameObject body)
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

            return carried;
        }

        // Everything worn and held comes loose and is thrown, gently, out of the burst.
        private static void ThrowCarried(GameObject body, Bounds whole, System.Random random)
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            Vector2 speed = catalog != null ? catalog.PieceSpeed * 0.5f : new Vector2(1f, 2f);
            foreach (Item item in ReleaseCarried(body))
            {
                Throw(item, whole.center, speed, 0f, random);
            }
        }

        // The body parts now, the organs over the next frames. Returns how many of both there are.
        private static int ThrowPieces(HumanHealthController health, Dictionary<BodyZone, Bounds> zones, Bounds whole,
            HealthSnapshot snapshot, System.Random random)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            bool hasHead = !snapshot.IsZoneSevered(BodyZone.Head);
            int organs = GibOrgans.Add(zones, whole, hasHead, random);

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

                ThrowPiece(item, whole.center, random);
            }

            return organs + parts.Count;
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
                return items.SpawnItem(id, inside, Quaternion.identity, isLogged: false);
            }

            Transform root = prefab.transform;
            Quaternion boneTurn = Quaternion.Inverse(root.rotation) * partBone.rotation;
            Vector3 boneOffset = Quaternion.Inverse(root.rotation) * (partBone.position - root.position);
            Quaternion rotation = bodyBone.rotation * Quaternion.Inverse(boneTurn);
            return items.SpawnItem(id, bodyBone.position - rotation * boneOffset, rotation, isLogged: false);
        }

        /// <summary>Server: throws a body part or organ out of a body whose middle is <paramref name="middle"/>.</summary>
        internal static void ThrowPiece(Item piece, Vector3 middle, System.Random random)
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            Vector2 speed = catalog != null ? catalog.PieceSpeed : new Vector2(2f, 4.5f);
            Throw(piece, middle, speed, catalog != null ? catalog.PieceSpin : 2f, random);
        }

        // How far under the wall tops a thrown item's pivot must peak: the item's own height stands above its pivot.
        private const float ItemClearance = 0.3f;

        // Outwards from the middle of the body and up, at a speed between the two given, spinning up to `spin` turns a second.
        private static void Throw(Item item, Vector3 middle, Vector2 speed, float spin, System.Random random)
        {
            if (item == null || !item.TryGetComponent(out Rigidbody rigidbody))
            {
                return;
            }

            Vector3 outwards = item.transform.position - middle;
            outwards.y = 0f;
            outwards = outwards.sqrMagnitude > 1e-4f ? outwards.normalized : GibRemains.OnSphere(random);
            outwards = (outwards + GibRemains.OnSphere(random) * 0.5f + Vector3.up * 0.8f).normalized;
            // The ceiling collider sits above the dual-grid walls (2 m), so a piece thrown high would clear them and land next door,
            // or come to rest on a wall's top. Its position is its pivot, not its top (a cap worn on the head starts near the wall
            // tops already), so the flight peaks well under them: 30 cm, not 10.
            Vector3 velocity = StationBounds.UnderWallTops(item.transform.position,
                outwards * GibRemains.Range(random, speed.x, speed.y), Physics.gravity, ItemClearance);
            // Some organs are authored kinematic (the brain, heart and lungs); loose, a launch makes them physical.
            if (item.ServerLaunch(velocity,
                    GibRemains.OnSphere(random) * (spin * Mathf.PI * 2f * (float)random.NextDouble())))
            {
                GibSettle.AddLoose(rigidbody);
            }
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Bursting.Count;
            Bursting.Clear();
            return found;
        }
    }
}
