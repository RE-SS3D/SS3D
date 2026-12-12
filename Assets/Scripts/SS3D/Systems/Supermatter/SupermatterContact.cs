using System.Collections.Generic;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// Finds what is touching the crystal (/tg/ <c>Bumped</c> and <c>hitby</c>): bodies walking, crawling, dragged or
    /// thrown into it, and loose items dropped or thrown onto it. A thin shell around the crystal's own solid colliders,
    /// so standing on the next tile never counts; only pressing into it does. Ghosts have no body and pass.
    /// </summary>
    public sealed class SupermatterContact
    {
        /// <summary>How far past the crystal's colliders a touch reaches (m).</summary>
        public const float Margin = 0.08f;

        /// <summary>Half size of the shell when the crystal has no collider of its own (m).</summary>
        public static readonly Vector3 FallbackHalfExtents = new(0.55f, 1f, 0.55f);

        private Collider[] _hits = new Collider[32];
        private readonly HashSet<Object> _seen = new();

        public readonly List<HumanHealthController> Bodies = new();
        public readonly List<Item> Items = new();

        /// <summary>The crystal's own solid colliders, as one box, grown by <see cref="Margin"/>.</summary>
        public static Bounds Shell(GameObject crystal)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (Collider collider in crystal.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled)
                    continue;

                if (!any)
                    bounds = collider.bounds;
                else
                    bounds.Encapsulate(collider.bounds);
                any = true;
            }

            if (!any)
                return new Bounds(crystal.transform.position + Vector3.up * FallbackHalfExtents.y, FallbackHalfExtents * 2f);

            bounds.Expand(Margin * 2f);
            return bounds;
        }

        /// <summary>Fills <see cref="Bodies"/> and <see cref="Items"/> with what is inside <paramref name="shell"/>.</summary>
        public void Sweep(Bounds shell, GameObject crystal)
        {
            Bodies.Clear();
            Items.Clear();
            _seen.Clear();
            int count = Physics.OverlapBoxNonAlloc(shell.center, shell.extents, _hits, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            // A full buffer may have cut something touching it: grow it and ask again.
            while (count == _hits.Length)
            {
                _hits = new Collider[_hits.Length * 2];
                count = Physics.OverlapBoxNonAlloc(shell.center, shell.extents, _hits, Quaternion.identity,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore);
            }
            for (int i = 0; i < count; i++)
            {
                Collider hit = _hits[i];
                if (hit == null || hit.transform.IsChildOf(crystal.transform))
                    continue;

                HumanHealthController body = hit.GetComponentInParent<HumanHealthController>();
                if (body != null)
                {
                    if (_seen.Add(body))
                        Bodies.Add(body);
                    continue;
                }

                Item item = hit.GetComponentInParent<Item>();
                if (item != null && item.Container == null && _seen.Add(item))
                    Items.Add(item);
            }
        }
    }
}
