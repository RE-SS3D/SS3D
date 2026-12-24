using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    public enum EmitterBeamHitKind : byte
    {
        /// <summary>Nothing in range: the beam fades out.</summary>
        None = 0,

        /// <summary>Something solid stopped it.</summary>
        Blocked = 1,

        /// <summary>It burned someone.</summary>
        Living = 2,

        /// <summary>The crystal (or another absorber) swallowed it.</summary>
        Absorbed = 3,
    }

    /// <summary>Where one emitter shot ends.</summary>
    public struct EmitterBeamHit
    {
        public EmitterBeamHitKind Kind;
        public Vector3 Point;
        public Vector3 Normal;
        public HumanHealthController Health;
        public BodyZone Zone;
        public IHitscanAbsorber Absorber;
    }

    /// <summary>
    /// An emitter's hitscan (/tg/ <c>beam/emitter/hitscan</c>, PASSGLASS): it passes windows, items and triggers, and
    /// ends on the first body, absorber or anything else solid. Windows sit on the Walls layer with the walls, so
    /// they're told apart by tile name (<see cref="TileOccupancyEvaluator.IsWindow"/>) rather than by a layer mask.
    /// </summary>
    public static class EmitterBeam
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[64];
        private static readonly Comparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        // As RangedStructuralHitResolver: reach volumes, UI and sight-only occluders don't stop a shot. Asked for per shot:
        // CodeWarmup sets up statics on its own thread, where a development player refuses to look layers up.
        private static int Mask => StationBounds.WithoutCeiling(
            ~LayerMask.GetMask("Ignore Raycast", "UI", "TransparentFX", "Water", "VisionOccluder"));

        public static EmitterBeamHit Resolve(Vector3 origin, Vector3 direction, float range, Transform emitter)
        {
            var result = new EmitterBeamHit { Kind = EmitterBeamHitKind.None, Point = origin + direction * range, Normal = -direction };
            var ray = new Ray(origin, direction);
            int itemsLayer = LayerMask.NameToLayer("Items");
            int count = Physics.RaycastNonAlloc(ray, Hits, range, Mask, QueryTriggerInteraction.Ignore);
            Array.Sort(Hits, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                Collider collider = hit.collider;
                if (collider == null || (emitter != null && collider.transform.IsChildOf(emitter)) || collider.gameObject.layer == itemsLayer)
                    continue;

                IHitscanAbsorber absorber = collider.GetComponentInParent<IHitscanAbsorber>();
                if (absorber != null)
                {
                    result.Kind = EmitterBeamHitKind.Absorbed;
                    result.Absorber = absorber;
                    return Land(result, hit, direction);
                }

                HumanHealthController health = collider.GetComponentInParent<HumanHealthController>();
                if (health != null)
                {
                    result.Kind = EmitterBeamHitKind.Living;
                    result.Health = health;
                    result.Zone = ZoneTargetResolver.TryResolveHoverZone(ray, null, range, out BodyZone zone, out HumanHealthController zoned, out _, out _)
                        && zoned == health ? zone : BodyZone.Chest;
                    return Land(result, hit, direction);
                }

                if (TileOccupancyEvaluator.IsWindow(collider.GetComponentInParent<PlacedTileObject>()))
                    continue;

                result.Kind = EmitterBeamHitKind.Blocked;
                return Land(result, hit, direction);
            }

            return result;
        }

        private static EmitterBeamHit Land(EmitterBeamHit result, RaycastHit hit, Vector3 direction)
        {
            result.Point = hit.point;
            result.Normal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal : -direction;
            return result;
        }
    }
}
