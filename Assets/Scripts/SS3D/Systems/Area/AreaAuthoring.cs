using SS3D.Core.Behaviours;
using SS3D.Systems.Tile;
using System.Collections.Generic;
namespace SS3D.Systems.Area
{
    public sealed partial class AreaSubSystem
    {
        private AreaPaintingService _painting;
        public bool HasAuthoredAreas => _painting != null && _painting.HasAuthoredAreas;

        public AreaRecord CreateAuthoredRoom(string name = null)
        {
            if (this.RefuseOnClient()) return null;
            if (_painting == null) return null;
            AreaRecord room = new() { Id = _registry.AllocateId(), DisplayName = string.IsNullOrWhiteSpace(name) ? _painting.NextRoomName() : name.Trim(), ParentTag = "" };
            _registry.Register(room);
            _painting.HasAuthoredAreas = true;
            _painting.NotifyChanged();
            return room;
        }

        public void RestoreCreatedRoom(AreaRecord room)
        {
            if (this.RefuseOnClient()) return;
            _registry.Register(room);
            _painting.HasAuthoredAreas = true;
            _painting.NotifyChanged();
        }

        public void UndoCreatedRoom(AreaRecord room, bool wasAuthored)
        {
            if (this.RefuseOnClient()) return;
            if (!_registry.TryGet(room.Id, out AreaRecord current) || !ReferenceEquals(room, current)) return;
            _registry.Unregister(room.Id);
            _painting.HasAuthoredAreas = wasAuthored;
            _painting.NotifyChanged();
        }

        public bool TryPaintArea(ushort target, IReadOnlyList<UnityEngine.Vector2Int> tiles,
            out AreaPaintingService.AreaPaintChange change, out string error)
        {
            if (this.RefuseOnClient())
            {
                change = default;
                error = default;
                return false;
            }

            change = null;
            error = "Area system is not ready.";
            return _painting != null && _painting.TryPaint(target, tiles, out change, out error);
        }

        /// <summary>Gives each cell its room (0 for none), as the map editor's range moves carry rooms with their cells.</summary>
        public bool TryAssignRooms(IReadOnlyDictionary<UnityEngine.Vector2Int, ushort> rooms,
            out AreaPaintingService.AreaPaintChange change)
        {
            if (this.RefuseOnClient())
            {
                change = default;
                return false;
            }

            change = null;
            return _painting != null && _painting.TryAssign(rooms, out change);
        }

        private void HandleAuthoredAreasChanged()
        {
            InvalidateAreaMembershipIndexes();
            UpdateAreaLightingStates();
            NotifyAreaVisualsChanged();
        }

        public void ResetForMapClear()
        {
            if (this.RefuseOnClient()) return;
            // A shuttle's APCs outlive the station's map: their rooms are flooded again once the next one is there.
            _registeredApcs.RemoveAll(apc => _painting == null || !_painting.IsAboard(apc));
            _registry.Clear();
            _lightingStates.Clear();
            _equipmentPowered.Clear();
            _lightingSwitchOn.Clear();
            _overlapFlaggedApcs.Clear();
            _pendingSavedByApcPosition = null;
            _templateRestoreActive = false;
            _pendingLiveBoundaryRecompute = false;
            if (_painting != null) _painting.HasAuthoredAreas = false;
            InvalidateAreaMembershipIndexes();
            FloorVisualCache.Clear();
            _sent.Forget();
            RpcSyncAreaFloorVisuals(System.Array.Empty<SyncedAreaTint>(), System.Array.Empty<SyncedChunkAreaIds>());
            RpcSyncAreaNames(System.Array.Empty<ushort>(), System.Array.Empty<string>());
            RpcSyncAreaProfiles(System.Array.Empty<ushort>(), System.Array.Empty<string>(), System.Array.Empty<string>());
            PushLightingSnapshotToObservers();
        }
    }
}
