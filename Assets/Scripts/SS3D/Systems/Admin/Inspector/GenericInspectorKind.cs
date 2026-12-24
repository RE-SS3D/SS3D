using FishNet;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: anything spawned, when no other kind matches (Decision 4). Shows name, prefab, position and parent; the
    /// footer has Jump to and Delete. Other kinds add <see cref="ObjectSection"/> (and the footer's Jump to) under their own sections.
    /// </summary>
    public sealed class GenericInspectorKind : IInspectorKind
    {
        public const string DeleteKey = "object.delete";
        public const string JumpKey = "object.jump";

        public int Order => 1000;

        public bool Matches(InspectSubject subject) => subject.Root != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            builder.Header(DisplayName(subject.Root), PrefabId(subject.Root), "cube", "access");
            ObjectSection(subject, builder);
            GameObject root = subject.Root;
            string refusal = CanDelete(root) ? null : "Part of the station's systems";
            builder.Foot.Action(DeleteKey, "Delete", () => Delete(root), danger: true, disabledReason: refusal).WithIcon("trash");
        }

        /// <summary>
        /// Server: removes <paramref name="root"/> through the owner of its despawn. A tile object comes off the tile map
        /// (<see cref="IConstructionService.TryClearTile"/>: the cell frees, atmos and the neighbours hear, its contents and
        /// mounts go with it); anything else loses its contents first (<see cref="ItemLifecycle.ServerDeleteContents"/>),
        /// so nothing stored is destroyed as a child of a despawned object.
        /// </summary>
        public static string Delete(GameObject root)
        {
            string name = DisplayName(root);
            if (root.TryGetComponent(out PlacedTileObject placed))
            {
                if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null
                    || !tiles.Construction.On(placed.MapId).TryClearTile(new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y), placed.Layer, placed.Direction).Success)
                {
                    throw new InspectRefusedException("The tile map couldn't clear " + name);
                }

                return "Deleted " + name;
            }

            if (root.TryGetComponent(out Item item))
            {
                ItemLifecycle.ServerDelete(item);
                return "Deleted " + name;
            }

            ItemLifecycle.ServerDeleteContents(root);
            InstanceFinder.ServerManager.Despawn(root);
            return "Deleted " + name;
        }

        /// <summary>The Object section every kind ends with: prefab, position, parent, network id; and Jump to, first in the footer.</summary>
        public static InspectSectionBuilder ObjectSection(InspectSubject subject, InspectBuilder builder)
        {
            GameObject root = subject.Root;
            InspectSectionBuilder section = builder.Section("Object", "cube", "access");
            section.Text("Prefab", PrefabId(root));
            section.Text("Position", InspectFormat.Position(root.transform.position));
            Transform parent = root.transform.parent;
            NetworkObject parentObject = parent != null ? parent.GetComponentInParent<NetworkObject>() : null;
            if (parentObject != null)
            {
                section.Link("Parent", DisplayName(parentObject.gameObject), InspectTarget.ForObject(parentObject.ObjectId)).WithIcon("cube");
            }
            else
            {
                section.Text("Parent", parent != null ? parent.name : "—");
            }

            section.Text("Network id", subject.NetworkObject != null ? subject.NetworkObject.ObjectId.ToString() : "—");
            JumpTo(builder, subject.Connection, root.transform.position, DisplayName(root));
            return section;
        }

        /// <summary>The footer's Jump to, put first: moves the admin's own ghost to <paramref name="position"/>.</summary>
        public static void JumpTo(InspectBuilder builder, NetworkConnection connection, Vector3 position, string name)
        {
            HumanoidGhostController ghost = GhostOf(connection);
            builder.Foot.Action(JumpKey, "Jump to", () =>
            {
                ghost.ServerTeleport(GhostJumpRules.Landing(position, false));
                return "Jumped to " + name;
            }, disabledReason: ghost == null ? "Only as a ghost" : null).WithIcon("teleport").ToFront();
        }

        /// <summary>The admin's own ghost, which Jump to moves; null when the admin is in a body or has no connection.</summary>
        public static HumanoidGhostController GhostOf(NetworkConnection connection)
        {
            if (connection == null)
            {
                return null;
            }

            foreach (NetworkObject owned in connection.Objects)
            {
                if (owned != null && owned.TryGetComponent(out HumanoidGhostController ghost))
                {
                    return ghost;
                }
            }

            return null;
        }

        /// <summary>A spawned object's name without Unity's "(Clone)".</summary>
        public static string DisplayName(GameObject gameObject)
        {
            const string cloneSuffix = "(Clone)";
            string name = gameObject.name;
            return name.EndsWith(cloneSuffix) ? name[..^cloneSuffix.Length].TrimEnd() : name;
        }

        /// <summary>The asset id it was spawned from, or the object's name when it has none.</summary>
        public static string PrefabId(GameObject gameObject)
        {
            IWorldObjectAsset asset = gameObject.GetComponent<IWorldObjectAsset>();
            return asset != null && asset.Asset != null && !string.IsNullOrEmpty(asset.Asset.Id) ? asset.Asset.Id : DisplayName(gameObject);
        }

        /// <summary>The hub and other subsystem holders can't be deleted: the round would lose a system.</summary>
        public static bool CanDelete(GameObject root) => root.GetComponentInChildren<ISubSystem>(true) == null;
    }
}
