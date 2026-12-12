using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: a loose or stored item. Where it is, its stack, Duplicate (the same item id spawned beside it) and Delete
    /// (<see cref="Item.Delete"/>, which takes it out of its container first).
    /// </summary>
    public sealed class ItemInspectorKind : IInspectorKind
    {
        public const string StackKey = "item.stack";
        public const string DuplicateKey = "item.duplicate";
        public const string DeleteKey = "item.delete";

        /// <summary>How far beside the original a duplicate lands, in metres.</summary>
        private const float DuplicateOffset = 0.35f;

        public int Order => 500;

        public bool Matches(InspectSubject subject) => subject.Root != null && subject.Root.GetComponent<Item>() != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            Item item = subject.Root.GetComponent<Item>();
            builder.Header(item.Name, IdOf(item, subject.Root), "box", "trade");
            ItemSection(builder, item);
            GenericInspectorKind.ObjectSection(subject, builder);
        }

        /// <summary>The asset id <paramref name="item"/> was spawned from, or the object's name when it has none.</summary>
        public static string IdOf(Item item, UnityEngine.GameObject root)
        {
            string id = item.Asset != null ? item.Asset.Id : string.Empty;
            return string.IsNullOrEmpty(id) ? GenericInspectorKind.PrefabId(root) : id;
        }

        /// <summary>The Item section: where it is, its stack, weight and size; Duplicate and Delete in the footer. The Container kind adds it to a storage item.</summary>
        public static void ItemSection(InspectBuilder builder, Item item)
        {
            string id = item.Asset != null ? item.Asset.Id : string.Empty;
            InspectSectionBuilder section = builder.Section("Item", "box", "trade");
            AttachedContainer container = item.Container;
            if (container != null && container.NetworkObject != null)
            {
                section.Link("Location", $"{container.ContainerName} of {GenericInspectorKind.DisplayName(container.NetworkObject.gameObject)}",
                    InspectTarget.ForObject(container.NetworkObject.ObjectId)).WithIcon("box");
            }
            else
            {
                section.Text("Location", "Loose");
            }

            if (item.IsStackable)
            {
                section.Number(StackKey, "Stack", item.StackCount, 1, item.MaxStackSize, "units", count => item.SetStackCount(Mathf.RoundToInt(count)));
            }

            section.Text("Weight", InspectFormat.Number(item.Weight), "kg");
            section.Text("Size", item.SizeClass.ToString());

            string duplicateRefusal = string.IsNullOrEmpty(id) ? "No item id" : null;
            builder.Foot.Action(DuplicateKey, "Duplicate", () => Duplicate(item, id), disabledReason: duplicateRefusal).WithIcon("duplicate");
            builder.Foot.Action(DeleteKey, "Delete", () =>
            {
                string name = item.Name;
                item.Delete();
                return "Deleted " + name;
            }, danger: true).WithIcon("trash");
        }

        private static string Duplicate(Item item, string id)
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return null;
            }

            Transform at = item.Container != null ? item.Container.transform : item.transform;
            Vector3 position = at.position + Vector3.right * DuplicateOffset;
            Item copy = items.SpawnItemAtRest(id, position, at.eulerAngles.y);
            if (copy == null)
            {
                return null;
            }

            if (item.IsStackable)
            {
                copy.SetStackCount(item.StackCount);
            }

            return $"Spawned {copy.Name} (#{copy.NetworkObject.ObjectId}) beside it";
        }
    }
}
