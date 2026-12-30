using FishNet.Object.Synchronizing;
using JetBrains.Annotations;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Abstract class implementing the IAdjacencyConnector interface. 
    /// Idea of this class is to provide a basic implementation for all adjacency connector working mostly
    /// on the same layer. This is because it uses the adjacencyMap, which consider only 8 possible connections.
    /// It should be generic enough to work as a base class for most IAdjacencyConnector working with same
    /// layer connections (so almost all of them).
    /// It leaves to child classes to implement isConnected method, as this may vary greatly from one connector
    /// to another.
    /// </summary>
    public abstract class AbstractHorizontalConnector : NetworkActor, IAdjacencyConnector
    {
        /// <summary>
        /// Is this a table ? A Door ? A carpet ? A pipe ?
        /// </summary>
        protected TileObjectGenericType _genericType;


        /// <summary>
        /// Is this a wooden table ? A glass table ? A poker table ?
        /// </summary>
        protected TileObjectSpecificType _specificType;

        /// <summary>
        /// Script that help with resolving the specific mesh a connectable should take.
        /// </summary>
        protected abstract IMeshAndDirectionResolver AdjacencyResolver { get; }

        /// <summary>
        /// A structure containing data regarding connection of this PlacedTileObject with all 8
        /// adjacent neighbours (cardinal and diagonal connections).
        /// </summary>
        protected AdjacencyMap _adjacencyMap;

        /// <summary>
        /// The specific mesh this connectable has.
        /// </summary>
        protected MeshFilter _filter;

        /// <summary>
        /// The Placed tile object linked to this connector. It's this placed object that this
        /// connector update.
        /// </summary>
        protected PlacedTileObject _placedObject;

        /// <summary>
        /// Found on first ask: a wall's rule is read before anything calls <see cref="Setup"/>, and an unset object reads
        /// as one on the station, whichever map it stands on.
        /// </summary>
        public PlacedTileObject PlacedObject
        {
            get
            {
                if (_placedObject == null)
                {
                    _placedObject = GetComponentInParent<PlacedTileObject>(true);
                }

                return _placedObject;
            }
        }

        /// <summary>
        /// A byte, representing the 8 possible connections with neighbours.
        /// </summary>
        private readonly SyncVar<byte> _syncedConnections = new();

        /// <summary>
        /// Upon Setup, this should stay true.
        /// </summary>
        private bool _initialized;

        /// <summary>
        /// Abstract method, as from one connector to another, the code to check for connection greatly changes.
        /// </summary>
        public abstract bool IsConnected(PlacedTileObject neighbourObject);

        public EventHandler<MeshDirectionInfo> OnMeshUpdate;

        protected override void OnAwake()
        {
            base.OnAwake();
            _syncedConnections.OnChange += SyncAdjacencies;
        }


        public override void OnStartClient()
        {
            base.OnStartClient();
            Setup();
            ApplyClientSyncedAdjacencies();
        }

        /// <summary>
        /// Simply set things up, including creating new references, and fetching generic and specific type
        /// from the associated scriptable object.
        /// </summary>
        protected void Setup()
        {
            if (!_initialized)
            {
                _adjacencyMap = new AdjacencyMap();
                _filter = GetComponent<MeshFilter>();

                if (PlacedObject == null)
                {
                    _genericType = TileObjectGenericType.None;
                    _specificType = TileObjectSpecificType.None;
                }
                else
                {
                    _genericType = _placedObject.GenericType;
                    _specificType = _placedObject.SpecificType;
                }
                _initialized = true;
            }
        }

        /// <summary>
        /// Update all connections around this connector, updating mesh and directions eventually.
        /// </summary>
        public virtual void UpdateAllConnections()
        {
            Setup();

            var neighbourObjects = GetNeighbours();

            bool changed = false;
            foreach (var neighbourObject in neighbourObjects)
            {
                _placedObject.NeighbourAtDirectionOf(neighbourObject, out Direction dir);
                changed |= UpdateSingleConnection(dir, neighbourObject, true);
            }

            if (changed)
            {
                UpdateMeshAndDirection();
            }
        }

        /// <summary>
        /// Update a single connection, in a specific direction. Eventually also update the neighbour connection.
        /// </summary>
        public virtual bool UpdateSingleConnection(Direction dir, PlacedTileObject neighbourObject, bool updateNeighbour)
        {
            Setup();

            bool isConnected = IsConnected(neighbourObject);

            bool isUpdated = _adjacencyMap.SetConnection(dir, new AdjacencyData(TileObjectGenericType.None, TileObjectSpecificType.None, isConnected));

            if (isUpdated)
            {
                neighbourObject?.UpdateSingleAdjacency(TileHelper.GetOpposite(dir), _placedObject, false);
                // SyncVar is server-authoritative — writing on a pure client logs FishNet
                // "Cannot complete operation as server when server is not active".
                // NetworkObject first — IsServer NREs when _networkObjectCache is null (EditMode).
                if (NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized)
                {
                    _syncedConnections.Value = _adjacencyMap.SerializeToByte();
                }

                UpdateMeshAndDirection();
            }

            return isUpdated;
        }

        /// <summary>
        /// Sync adjacency map on client, and update mesh and direction using this new map.
        /// </summary>
        private void SyncAdjacencies(byte oldValue, byte newValue, bool asServer)
        {
            if (!asServer)
            {
                Setup();
                ApplyClientSyncedAdjacencies();
            }
        }

        /// <summary>
        /// Applies the current replicated connection byte on clients (initial spawn and late join).
        /// </summary>
        protected void ApplyClientSyncedAdjacencies()
        {
            if (_adjacencyMap == null)
                return;

            _adjacencyMap.DeserializeFromByte(_syncedConnections.Value);
            UpdateMeshAndDirection();
        }

        /// <summary>
        /// Update the current mesh of the game object this connector is onto, as well
        /// as it's rotation.
        /// </summary>
        protected virtual void UpdateMeshAndDirection()
        {
            if (AdjacencyResolver == null) return;

            MeshDirectionInfo info = new();
            info = AdjacencyResolver.GetMeshAndDirection(_adjacencyMap);

            if (_filter == null)
            {
                Log.Warning(this, "Missing mesh {meshDirectionInfo}", Logs.Generic, info);
            }

            _filter.sharedMesh = info.Mesh;

            Quaternion localRotation = transform.localRotation;
            Vector3 eulerRotation = localRotation.eulerAngles;
            localRotation = Quaternion.Euler(eulerRotation.x, info.Rotation, eulerRotation.z);

            transform.localRotation = localRotation;

            OnMeshUpdate?.Invoke(this, info);
        }

        /// <summary>
        /// Sets a given direction blocked or unblocked. 
        /// If blocked, this means that it will no longer be allowed to connect on that direction (until further update).
        /// </summary>
        public void SetBlockedDirection(Direction dir, bool value)
        {
            _adjacencyMap.SetConnection(dir, new AdjacencyData(TileObjectGenericType.None, TileObjectSpecificType.None, value));
            UpdateMeshAndDirection();
        }

        /// <summary>
        /// Get all neighbour placed objects from this placed object.
        /// Return only existing neighbours. Neighbours here are adjacent (cardinal and diagonal)
        /// tile objects on the same layer.
        /// </summary>
        public virtual List<PlacedTileObject> GetNeighbours()
        {
            Setup();

            if (_placedObject == null)
                return new List<PlacedTileObject>();

            TileMap map = TileMaps.MapOf(_placedObject);
            if (map == null)
                return new List<PlacedTileObject>();

            if (_placedObject.tileObjectSO != null && _placedObject.tileObjectSO.IsMultiTile)
                return TileFootprint.NeighbourObjects(map, _placedObject);

            var neighbours = map
                .GetNeighbourPlacedObjects(_placedObject.Layer, TileFootprint.Position(map, _placedObject))
                .ToList();
            neighbours.RemoveAll(x => x == null);
            return neighbours;
        }
    }
}
