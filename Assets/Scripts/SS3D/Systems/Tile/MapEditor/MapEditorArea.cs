using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Audio;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    public sealed partial class MapEditorSubSystem
    {
        private readonly System.Collections.Generic.Dictionary<NetworkConnection, AreaRecord> _inspectedRooms = new();

        private ushort _selectedPaintAreaId;

        [TargetRpc]
        private void TargetRefreshAreaProperties(NetworkConnection conn)
        {
            if (_active && IsRoomCategory && _selectedPaintAreaId != 0)
                RpcInspectSelectedArea(_selectedPaintAreaId, _viewModel.OpenPopover == "area", LocalConnection);
        }

        private void OnAreaApplyRequested(Vector3 position, string roomName, string department, string ambience, string lighting, ulong access, bool needsNoPower, AreaAiAccess aiAccess) =>
            RpcApplyArea(_selectedPaintAreaId, roomName, department, ambience, lighting, access, needsNoPower, aiAccess, LocalConnection);

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcInspectArea(Vector3 position, bool showEditor, bool useConstruct, NetworkConnection conn = null)
        {
            if (!RpcInput.IsInStation(position) || !MapEditorPermissions.TryAuthorize(conn))
                return;
            if (!SubSystems.TryGet(out AreaSubSystem areas) ||
                !areas.TryGetAreaForWorldPosition(position, out AreaRecord room))
            {
                TargetToast(conn, "No room here. Create a room and paint its tiles, or select an existing room.");
                return;
            }
            _inspectedRooms[conn] = room;
            TargetAreaProperties(conn, room.Id.Value, position, room.DisplayName, room.ParentTag, room.AmbienceProfileId, room.LightProfileId, room.DefaultRequiredAccess.Value, room.NeedsNoPower, room.AiAccess, showEditor, useConstruct);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcInspectSelectedArea(ushort areaId, bool showEditor, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn)) return;
            if (!SubSystems.TryGet(out AreaSubSystem areas) || !areas.TryGetArea(new AreaId(areaId), out AreaRecord room))
            {
                _inspectedRooms.Remove(conn);
                TargetClearAreaSelection(conn);
                return;
            }
            _inspectedRooms[conn] = room;
            TargetAreaProperties(conn, room.Id.Value, Vector3.zero, room.DisplayName, room.ParentTag, room.AmbienceProfileId, room.LightProfileId, room.DefaultRequiredAccess.Value, room.NeedsNoPower, room.AiAccess, showEditor);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcApplyArea(ushort areaId, string roomName, string department, string ambience, string lighting, ulong access,
            bool needsNoPower, AreaAiAccess aiAccess, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;
            if (string.IsNullOrWhiteSpace(roomName) || roomName.Length > 80)
            {
                TargetToast(conn, "Enter a room name (up to 80 characters).");
                return;
            }
            ulong known = 0;
            foreach (AccessLevel level in System.Enum.GetValues(typeof(AccessLevel)))
                known |= (ulong)level;
            if ((access & ~known) != 0)
            {
                TargetToast(conn, "Unknown access requirement.");
                return;
            }
            if (!System.Enum.IsDefined(typeof(AreaAiAccess), aiAccess) || !SubSystems.TryGet(out AreaSubSystem areas) ||
                !areas.TryGetArea(new AreaId(areaId), out AreaRecord room) ||
                !_inspectedRooms.TryGetValue(conn, out AreaRecord inspected) || !ReferenceEquals(room, inspected))
            {
                TargetToast(conn, "Room changed. Select it again.");
                return;
            }
            EnsureCommandServiceBound();
            if (!_commandService.Execute(new EditAreaPropertiesCommand(areas, room,
                    roomName.Trim(), AreaDepartments.Normalize(department),
                    AmbienceProfileCatalog.Instance.TryGet(ambience, out AmbienceProfile profile) ? profile.Id : string.Empty,
                    LightProfiles.Normalize(lighting), access, needsNoPower, aiAccess), conn.ClientId))
                return;
            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, true);
            TargetToast(conn, "Room properties applied. Save the map to keep them.");
            TargetAreaProperties(conn, room.Id.Value, Vector3.zero, room.DisplayName, room.ParentTag, room.AmbienceProfileId, room.LightProfileId, room.DefaultRequiredAccess.Value, room.NeedsNoPower, room.AiAccess);
        }

        [TargetRpc]
        private void TargetAreaProperties(NetworkConnection conn, ushort areaId, Vector3 position, string roomName,
            string department, string ambience, string lighting, ulong access, bool needsNoPower, AreaAiAccess aiAccess, bool showEditor = true, bool useConstruct = false)
        {
            if (_active && IsRoomCategory)
            {
                _selectedPaintAreaId = areaId;
                _viewModel.AreaRoomName = roomName;
                _viewModel.AreaRoomId = areaId;
                if (useConstruct) OnToolSelected(MapEditorTool.Edit);
                if (showEditor) _view.ShowAreaProperties(position, roomName, department, access, ambience, lighting, needsNoPower, aiAccess);
                else _viewModel.NotifyChanged();
            }
        }

        [TargetRpc]
        private void TargetClearAreaSelection(NetworkConnection conn) => ClearAreaSelection();

        private void ClearAreaSelection()
        {
            CancelAreaStroke();
            _selectedPaintAreaId = 0;
            _viewModel.AreaRoomName = "New room";
            _viewModel.AreaRoomId = 0;
            _view?.CloseAreaProperties();
            _viewModel.NotifyChanged();
        }
    }
}
