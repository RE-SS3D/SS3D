#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Finds the parts of a <see cref="AssemblyRequirementKind.Nearby"/> craft: the items the builder holds, carries
    /// (pockets, a worn backpack, anything inside it) or has lying within <see cref="Reach"/> of their feet. Items in a
    /// locker, a crate or someone else's hands don't count.
    /// </summary>
    public static class AssemblyNearby
    {
        /// <summary>How far from the builder's feet a loose part may lie, in metres (about arm's reach).</summary>
        public const float Reach = 2f;

        private const float ReachHeight = 2f;

        private static readonly List<Item> Scratch = new(64);

        /// <summary>
        /// Fills <paramref name="found"/> with the items and stacks that make up every part (never <paramref name="host"/>).
        /// False when the builder is missing any, and <paramref name="found"/> is then empty.
        /// </summary>
        public static bool TryGather(IInteractionSource source, Item host, IReadOnlyList<AssemblyPartRequirement> parts,
            List<Item> found)
        {
            found.Clear();
            Transform body = BodyOf(source);
            if (body == null || parts == null || parts.Count == 0)
            {
                return false;
            }

            SceneRegistry<Item>.CopyTo(Scratch);
            try
            {
                foreach (AssemblyPartRequirement part in parts)
                {
                    int missing = part.Count;
                    foreach (Item item in Scratch)
                    {
                        if (missing <= 0)
                        {
                            break;
                        }

                        if (item != null && item != host && !found.Contains(item)
                            && string.Equals(AssemblyToolCheck.ResolveAssetName(item), part.AssetName, System.StringComparison.Ordinal)
                            && IsToHand(item, body))
                        {
                            found.Add(item);
                            missing -= UnitsOf(item);
                        }
                    }

                    if (missing > 0)
                    {
                        found.Clear();
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                Scratch.Clear();
            }
        }

        private static int UnitsOf(Item item) => item.IsStackable ? Mathf.Max(1, item.StackCount) : 1;

        /// <summary>The body behind a hand or held item; null when there is none.</summary>
        internal static Transform BodyOf(IInteractionSource source)
        {
            HumanInventory inventory = source?.GetActorComponent<HumanInventory>();
            if (inventory != null)
            {
                return inventory.transform;
            }

            Hands hands = source?.GetActorComponent<Hands>();
            return hands != null ? hands.transform : null;
        }

        private static bool IsToHand(Item item, Transform body)
        {
            if (!item.IsInContainer())
            {
                Vector3 offset = item.transform.position - body.position;
                float height = Mathf.Abs(offset.y);
                offset.y = 0f;
                return offset.sqrMagnitude <= Reach * Reach && height <= ReachHeight;
            }

            // Up the chain of containers (an item in a backpack that is in a slot) to one that is on the body.
            for (Item current = item; current != null && current.IsInContainer(); )
            {
                AttachedContainer container = current.Container;
                if (container == null)
                {
                    return false;
                }

                if (container.transform.IsChildOf(body))
                {
                    return true;
                }

                current = container.GetComponentInParent<Item>();
            }

            return false;
        }

        /// <summary>The gathered parts as one input: they are all there, or none are spent.</summary>
        public sealed class Input : IAssemblyInput
        {
            private readonly List<Item> _items;
            private readonly IReadOnlyList<AssemblyPartRequirement> _parts;

            /// <param name="items">What <see cref="TryGather"/> found.</param>
            /// <param name="parts">What it was asked for.</param>
            public Input(List<Item> items, IReadOnlyList<AssemblyPartRequirement> parts)
            {
                _items = items;
                _parts = parts;
            }

            public AssemblyInputInfo Info => AssemblyInputInfo.Empty;

            public Item HeldItem => null;

            public bool CanSpend(int count) => count == 1 && _items.Count > 0 && _items.TrueForAll(item => item != null);

            public bool TrySpend(int count)
            {
                if (!CanSpend(count))
                {
                    return false;
                }

                foreach (AssemblyPartRequirement part in _parts)
                {
                    int left = part.Count;
                    foreach (Item item in _items)
                    {
                        if (left > 0 && string.Equals(AssemblyToolCheck.ResolveAssetName(item), part.AssetName, System.StringComparison.Ordinal))
                        {
                            left -= Spend(item, left);
                        }
                    }
                }

                _items.Clear();
                return true;
            }

            private static int Spend(Item item, int units)
            {
                int spent = Mathf.Min(units, UnitsOf(item));
                if (item.IsStackable)
                {
                    item.TryConsume(spent);
                }
                else
                {
                    item.Delete();
                }

                return spent;
            }
        }
    }
}
