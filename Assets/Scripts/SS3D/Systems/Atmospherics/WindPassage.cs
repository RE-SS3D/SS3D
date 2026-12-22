using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// One thing the wind moves (a body, a loose item) and the <see cref="WindPassable"/> colliders it is passing through.
    /// While the wind carrying it is strong enough to knock a body down (<see cref="AtmosWind.KnockdownSpeed"/>), it stops
    /// colliding with the passable colliders near it, so decompression pulls it out through an empty window frame or a
    /// grille. Once that wind has died away completely it collides with them again. Runs wherever the thing's physics
    /// runs (the owner for a living body, the server for items and unowned bodies); nothing about it is synced.
    /// </summary>
    public sealed class WindPassage
    {
        /// <summary>How near a passable collider must be to start passing it: a cell and a body's reach.</summary>
        public const float Reach = 2f;

        [RoundScoped]
        private static readonly Collider[] Nearby = new Collider[64];

        private readonly HashSet<Collider> _ignored = new();
        private List<Collider> _own;
        private bool _passing;

        /// <summary>Whether it is passing through passable colliders now.</summary>
        public bool IsPassing => _passing;

        /// <summary>The colliders it is ignoring now.</summary>
        public int IgnoredCount => _ignored.Count;

        /// <summary>
        /// Whether wind this strong carries things through passable colliders: knockdown strength to start, and until it
        /// has gone entirely, so a body in the frame when the gust eases isn't caught inside it.
        /// </summary>
        public static bool Carries(Vector3 wind, bool alreadyPassing) =>
            alreadyPassing ? wind.sqrMagnitude > 0f : wind.sqrMagnitude >= AtmosWind.KnockdownSpeed * AtmosWind.KnockdownSpeed;

        /// <summary>
        /// <see cref="Update(IReadOnlyList{Collider}, Vector3, Vector3)"/> for everything <paramref name="root"/> collides
        /// with, its colliders read once; nothing to do while the wind is still and it isn't passing.
        /// </summary>
        public void Update(Component root, Vector3 centre, Vector3 wind)
        {
            if (wind == Vector3.zero && !_passing)
                return;

            if (_own == null)
            {
                _own = new List<Collider>();
                root.GetComponentsInChildren(true, _own);
            }

            Update(_own, centre, wind);
        }

        /// <summary>
        /// Starts or keeps passing the passable colliders within <see cref="Reach"/> of <paramref name="centre"/> while
        /// <paramref name="wind"/> carries it, or collides with them again once it doesn't.
        /// </summary>
        public void Update(IReadOnlyList<Collider> own, Vector3 centre, Vector3 wind)
        {
            _passing = Carries(wind, _passing);
            if (!_passing)
            {
                Restore(own);
                return;
            }

            int count = Physics.OverlapSphereNonAlloc(centre, Reach, Nearby, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider passable = Nearby[i];
                if (!WindPassable.Contains(passable) || !_ignored.Add(passable))
                    continue;

                SetIgnored(own, passable, true);
            }
        }

        /// <summary>Collides with everything again (the wind stopped, or the thing is going away).</summary>
        public void Restore(IReadOnlyList<Collider> own)
        {
            _passing = false;
            if (_ignored.Count == 0)
                return;

            foreach (Collider passable in _ignored)
            {
                if (passable != null)
                    SetIgnored(own, passable, false);
            }

            _ignored.Clear();
        }

        private static void SetIgnored(IReadOnlyList<Collider> own, Collider passable, bool ignored)
        {
            for (int i = 0; i < own.Count; i++)
            {
                if (own[i] != null)
                    Physics.IgnoreCollision(own[i], passable, ignored);
            }
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Nearby, 0, Nearby.Length);
            return 0;
        }
    }
}
