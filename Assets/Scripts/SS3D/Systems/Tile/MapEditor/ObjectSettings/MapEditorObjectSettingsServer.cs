#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.ObjectSettings
{
    /// <summary>
    /// Server side of the Select tool's Settings panel: answers <see cref="ObjectSettingsRequest"/> with a placed object's
    /// <see cref="IEditableSetup"/> fields and applies <see cref="ObjectSettingsEdit"/> inside
    /// <see cref="MapEditorSetupTracker"/>, so an edit is an undo step its sender owns and marks the map unsaved. Only for
    /// someone the server knows has the editor open and who passes <see cref="MapEditorPermissions"/>. The reply also lists
    /// what the object's storages hold, and <see cref="ObjectContentsEdit"/> changes it (<see cref="ObjectContents"/>). Made by itself when
    /// play starts, as broadcasts need no NetworkBehaviour (and <see cref="MapEditorSubSystem"/> is at its size cap).
    /// </summary>
    [AddComponentMenu("")]
    public sealed class MapEditorObjectSettingsServer : MonoBehaviour
    {
        private const int MaxTextLength = 64;

        private static MapEditorObjectSettingsServer Running;

        /// <summary>Contents edits spawn items: one operation per item added, as the editor's own commands charge.</summary>
        private readonly MapEditorRateLimiter _contentsLimiter = new();

        private ServerManager _serverManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Ensure()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (Running != null || !UnityEngine.Application.isPlaying)
                return;

            GameObject holder = new("Map Editor Object Settings") { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(holder, typeof(MapEditorObjectSettingsServer));
            Running = holder.AddComponent<MapEditorObjectSettingsServer>();
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Running = null;
            return 0;
        }

        /// <summary>The fields the panel shows for <paramref name="root"/>, in component then declaration order.</summary>
        public static ObjectSettingsField[] Describe(GameObject root)
        {
            var fields = new List<ObjectSettingsField>();
            foreach (IEditableSetup component in ObjectSetup.EditableComponents(root))
            {
                foreach (SetupFieldInfo info in SetupFields.Describe(component.DescribeSetup()))
                {
                    if (!component.ShowsSetupField(info.Field))
                        continue;

                    fields.Add(new ObjectSettingsField
                    {
                        Key = component.SetupKey,
                        Group = component.SetupTitle,
                        Field = info.Field,
                        Label = info.Label,
                        Kind = (byte)info.Kind,
                        Value = info.Value,
                        Min = info.Min,
                        Max = info.Max,
                        Step = info.Step,
                        Unit = info.Unit,
                        Choices = info.Choices,
                        ChoiceValues = info.ChoiceValues,
                    });
                }
            }

            return fields.ToArray();
        }

        /// <summary>
        /// Sets one field on <paramref name="root"/>'s component keyed <paramref name="key"/>, as an undo step owned by
        /// <paramref name="clientId"/> when that client has the editor open. False when nothing matched or the text didn't parse.
        /// </summary>
        public static bool Apply(GameObject root, int clientId, string key, string field, string value)
        {
            IEditableSetup target = null;
            foreach (IEditableSetup component in ObjectSetup.EditableComponents(root))
            {
                if (component.SetupKey == key)
                {
                    target = component;
                    break;
                }
            }

            if (target == null || !target.ShowsSetupField(field))
                return false;

            object setup = target.DescribeSetup();
            if (!SetupFields.TrySet(setup, field, value))
                return false;

            void ApplyEdit() => target.ApplyEditedSetup(setup);
            if (SubSystems.TryGet(out MapEditorSubSystem editor))
                editor.SetupTracker.Run(clientId, new[] { root }, ApplyEdit);
            else
                ApplyEdit();

            return true;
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
            _serverManager.RegisterBroadcast<ObjectSettingsRequest>(HandleRequest);
            _serverManager.RegisterBroadcast<ObjectSettingsEdit>(HandleEdit);
            _serverManager.RegisterBroadcast<ObjectContentsEdit>(HandleContentsEdit);
        }

        private void OnDestroy()
        {
            Unbind();
            if (Running == this)
                Running = null;
        }

        private void Unbind()
        {
            if (_serverManager == null)
                return;

            _serverManager.UnregisterBroadcast<ObjectSettingsRequest>(HandleRequest);
            _serverManager.UnregisterBroadcast<ObjectSettingsEdit>(HandleEdit);
            _serverManager.UnregisterBroadcast<ObjectContentsEdit>(HandleContentsEdit);
            _serverManager = null;
        }

        private static void HandleRequest(NetworkConnection conn, ObjectSettingsRequest request, Channel channel) =>
            Reply(conn, request.ObjectId);

        private static void HandleEdit(NetworkConnection conn, ObjectSettingsEdit edit, Channel channel)
        {
            if (!TryResolve(conn, edit.ObjectId, out GameObject root, out string refusal))
            {
                Send(conn, new ObjectSettingsReply { ObjectId = edit.ObjectId, Refusal = refusal });
                return;
            }

            if (IsTooLong(edit.Key) || IsTooLong(edit.Field) || IsTooLong(edit.Value)
                || !Apply(root, conn.ClientId, edit.Key, edit.Field, edit.Value))
            {
                Send(conn, new ObjectSettingsReply { ObjectId = edit.ObjectId, Refusal = "That setting can't take that value." });
                return;
            }

            Reply(conn, edit.ObjectId);
        }

        private void HandleContentsEdit(NetworkConnection conn, ObjectContentsEdit edit, Channel channel)
        {
            if (!TryResolve(conn, edit.ObjectId, out GameObject root, out string refusal))
            {
                Send(conn, new ObjectSettingsReply { ObjectId = edit.ObjectId, Refusal = refusal });
                return;
            }

            string notice = null;
            int cost = edit.Action == (byte)ObjectContentsAction.Add ? Mathf.Clamp(edit.Amount, 1, ObjectContents.MaxAdd) : 1;
            if (edit.Path == null || edit.Path.Length > ObjectContents.MaxPathLength
                || (edit.AssetName != null && edit.AssetName.Length > MaxTextLength))
                notice = "That can't be done to it.";
            else if (!_contentsLimiter.TryConsume(conn.ClientId, cost, Time.realtimeSinceStartupAsDouble))
                notice = "Slow down: the server is still catching up.";
            else
                notice = ApplyContents(root, conn.ClientId, edit, MapEditorPermissions.IsSandboxPlayer(conn));

            Reply(conn, edit.ObjectId, notice);
        }

        /// <summary>
        /// Carries out one contents edit on <paramref name="root"/>, as an undo step owned by <paramref name="clientId"/>
        /// when that client has the editor open. Null when it was done, else what to tell them.
        /// </summary>
        public static string ApplyContents(GameObject root, int clientId, ObjectContentsEdit edit, bool isSandboxPlayer)
        {
            SubSystems.TryGet(out TileSubSystem tiles);
            string notice = null;
            void ApplyEdit() => notice = ObjectContents.Apply(root, edit, isSandboxPlayer,
                name => tiles != null ? tiles.GetSavedAsset(null, name) as ItemObjectSo : null);

            if (SubSystems.TryGet(out MapEditorSubSystem editor))
                editor.SetupTracker.Run(clientId, new[] { root }, ApplyEdit);
            else
                ApplyEdit();

            return notice;
        }

        private static void Reply(NetworkConnection conn, int objectId, string notice = null)
        {
            if (!TryResolve(conn, objectId, out GameObject root, out string refusal))
            {
                Send(conn, new ObjectSettingsReply { ObjectId = objectId, Refusal = refusal });
                return;
            }

            Send(conn, new ObjectSettingsReply
            {
                ObjectId = objectId,
                Title = Title(root),
                Fields = Describe(root),
                Contents = ObjectContents.Describe(root),
                Notice = notice,
            });
        }

        private static bool TryResolve(NetworkConnection conn, int objectId, out GameObject root, out string refusal)
        {
            root = null;
            refusal = null;
            if (conn == null || !MapEditorPermissions.TryAuthorize(conn)
                || !SubSystems.TryGet(out MapEditorSubSystem editor) || !editor.SetupTracker.IsEditing(conn.ClientId))
            {
                refusal = "Open the map editor to change settings.";
                return false;
            }

            ServerManager server = InstanceFinder.ServerManager;
            if (server == null || !server.Objects.Spawned.TryGetValue(objectId, out NetworkObject spawned) || spawned == null
                || (!spawned.TryGetComponent(out PlacedTileObject _) && !spawned.TryGetComponent(out PlacedItemObject _)))
            {
                refusal = "That object is gone.";
                return false;
            }

            root = spawned.gameObject;
            return true;
        }

        private static string Title(GameObject root)
        {
            if (root.TryGetComponent(out PlacedTileObject tile))
                return tile.NameString;

            return root.TryGetComponent(out PlacedItemObject item) ? item.NameString : root.name;
        }

        private static bool IsTooLong(string text) => text == null || text.Length > MaxTextLength;

        private static void Send(NetworkConnection conn, ObjectSettingsReply reply)
        {
            reply.Fields ??= System.Array.Empty<ObjectSettingsField>();
            reply.Title ??= string.Empty;
            reply.Refusal ??= string.Empty;
            reply.Contents ??= System.Array.Empty<ObjectContentsRow>();
            reply.Notice ??= string.Empty;
            conn.Broadcast(reply);
        }
    }
}
