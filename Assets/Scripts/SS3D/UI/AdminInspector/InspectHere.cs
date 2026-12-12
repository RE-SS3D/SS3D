using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.UI.AdminInspector
{
    /// <summary>One chip of the Here row: a thing under the mouse the admin can switch the panel to.</summary>
    public readonly struct HereChip
    {
        public HereChip(InspectTarget target, string name, string icon)
        {
            Target = target;
            Name = name;
            Icon = icon;
        }

        public InspectTarget Target { get; }
        public string Name { get; }
        public string Icon { get; }
    }

    /// <summary>
    /// The Here row (Decision 4), built on the client: the topmost <see cref="Selectable"/>, then further ones on the same
    /// camera ray, then what contains the top one (a held item's holder, a stored item's box), then the tile under the
    /// first hit. Each spawned thing shows once, by its root network object, and the row stops at <see cref="MaxChips"/>.
    /// A floor or plating is the tile itself, so its chip is the tile's: a click on bare floor opens the tile.
    /// </summary>
    public static class InspectHere
    {
        public const int MaxChips = 4;
        private const float RayLength = 60f;
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>The Here row for a click: <paramref name="top"/> first, then the ray's other hits, then its container.</summary>
        public static List<HereChip> Build(Selectable top, Ray ray)
        {
            List<GameObject> candidates = new();
            if (top != null)
            {
                candidates.Add(top.gameObject);
            }

            int count = Physics.RaycastNonAlloc(ray, Hits, RayLength, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(Hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                Selectable selectable = Hits[i].collider != null ? Hits[i].collider.GetComponentInParent<Selectable>() : null;
                if (selectable != null)
                {
                    candidates.Add(selectable.gameObject);
                }
            }

            if (top != null)
            {
                Item item = top.GetComponentInParent<Item>();
                if (item != null && item.Container != null && item.Container.NetworkObject != null)
                {
                    candidates.Add(item.Container.NetworkObject.gameObject);
                }
            }

            TileCoord? tile = null;
            if (count > 0)
            {
                tile = TileCoord.At(Hits[0].point, MapId());
            }
            else if (top != null)
            {
                tile = TileCoord.At(top.transform.position, MapId());
            }

            return FromCandidates(candidates, tile);
        }

        /// <summary>
        /// Chips for <paramref name="candidates"/> in order: one per root network object, at most <see cref="MaxChips"/>, then
        /// <paramref name="tile"/>'s. A floor or plating stands for its tile: the tile's chip takes its place.
        /// </summary>
        public static List<HereChip> FromCandidates(IEnumerable<GameObject> candidates, TileCoord? tile = null)
        {
            List<HereChip> chips = new();
            HashSet<NetworkObject> seen = new();
            bool tileShown = false;
            int room = tile.HasValue ? MaxChips - 1 : MaxChips;
            foreach (GameObject candidate in candidates)
            {
                NetworkObject found = candidate != null ? candidate.GetComponentInParent<NetworkObject>() : null;
                if (found == null)
                {
                    continue;
                }

                NetworkObject root = AdminInspectorSubSystem.RootOf(found);
                if (!seen.Add(root))
                {
                    continue;
                }

                PlacedTileObject placed = root.GetComponent<PlacedTileObject>();
                if (IsGround(placed))
                {
                    if (!tileShown)
                    {
                        tileShown = true;
                        chips.Add(TileChip(new TileCoord(placed.MapId, placed.WorldOrigin)));
                    }
                }
                else if (chips.Count < room)
                {
                    chips.Add(new HereChip(InspectTarget.ForObject(root.ObjectId), NameOf(root.gameObject), IconOf(root.gameObject)));
                }
            }

            if (!tileShown && tile.HasValue)
            {
                chips.Add(TileChip(tile.Value));
            }

            return chips;
        }

        public static HereChip TileChip(TileCoord tile) => new(InspectTarget.ForTile(tile), TileInspectorKind.NameOf(tile), "hatch");

        /// <summary>A floor or plating: what a click on bare floor hits, which the tile shows as a layer.</summary>
        private static bool IsGround(PlacedTileObject placed) =>
            placed != null && (placed.Layer == TileLayer.Plenum
                || (placed.Layer == TileLayer.Turf && placed.GenericType is TileObjectGenericType.Floor or TileObjectGenericType.Plenum));

        private static int MapId() =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null ? tiles.CurrentMap.MapId : 0;

        /// <summary>The short name a chip shows: an item's name, else the object's name without "(Clone)".</summary>
        public static string NameOf(GameObject root)
        {
            Item item = root.GetComponent<Item>();
            return item != null && !string.IsNullOrEmpty(item.Name) ? item.Name : GenericInspectorKind.DisplayName(root);
        }

        private static string IconOf(GameObject root)
        {
            if (root.GetComponent<Entity>() != null)
            {
                return "user";
            }

            if (root.GetComponent<SS3D.Systems.Furniture.AirLockOpener>() != null)
            {
                return "door";
            }

            return root.GetComponent<Item>() != null ? "box" : "cube";
        }

        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new();

            public int Compare(RaycastHit x, RaycastHit y) => x.distance.CompareTo(y.distance);
        }
    }

    /// <summary>
    /// The panel's back arrow: a link or a Here chip remembers where the panel was; back returns there. Client-side only;
    /// a target that has gone is skipped by the server's refusal like any other.
    /// </summary>
    public sealed class InspectHistory
    {
        public const int MaxDepth = 16;
        private readonly List<InspectTarget> _back = new();

        public bool CanGoBack => _back.Count > 0;

        public int Depth => _back.Count;

        /// <summary>Remembers <paramref name="from"/> before the panel moves to another target.</summary>
        public void Push(InspectTarget from)
        {
            if (!from.IsValid || (_back.Count > 0 && _back[^1].Equals(from)))
            {
                return;
            }

            _back.Add(from);
            if (_back.Count > MaxDepth)
            {
                _back.RemoveAt(0);
            }
        }

        public bool TryPop(out InspectTarget target)
        {
            if (_back.Count == 0)
            {
                target = default;
                return false;
            }

            target = _back[^1];
            _back.RemoveAt(_back.Count - 1);
            return true;
        }

        public void Clear() => _back.Clear();
    }
}
