#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// What a wall leaves standing when its glass breaks: a dual-grid window's empty frame, the grille under a glass panel
    /// (owner, 2026-12-05: "the player should fly out of the window through the wall"). It blocks walking like any
    /// wall, but a body or loose object that decompression wind is carrying passes through it, as through the hole it now
    /// is (<see cref="WindPassage"/>). Marks its own solid colliders; the prefab recipe adds it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WindPassable : MonoBehaviour
    {
        private static readonly HashSet<Collider> Colliders = new();

        private readonly List<Collider> _own = new();

        /// <summary>Whether <paramref name="collider"/> belongs to something wind carries things through.</summary>
        public static bool Contains(Collider collider) => collider != null && Colliders.Contains(collider);

        private void OnEnable()
        {
            _own.Clear();
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                if (collider.isTrigger)
                    continue;

                _own.Add(collider);
                Colliders.Add(collider);
            }
        }

        private void OnDisable()
        {
            foreach (Collider collider in _own)
                Colliders.Remove(collider);

            _own.Clear();
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Colliders.Count;
            Colliders.Clear();
            return found;
        }
    }
}
