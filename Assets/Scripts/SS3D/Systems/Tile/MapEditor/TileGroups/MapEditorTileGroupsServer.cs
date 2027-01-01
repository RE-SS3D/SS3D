using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Server;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// Server side of the Templates tool: lists, reads, saves and changes the templates in <see cref="TileGroupStore"/>.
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
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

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
            _serverManager.RegisterBroadcast<TileGroupPreviewRequest>(HandlePreview);
            _serverManager.RegisterBroadcast<TileGroupEditRequest>(HandleEdit);
        }

        private void OnDestroy() => Unbind();

        private void Unbind()
        {
            if (_serverManager == null)
                return;

            _serverManager.UnregisterBroadcast<TileGroupListRequest>(HandleList);
            _serverManager.UnregisterBroadcast<TileGroupSaveRequest>(HandleSave);
            _serverManager.UnregisterBroadcast<TileGroupPreviewRequest>(HandlePreview);
            _serverManager.UnregisterBroadcast<TileGroupEditRequest>(HandleEdit);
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
                Refuse(conn, "Give the template a name first.");
                return;
            }

            if (!System.Enum.IsDefined(typeof(TileGroupUse), request.Use) || !TryReadMap(request.Cells, out MapEditorCommandContext ctx))
            {
                Refuse(conn, "That box can't be saved.");
                return;
            }

            TileGroup group = TileGroupCapture.Capture(ctx, request.Cells, name, out refusal, request.Use, request.Kind, request.Dock);
            if (group == null || !TryTakePlace(request.Over, name, out refusal) || !TileGroupStore.Save(group, out refusal))
                Refuse(conn, refusal);
            else
                SendList(conn, $"Saved {name}.", name);
        }

        /// <summary>Saved over a template under another name: that one is renamed first, so it stays in its folder.</summary>
        private static bool TryTakePlace(string over, string name, out string refusal)
        {
            refusal = null;
            string old = TileGroupStore.CleanName(over);
            return old == null || !TileGroupStore.Exists(old) || TileGroupStore.Exists(name) || TileGroupStore.Rename(old, name, out refusal);
        }

        private static void HandlePreview(NetworkConnection conn, TileGroupPreviewRequest request, Channel channel)
        {
            TileGroupPreviewReply reply = new() { Id = request.Id, Doors = System.Array.Empty<Vector2Int>() };
            if (!IsAllowed(conn, out reply.Refusal))
            {
                Refuse(conn, reply.Refusal);
                return;
            }

            reply.Refusal = "That box can't be saved.";
            TileGroupOutline outline = TryReadMap(request.Cells, out MapEditorCommandContext ctx)
                ? TileGroupOutline.Read(ctx, request.Cells, request.Use, out reply.Refusal)
                : null;
            if (outline != null)
            {
                reply.Template = TileGroupSummary.Of(outline);
                reply.Corner = outline.Corner;
                reply.Doors = outline.Doors.Select(door => door.cell).ToArray();
            }

            conn.Broadcast(reply);
        }

        private static void HandleEdit(NetworkConnection conn, TileGroupEditRequest request, Channel channel)
        {
            if (!IsAllowed(conn, out string refusal))
            {
                Refuse(conn, refusal);
                return;
            }

            refusal = "That can't be done to a template.";
            bool done = request.Edit switch
            {
                TileGroupEdit.Delete => TileGroupStore.Delete(request.Name, out refusal),
                TileGroupEdit.Rename => TileGroupStore.Rename(request.Name, request.NewName, out refusal),
                TileGroupEdit.MakeOfficial => TileGroupStore.SetOfficial(request.Name, true, out refusal),
                TileGroupEdit.MakeUnofficial => TileGroupStore.SetOfficial(request.Name, false, out refusal),
                _ => false,
            };
            SendList(conn, done ? string.Empty : refusal);
        }

        /// <summary>The map as the commands read it, when the cells asked about are ones a template may take.</summary>
        private static bool TryReadMap(Vector2Int[] cells, out MapEditorCommandContext ctx)
        {
            ctx = null;
            if (!IsValidSelection(cells) || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
                return false;

            ctx = new MapEditorCommandContext(tiles.CurrentMap, tiles.Loader, null)
            {
                SpawnPoints = tiles.SpawnPoints,
                GasMarkers = tiles.GasMarkers,
                Rooms = SubSystems.TryGet(out AreaSubSystem areas) ? new MapEditorRooms(areas, tiles.CurrentMap) : null,
            };
            return true;
        }

        private static bool IsAllowed(NetworkConnection conn, out string refusal)
        {
            refusal = "Open the map editor to use templates.";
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

        private static void SendList(NetworkConnection conn, string notice, string saved = "") =>
            conn.Broadcast(new TileGroupListReply
            {
                Groups = TileGroupStore.LoadAll().Select(TileGroupSummary.Of).ToArray(),
                Notice = notice,
                Saved = saved,
                CanEditOfficial = TileGroupStore.CanEditOfficial,
            });

        private static void Refuse(NetworkConnection conn, string reason)
        {
            if (conn != null)
                conn.Broadcast(new TileGroupListReply { Notice = reason });
        }
    }
}
