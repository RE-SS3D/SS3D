using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Server: what a blast does to loose items (explosives-destruction.md §3). An item lying where the force is at least
    /// <see cref="DestroyForce"/> is destroyed with all it holds, and so is one in a locker or machine the blast destroys
    /// at that force; below it they survive. Only what lay there when the charge went off counts: what a gibbed body or a
    /// broken machine drops is left. A station-bound item and a live charge always survive.
    /// </summary>
    public sealed class BlastLooseItems
    {
        /// <summary>/tg/ <c>ex_act</c>: a heavy blast deals an object 100 to 250, a light one 10 to 90.</summary>
        public const float DestroyForce = 100f;

        private readonly List<(Item Item, TileCoord Tile)> _loose = new();

        /// <summary>Notes every loose item on <paramref name="mapId"/> before the blast resolves.</summary>
        public void Gather(ITileQueryService query, int mapId, float strongestForce)
        {
            _loose.Clear();
            if (query == null || strongestForce < DestroyForce)
            {
                return;
            }

            IReadOnlyList<Item> items = SceneRegistry<Item>.All;
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                if (item != null && item.IsServerInitialized && item.Holder.Kind == HolderKind.None)
                {
                    _loose.Add((item, query.WorldToTile(item.transform.position, mapId)));
                }
            }
        }

        /// <summary>
        /// Destroys the gathered items the blast hit hard enough. After the spread, so a tank has burst first. Returns how many
        /// went, what they held included.
        /// </summary>
        public int Destroy(IReadOnlyDictionary<TileCoord, float> forces)
        {
            int destroyed = 0;
            if (forces != null)
            {
                foreach ((Item item, TileCoord tile) in _loose)
                {
                    if (forces.TryGetValue(tile, out float force) && force >= DestroyForce
                        && item != null && item.Holder.Kind == HolderKind.None && !Survives(item))
                    {
                        destroyed += HumanDusting.DestroyItem(item);
                    }
                }
            }

            _loose.Clear();
            return destroyed;
        }

        /// <summary>
        /// Empties a placed object about to come off the map: its things fall loose or are destroyed (<see cref="Empty"/>), but
        /// what an <see cref="IKeepsContents"/> holds goes with it, all but the nuke disk, which moves away.
        /// </summary>
        public static void EmptyPlaced(PlacedTileObject placed, float force)
        {
            if (placed.TryGetComponent(out IKeepsContents _))
            {
                HumanDusting.DestroyCarried(placed.gameObject);
                return;
            }

            foreach (AttachedContainer container in placed.GetComponentsInChildren<AttachedContainer>(true))
            {
                // A stored backpack's contents belong to the backpack, not to this casing.
                if (container.GetComponentInParent<Item>() == null)
                {
                    Empty(container, force);
                }
            }
        }

        /// <summary>
        /// Empties the container of something about to come off the map: a blast of <paramref name="force"/> destroys what
        /// is in it from <see cref="DestroyForce"/> up, and the rest falls loose.
        /// </summary>
        public static void Empty(AttachedContainer container, float force)
        {
            if (force >= DestroyForce)
            {
                foreach (Item item in new List<Item>(container.Items))
                {
                    if (item != null && !Survives(item))
                    {
                        HumanDusting.DestroyItem(item);
                    }
                }
            }

            container.ReleaseForDestruction();
        }

        private static bool Survives(Item item) => item.TryGetComponent(out StationBound _)
            || (item.TryGetComponent(out TimedCharge charge) && charge.Armed)
            || (item.TryGetComponent(out SyndicateBomb bomb) && bomb.State.Armed);
    }
}
