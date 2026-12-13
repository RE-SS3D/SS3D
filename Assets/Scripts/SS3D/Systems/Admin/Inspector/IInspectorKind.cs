using System;
using System.Collections.Generic;
using System.Reflection;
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
        /// <summary>Lower goes first (Decision 4): Item is 500 and Generic, which matches anything, 1000; a more specific kind goes below 500.</summary>
        int Order { get; }

        bool Matches(InspectSubject subject);

        void Build(InspectSubject subject, InspectBuilder builder);
    }

    /// <summary>A resolved target: the root object of a spawned thing.</summary>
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

    /// <summary>
    /// The kinds, in the order they are tried. Found by type: a new kind is a public, non-abstract
    /// <see cref="IInspectorKind"/> with a parameterless constructor in this assembly, and no list needs editing
    /// (TECH_DEBT §1.33). Kinds with the same <see cref="IInspectorKind.Order"/> go by type name.
    /// </summary>
    public static class InspectorKinds
    {
        public static readonly IReadOnlyList<IInspectorKind> All = Sorted(Discover());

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

        /// <summary>One instance of every kind in this assembly, unsorted.</summary>
        internal static IInspectorKind[] Discover()
        {
            List<IInspectorKind> kinds = new();
            Type[] types;
            try
            {
                types = typeof(IInspectorKind).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types;
            }

            foreach (Type type in types)
            {
                if (type != null && type.IsClass && type.IsPublic && !type.IsAbstract && typeof(IInspectorKind).IsAssignableFrom(type)
                    && type.GetConstructor(Type.EmptyTypes) != null)
                {
                    kinds.Add((IInspectorKind)Activator.CreateInstance(type));
                }
            }

            return kinds.ToArray();
        }

        internal static IInspectorKind[] Sorted(IInspectorKind[] kinds)
        {
            IInspectorKind[] sorted = (IInspectorKind[])kinds.Clone();
            Array.Sort(sorted, (a, b) =>
            {
                int byOrder = a.Order.CompareTo(b.Order);
                return byOrder != 0 ? byOrder : string.CompareOrdinal(a.GetType().FullName, b.GetType().FullName);
            });
            return sorted;
        }
    }
}
