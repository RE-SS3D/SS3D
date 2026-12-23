using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Server;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// Server side of the Select tool's Tile Groups panel: lists, saves and deletes the groups in <see cref="TileGroupStore"/>.
    /// They are files on the server's disk, so the rules are those of saving a map, for someone with the editor open.
    /// Placing one is an ordinary edit (<see cref="PlaceTileGroupCommand"/>). Made by itself when play starts, as
    /// broadcasts need no NetworkBehaviour (and <see cref="MapEditorSubSystem"/> is at its size cap).
    /// </summary>
    [AddComponentMenu("")]
    public sealed class MapEditorTileGroupsServer : MonoBehaviour
    {
        private ServerManager _serverManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Ensure()
        {
            GameObject holder = new("Map Editor Tile Groups") { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(holder, typeof(MapEditorTileGroupsServer));
            holder.AddComponent<MapEditorTileGroupsServer>();
        }

        private void Update()
        {
            // InstanceFinder logs and rescans the scenes on every miss, and this runs each frame.
            if (NetworkManager.Instances.Count == 0)
                return;

            ServerManager server = InstanceFinder.ServerManager;
            if (server == null || server == _serverManager)
                return;

            Unbind();
            _serverManager = server;
            _serverManager.RegisterBroadcast<TileGroupListRequest>(HandleList);
            _serverManager.RegisterBroadcast<TileGroupSaveRequest>(HandleSave);
            _serverManager.RegisterBroadcast<TileGroupDeleteRequest>(HandleDelete);
        }

        private void OnDestroy() => Unbind();

        private void Unbind()
        {
            if (_serverManager == null)
                return;

            _serverManager.UnregisterBroadcast<TileGroupListRequest>(HandleList);
            _serverManager.UnregisterBroadcast<TileGroupSaveRequest>(HandleSave);
            _serverManager.UnregisterBroadcast<TileGroupDeleteRequest>(HandleDelete);
            _serverManager = null;
        }

        private static void HandleList(NetworkConnection conn, TileGroupListRequest request, Channel channel)
        {
            if (IsAllowed(conn, out _))
                SendList(conn, string.Empty);
        }

        private static void HandleSave(NetworkConnection conn, TileGroupSaveRequest request, Channel channel)
        {
            if (!IsAllowed(conn, out string refusal))
            {
                Refuse(conn, refusal);
                return;
            }

            string name = TileGroupStore.CleanName(request.Name);
            if (name == null)
            {
                Refuse(conn, "Give the tile group a name first.");
                return;
            }

            if (!IsValidSelection(request.Cells) || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                Refuse(conn, "That selection can't be saved.");
                return;
            }

            MapEditorCommandContext ctx = new(tiles.CurrentMap, tiles.Loader, null)
            {
                SpawnPoints = tiles.SpawnPoints,
                GasMarkers = tiles.GasMarkers,
            };
            TileGroup group = TileGroupCapture.Capture(ctx, request.Cells, name, out refusal);
            if (group == null)
                Refuse(conn, refusal);
            else if (!TileGroupStore.Save(group))
                Refuse(conn, "The tile group could not be written to disk.");
            else
                SendList(conn, $"Saved tile group \"{name}\".");
        }

        private static void HandleDelete(NetworkConnection conn, TileGroupDeleteRequest request, Channel channel)
        {
            if (!IsAllowed(conn, out string refusal))
                Refuse(conn, refusal);
            else
                SendList(conn, TileGroupStore.Delete(request.Name) ? string.Empty : "That tile group is already gone.");
        }

        private static bool IsAllowed(NetworkConnection conn, out string refusal)
        {
            refusal = "Open the map editor to use tile groups.";
            if (conn == null || !MapEditorPermissions.TryAuthorize(conn)
                || !SubSystems.TryGet(out MapEditorSubSystem editor) || !editor.SetupTracker.IsEditing(conn.ClientId))
                return false;

            if (!MapEditorPermissions.TryAllowPersistence(out refusal))
                return false;

            if (!MapEditorPermissions.IsSandboxPlayer(conn))
                return true;

            refusal = MapEditorSandboxRules.DeniedMessage;
            return false;
        }

        private static bool IsValidSelection(Vector2Int[] cells) =>
            cells != null && cells.Length > 0 && cells.Length <= MapEditorPlacementRules.MaxDragCells
            && cells.All(cell => RpcInput.IsInStation(new Vector3(cell.x, 0f, cell.y)));

        private static void SendList(NetworkConnection conn, string notice) =>
            conn.Broadcast(new TileGroupListReply
            {
                Groups = TileGroupStore.LoadAll().Select(TileGroupSummary.Of).ToArray(),
                Notice = notice,
            });

        private static void Refuse(NetworkConnection conn, string reason)
        {
            if (conn != null)
                conn.Broadcast(new TileGroupListReply { Notice = reason });
        }
    }
}
