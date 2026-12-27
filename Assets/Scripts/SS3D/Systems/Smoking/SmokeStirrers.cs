using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// What smoke meets: the bodies, items and doors near a cloud. One that moves drags the smoke along and shoves it aside; smoke
    /// slides off one that stands still. Looks only, on each client by itself.
    /// </summary>
    internal sealed class SmokeStirrers
    {
        private const int Most = 64;

        /// <summary>Seconds between looks for what is near.</summary>
        private const float LookSeconds = 0.15f;

        /// <summary>Metres round a moving thing that the air moves with it.</summary>
        private const float Wake = 0.16f;

        /// <summary>Slower than this it stirs nothing, m/s; a faster one than the other end stirs no harder.</summary>
        private const float SlowestStir = 0.12f;
        private const float FastestStir = 6f;

        /// <summary>A trigger wider than this is a zone, not a limb.</summary>
        private const float WidestTrigger = 1.5f;

        private readonly Collider[] _found = new Collider[Most];
        private readonly List<Stirrer> _near = new(Most);
        private float _untilLook;

        private sealed class Stirrer
        {
            public Collider Collider;
            public Bounds Bounds;
            public Vector3 Velocity;
            public float Speed;
            public bool IsSolid;
            public bool IsFound;
        }

        /// <summary>Finds what is near <paramref name="smoke"/>, now and then, and how fast each of them moves.</summary>
        public void Follow(Bounds smoke, float deltaTime)
        {
            _untilLook -= deltaTime;
            if (_untilLook <= 0f)
            {
                _untilLook = LookSeconds;
                Look(smoke);
            }

            for (int i = _near.Count - 1; i >= 0; i--)
            {
                Stirrer stirrer = _near[i];
                if (stirrer.Collider == null || !stirrer.Collider.enabled)
                {
                    _near.RemoveAt(i);
                    continue;
                }

                Bounds now = stirrer.Collider.bounds;
                Vector3 moved = now.center - stirrer.Bounds.center;
                stirrer.Bounds = now;
                stirrer.Velocity = Vector3.ClampMagnitude(moved / Mathf.Max(deltaTime, 0.001f), FastestStir);
                stirrer.Speed = stirrer.Velocity.magnitude;
            }
        }

        /// <summary>
        /// What the things near do to smoke that went from <paramref name="before"/> to <paramref name="at"/>. Returns how hard it
        /// was stirred, 0 for not at all.
        /// </summary>
        public float Stir(Vector3 before, ref Vector3 at, ref Vector3 velocity, float deltaTime)
        {
            float stirred = 0f;
            foreach (Stirrer stirrer in _near)
            {
                float reach = stirrer.Speed > SlowestStir ? Wake : 0f;
                float away = stirrer.Bounds.SqrDistance(at);
                if (away > reach * reach)
                {
                    continue;
                }

                if (reach > 0f)
                {
                    float pull = 1f - (Mathf.Sqrt(away) / reach);
                    Vector3 aside = (at - stirrer.Bounds.center).normalized * (stirrer.Speed * 0.45f);
                    velocity = Vector3.Lerp(velocity, (stirrer.Velocity * 0.7f) + aside, pull * (1f - Mathf.Exp(-9f * deltaTime)));
                    stirred = Mathf.Max(stirred, pull * stirrer.Speed);
                }

                if (stirrer.IsSolid && away <= 0f && (stirrer.Collider.ClosestPoint(at) - at).sqrMagnitude < 1e-8f)
                {
                    // Inside it: back out, and on along its surface.
                    Vector3 off = before - stirrer.Collider.ClosestPoint(before);
                    off = off.sqrMagnitude > 1e-8f ? off.normalized : (at - stirrer.Bounds.center).normalized;
                    velocity -= Mathf.Min(0f, Vector3.Dot(velocity, off)) * off;
                    velocity += off * 0.15f;
                    at = before + (off * 0.005f);
                }
            }

            return stirred;
        }

        private void Look(Bounds smoke)
        {
            int count = Physics.OverlapBoxNonAlloc(smoke.center, smoke.extents + (Vector3.one * 0.5f), _found, Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            foreach (Stirrer stirrer in _near)
            {
                stirrer.IsFound = false;
            }

            for (int i = 0; i < count; i++)
            {
                Collider found = _found[i];
                _found[i] = null;
                Bounds bounds = found.bounds;
                if (found is CharacterController || (found.isTrigger && bounds.size.magnitude > WidestTrigger))
                {
                    continue;
                }

                Stirrer known = _near.Find(stirrer => stirrer.Collider == found);
                if (known == null)
                {
                    known = new Stirrer
                    {
                        Collider = found,
                        Bounds = bounds,

                        // Unity finds no closest point on a hollow mesh.
                        IsSolid = !found.isTrigger && (found is not MeshCollider mesh || mesh.convex),
                    };
                    _near.Add(known);
                }

                known.IsFound = true;
            }

            _near.RemoveAll(stirrer => !stirrer.IsFound);
        }
    }
}
