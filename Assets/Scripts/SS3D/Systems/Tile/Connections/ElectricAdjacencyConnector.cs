using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Base class for stuff that should connect in an electric circuit. 
    /// </summary>
    public abstract class ElectricAdjacencyConnector : NetworkActor, IAdjacencyConnector, IAdjacencyClearNeighbours
    {
        /// <summary>
        /// The placed object for this disposal pipe.
        /// </summary>
        protected PlacedTileObject PlacedObject;
        protected bool Initialized;

        protected virtual void Setup()
        {
            if (!Initialized)
            {
                PlacedObject = GetComponent<PlacedTileObject>();
                Initialized = true;
            }
        }

        public List<PlacedTileObject> GetNeighbours()
        {
            Setup();
            return ElectricNeighbourLookup.GetNeighbours(PlacedObject);
        }

        public List<PlacedTileObject> GetClearNeighbours()
        {
            Setup();
            return ElectricNeighbourLookup.GetNearNeighbours(PlacedObject);
        }

        public bool IsConnected(PlacedTileObject neighbourObject)
        {
            return neighbourObject?.Connector is ElectricAdjacencyConnector;
        }

        public abstract void UpdateAllConnections();

        public abstract bool UpdateSingleConnection(Direction dir, PlacedTileObject neighbourObject, bool updateNeighbour);
    }

    /// <summary>
    /// Shared neighbour discovery for electric connectors (same-tile devices plus cardinal layer neighbours).
    /// </summary>
    internal static class ElectricNeighbourLookup
    {
        private static readonly TileLayer[] FurnitureLayers = { TileLayer.FurnitureBase, TileLayer.FurnitureTop };

        public static List<PlacedTileObject> GetNeighbours(PlacedTileObject placedObject)
        {
            if (placedObject == null)
                return new List<PlacedTileObject>();

            HashSet<PlacedTileObject> neighbours = NearDevices(placedObject);
            foreach (PlacedTileObject neighbour in ElectricCableConnectivity.GetCableLinkedDevices(placedObject))
            {
                neighbours.Add(neighbour);
            }

            neighbours.Remove(placedObject);
            neighbours.RemoveWhere(x => x == null || FloorAnchor.IsLoose(x));
            return neighbours.ToList();
        }

        /// <summary><see cref="GetNeighbours"/> without the cable run: the devices on the same tile and beside it.</summary>
        public static List<PlacedTileObject> GetNearNeighbours(PlacedTileObject placedObject)
        {
            if (placedObject == null)
                return new List<PlacedTileObject>();

            HashSet<PlacedTileObject> neighbours = NearDevices(placedObject);
            neighbours.Remove(placedObject);
            neighbours.RemoveWhere(x => x == null || FloorAnchor.IsLoose(x));
            return neighbours.ToList();
        }

        private static HashSet<PlacedTileObject> NearDevices(PlacedTileObject placedObject)
        {
            List<PlacedTileObject> near = new();
            AddObjectsNear(SubSystems.TryGet(out TileSubSystem tileSystem) ? tileSystem.CurrentMap : null, placedObject, near);
            return new HashSet<PlacedTileObject>(near.Where(x => x.TryGetComponent(out IElectricDevice _)));
        }

        /// <summary>
        /// Everything placed on <paramref name="placedObject"/>'s tile and, on its own layer, on the four tiles beside it,
        /// electric or not and itself included. The one rule for which objects are near enough to join;
        /// <see cref="ElectricGraph"/> applies it to all devices at once (<c>ElectricGraphTests</c> holds the two together).
        /// </summary>
        public static void AddObjectsNear(TileMap map, PlacedTileObject placedObject, List<PlacedTileObject> into)
        {
            if (map == null || placedObject == null)
                return;

            // Prefer WorldOrigin — transform can lag; after TileMap.Clear the chunk dict is empty while
            // FishNet despawn is still pending, so GetChunk may return null (MetaStation import). Hit 2026-07-28.
            Vector3 position = new(placedObject.WorldOrigin.x, 0f, placedObject.WorldOrigin.y);
            TileChunk chunk = map.GetChunk(position);
            if (chunk == null)
                return;

            Vector2Int local = chunk.GetXY(position);
            foreach (TileLayer layer in TileHelper.GetTileLayers())
                chunk.GetTileLocation(layer, local.x, local.y).AddPlacedObjectsTo(into);

            // Both furniture layers count as one: a cell charger on a table still links to the machine beside it.
            if (FurnitureStacking.IsFurnitureLayer(placedObject.Layer))
            {
                foreach (TileLayer layer in FurnitureLayers)
                    AddObjectsBeside(map, layer, position, into);
            }
            else
            {
                AddObjectsBeside(map, placedObject.Layer, position, into);
            }
        }

        /// <summary>Whether objects on these layers join from one tile to the next: the same layer, the two furniture layers as one.</summary>
        public static bool JoinsBeside(TileLayer layer, TileLayer other) =>
            layer == other || (FurnitureStacking.IsFurnitureLayer(layer) && FurnitureStacking.IsFurnitureLayer(other));

        private static void AddObjectsBeside(TileMap map, TileLayer layer, Vector3 position, List<PlacedTileObject> into)
        {
            AddObjectsAt(map, layer, position + Vector3.forward, into);
            AddObjectsAt(map, layer, position + Vector3.right, into);
            AddObjectsAt(map, layer, position + Vector3.back, into);
            AddObjectsAt(map, layer, position + Vector3.left, into);
        }

        private static void AddObjectsAt(TileMap map, TileLayer layer, Vector3 position, List<PlacedTileObject> into)
        {
            map.GetChunk(position)?.GetTileObject(layer, position).AddPlacedObjectsTo(into);
        }
    }
}
