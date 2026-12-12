using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: what a kind of thing shows on the Overview tab (Documents/architecture/2026-12_admin-inspector.md, Decision 3).
    /// The first kind in <see cref="InspectorKinds.All"/> whose <see cref="Matches"/> is true builds it. Editable rows and
    /// actions register their server side with the builder, keyed by a stable string (<c>item.delete</c>).
    /// </summary>
    public interface IInspectorKind
    {
        /// <summary>Lower goes first: Character, Container, Door, Tile, Item, Generic (Decision 4).</summary>
        int Order { get; }

        bool Matches(InspectSubject subject);

        void Build(InspectSubject subject, InspectBuilder builder);
    }

    /// <summary>A resolved target: the root object of a spawned thing. Tiles come with the Tile kind (Phase 5).</summary>
    public readonly struct InspectSubject
    {
        public InspectSubject(InspectTarget target, GameObject root, NetworkObject networkObject, string admin,
            NetworkConnection connection = null)
        {
            Target = target;
            Root = root;
            NetworkObject = networkObject;
            Admin = admin;
            Connection = connection;
        }

        public InspectTarget Target { get; }
        public GameObject Root { get; }
        public NetworkObject NetworkObject { get; }
        /// <summary>The ckey of the admin looking, for actions that log.</summary>
        public string Admin { get; }
        /// <summary>The admin's connection, for actions on the admin's own ghost (Jump to); null from the console and tests.</summary>
        public NetworkConnection Connection { get; }
    }

    /// <summary>The kinds, in the order they are tried. Add a new kind here.</summary>
    public static class InspectorKinds
    {
        public static readonly IReadOnlyList<IInspectorKind> All = Sorted(new IInspectorKind[]
        {
            new ItemInspectorKind(),
            new GenericInspectorKind(),
        });

        public static IInspectorKind For(InspectSubject subject)
        {
            foreach (IInspectorKind kind in All)
            {
                if (kind.Matches(subject))
                {
                    return kind;
                }
            }

            return null;
        }

        internal static IInspectorKind[] Sorted(IInspectorKind[] kinds)
        {
            // Stable, so kinds with the same order keep the order they were listed in.
            List<IInspectorKind> list = new(kinds);
            IInspectorKind[] sorted = new IInspectorKind[list.Count];
            for (int i = 0; i < sorted.Length; i++)
            {
                int best = 0;
                for (int j = 1; j < list.Count; j++)
                {
                    if (list[j].Order < list[best].Order)
                    {
                        best = j;
                    }
                }

                sorted[i] = list[best];
                list.RemoveAt(best);
            }

            return sorted;
        }
    }
}
