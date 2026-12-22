using FishNet.Object;
using SS3D.Logging;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: gibbing and dusting a creature or a bot (<see cref="Entities.Entity.TryServerGib"/>, /tg/
    /// <c>living/proc/gib</c> and <c>dust</c>). Either dies first, so a player in it leaves as a ghost. A creature bursts as
    /// a person does, scaled to its size: every client that sees it bursts it (<see cref="GibBroadcast"/>), its blood pours
    /// on the floor, and it is gone a moment later with no corpse item. A machine has no blood: gibbing one breaks it into
    /// its parts and sparks, as its death does (/tg/ bot <c>explode</c>). Dust leaves a pile of ash and nothing else, a
    /// machine's parts included (/tg/: dusting is worse than a gib).
    /// </summary>
    public static class CreatureGibbing
    {
        // Seconds the hidden body stays before it is despawned, so every client has hidden it first.
        private const float BodyLingers = 1.5f;

        // About the box a person's burst fills (m³): a body this big bursts as one.
        private const float PersonVolume = 0.45f;

        // The smallest share of a person's burst: a mouse still leaves a drop or two.
        private const float LeastShare = 0.01f;

        /// <summary>Server: gibs <paramref name="body"/>; <paramref name="refusal"/> says why not.</summary>
        public static bool TryServerGib(CreatureBody body, out string refusal)
        {
            if (!CanTake(body, "gib", out refusal))
            {
                return false;
            }

            NpcActor actor = body.Actor;
            bool machine = body.TryGetComponent(out INpcMind _);
            if (machine && actor.IsDead)
            {
                refusal = "it is already falling apart";
                return false;
            }

            if (!Dies(body, out refusal))
            {
                return false;
            }

            if (machine)
            {
                // Its death breaks it into its parts at its next step.
                Log.Information(body, "Gibbed {machine} at {position}", Logs.ServerOnly, actor.LogName, body.transform.position);
                return true;
            }

            actor.ServerLeaveNoRemains();
            Bounds whole = Extent(body, actor);
            float share = Mathf.Clamp(whole.size.x * whole.size.y * whole.size.z / PersonVolume, LeastShare, 1f);
            int seed = Random.Range(int.MinValue, int.MaxValue);
            GibPools.Add(whole, share, new System.Random(seed));
            NetworkObject networkObject = body.NetworkObject;
            body.ServerManager.Broadcast(networkObject, new GibBroadcast
            {
                Body = networkObject,
                Centre = whole.center,
                Extents = whole.extents,
                Seed = seed,
                Share = share,
            });

            Log.Information(body, "Gibbed {creature} at {position}, {share} of a person", Logs.ServerOnly, actor.LogName,
                whole.center, share);
            GibRunner.DespawnLater(networkObject, BodyLingers);
            return true;
        }

        /// <summary>Server: dusts <paramref name="body"/>; <paramref name="refusal"/> says why not.</summary>
        public static bool TryServerDust(CreatureBody body, out string refusal)
        {
            if (!CanTake(body, "dust", out refusal) || !Dies(body, out refusal))
            {
                return false;
            }

            NpcActor actor = body.Actor;
            actor.ServerLeaveNoRemains();
            Vector3 position = body.FeetPosition;
            int destroyed = HumanDusting.DestroyCarried(body.gameObject);
            HumanDusting.LeaveAsh(position);
            Log.Information(body, "Dusted {creature} at {position}, {destroyed} carried item(s) destroyed", Logs.ServerOnly,
                actor.LogName, position, destroyed);
            body.ServerManager.Despawn(body.NetworkObject);
            return true;
        }

        private static bool CanTake(CreatureBody body, string verb, out string refusal)
        {
            if (body == null || !body.IsServerInitialized)
            {
                refusal = $"only the server can {verb} a body";
                return false;
            }

            if (body.Actor.IsGone || !body.NetworkObject.IsSpawned)
            {
                refusal = "it is already gone";
                return false;
            }

            refusal = null;
            return true;
        }

        // It dies, if it lives, and a player in it leaves for a ghost. Where they couldn't, it stays a plain corpse.
        private static bool Dies(CreatureBody body, out string refusal)
        {
            if (!body.Actor.IsDead)
            {
                body.Actor.Health.ServerKill();
            }

            if (body.HasMind)
            {
                refusal = "it died, but its player couldn't leave it for a ghost";
                return false;
            }

            refusal = null;
            return true;
        }

        // The box its colliders fill; a ball of its body's radius where it has none.
        private static Bounds Extent(CreatureBody body, NpcActor actor)
        {
            bool any = false;
            Bounds whole = default;
            foreach (Collider collider in body.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<Item>() != null)
                {
                    continue;
                }

                if (any)
                {
                    whole.Encapsulate(collider.bounds);
                }
                else
                {
                    whole = collider.bounds;
                    any = true;
                }
            }

            if (!any)
            {
                float radius = actor.Profile != null ? actor.Profile.BodyRadius : 0.3f;
                whole = new Bounds(body.transform.position, Vector3.one * (radius * 2f));
            }

            return whole;
        }
    }
}
