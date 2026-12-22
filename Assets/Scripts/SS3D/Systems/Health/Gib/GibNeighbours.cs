#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What one piece of gib debris touches that keeps waking it. <see cref="GibSettle"/> asks when a piece it puts to
    /// sleep is woken again and again where it lies.
    /// <para>
    /// Someone standing in it: a person's limb colliders are kinematic and follow their pose, which sways a little all the
    /// time, and a kinematic body that moves wakes everything it touches. One shin against a heap woke the whole heap every
    /// physics step, for as long as they stood there. The piece stops colliding with just the limbs that touch it, until
    /// they are <see cref="Apart"/> away again: walking back into it kicks it as before.
    /// </para>
    /// <para>
    /// A loose item that was there already: a knife rocking on a gut never sleeps either, so it is put to sleep with the
    /// gib's own pieces from then on (<see cref="GibSettle.AddLoose"/>).
    /// </para>
    /// </summary>
    internal sealed class GibNeighbours
    {
        // Metres between the colliders' boxes: counted as touching, and far enough to collide again.
        private const float Touching = 0.12f;
        private const float Apart = 0.3f;

        [RoundScoped]
        private static readonly Collider[] Found = new Collider[64];

        private static readonly List<Collider> Own = new();
        private static int PeopleLayer = -1;
        private static int Mask;

        private readonly List<(Collider Own, Collider Limb)> _pairs = new();

        /// <summary>Deals with whatever touches <paramref name="piece"/> or its links or bones and could keep waking it.</summary>
        public void LetLie(Rigidbody piece)
        {
            // Layers can't be looked up in a static initializer.
            if (PeopleLayer == -1)
            {
                PeopleLayer = LayerMask.NameToLayer("Characters");
                Mask = LayerMask.GetMask("Characters", "Items");
            }

            piece.GetComponentsInChildren(Own);
            foreach (Collider own in Own)
            {
                if (!own.enabled || own.isTrigger)
                {
                    continue;
                }

                Bounds near = own.bounds;
                near.Expand(Touching * 2f);
                int count = Physics.OverlapBoxNonAlloc(near.center, near.extents, Found, Quaternion.identity, Mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Rigidbody body = Found[i].attachedRigidbody;
                    bool moves = body != null && !body.isKinematic;
                    if (Found[i].gameObject.layer != PeopleLayer)
                    {
                        if (moves && body.transform.parent == null)
                        {
                            GibSettle.AddLoose(body);
                        }
                    }
                    else if (!moves)
                    {
                        // Someone lying limp isn't let through: they are one more heavy thing in the heap.
                        Physics.IgnoreCollision(own, Found[i], true);
                        if (!_pairs.Contains((own, Found[i])))
                        {
                            _pairs.Add((own, Found[i]));
                        }
                    }
                }
            }

            Own.Clear();
        }

        /// <summary>Collides again with whoever has stepped away.</summary>
        public void ReleaseParted() => Release(all: false);

        public void ReleaseAll() => Release(all: true);

        private void Release(bool all)
        {
            for (int i = _pairs.Count - 1; i >= 0; i--)
            {
                (Collider own, Collider limb) = _pairs[i];

                // A collider turned off forgets what it ignores by itself.
                if (IsOn(own) && IsOn(limb))
                {
                    Bounds near = own.bounds;
                    near.Expand(Apart * 2f);
                    if (!all && near.Intersects(limb.bounds))
                    {
                        continue;
                    }

                    Physics.IgnoreCollision(own, limb, false);
                }

                _pairs.RemoveAt(i);
            }
        }

        private static bool IsOn(Collider collider) => collider != null && collider.enabled && collider.gameObject.activeInHierarchy;

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Found, 0, Found.Length);
            return 0;
        }
    }
}
