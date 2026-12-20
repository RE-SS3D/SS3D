#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// What a leaking client holds, counted when <see cref="HeapTripwire"/> trips and again a minute later, so the
    /// difference names what grows. A leak raises no error; most are a list, dictionary, set or event that only ever
    /// grows. The census adds up the size of every such field (and the handlers on every event) on the live
    /// MonoBehaviours and the static fields of SS3D's and FishNet's assemblies, two levels into the plain objects they
    /// hold, keyed by the declaring type and field. It also counts the elements under each UI document and the live
    /// Unity objects by type, for a leak of meshes, materials or UI elements. One pass is a hitch of up to a few seconds,
    /// so it runs twice a session at most.
    /// </summary>
    public sealed class HeapCensus
    {
        /// <summary>How deep the walk goes into plain (non-Unity) objects from SS3D's assemblies.</summary>
        public const int MaxDepth = 2;

        /// <summary>Objects the walk visits at most; past this the census is <see cref="Truncated"/>.</summary>
        public const int MaxObjects = 200_000;

        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static readonly Dictionary<Type, FieldInfo[]> FieldsByType = new();
        private static readonly Dictionary<Type, PropertyInfo> CountByType = new();

        private readonly Func<Type, bool> _walkInto;
        private readonly HashSet<object> _visited = new(ReferenceComparer.Instance);

        private HeapCensus(Func<Type, bool> walkInto) => _walkInto = walkInto;

        /// <summary>"Type.field" to the elements (or handlers) it holds, summed over every instance.</summary>
        public Dictionary<string, long> Counts { get; } = new();

        public int ObjectsVisited { get; private set; }

        public bool Truncated { get; private set; }

        public double Milliseconds { get; private set; }

        /// <summary>Counts this process: live MonoBehaviours and static fields of SS3D and FishNet, UI documents, Unity objects.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Leak census: counts whatever is alive, which by definition isn't only what a registry holds; runs at most twice a session.")]
        public static HeapCensus TakeLive()
        {
            Stopwatch watch = Stopwatch.StartNew();
            System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(IsGameAssembly).ToArray();
            HeapCensus census = new(type => IsGameAssembly(type.Assembly));

            IEnumerable<object> roots = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(behaviour => behaviour != null && IsGameAssembly(behaviour.GetType().Assembly));
            IEnumerable<Type> statics = assemblies.SelectMany(LoadableTypes);
            census.Walk(roots, statics);

            foreach (UIDocument document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (document.rootVisualElement != null)
                {
                    census.Add($"UIDocument {document.name} elements", CountElements(document.rootVisualElement));
                }
            }

            foreach (IGrouping<string, Object> group in Resources.FindObjectsOfTypeAll<Object>().GroupBy(o => o.GetType().Name))
            {
                census.Add($"Unity {group.Key}", group.Count());
            }

            census.Milliseconds = watch.Elapsed.TotalMilliseconds;
            return census;
        }

        /// <summary>
        /// Counts <paramref name="roots"/> and the static fields of <paramref name="staticTypes"/>, walking into objects whose
        /// type <paramref name="walkInto"/> accepts. The pure core of <see cref="TakeLive"/>, for EditMode tests.
        /// </summary>
        public static HeapCensus Of(IEnumerable<object> roots, IEnumerable<Type> staticTypes, Func<Type, bool> walkInto)
        {
            HeapCensus census = new(walkInto);
            census.Walk(roots, staticTypes);
            return census;
        }

        /// <summary>The <paramref name="count"/> largest entries, largest first: <c>Type.field=n, …</c>.</summary>
        public string Top(int count) =>
            string.Join(", ", Counts.OrderByDescending(pair => pair.Value).Take(count).Select(pair => $"{pair.Key}={pair.Value}"));

        /// <summary>The <paramref name="count"/> entries that grew most from <paramref name="before"/> to <paramref name="after"/>.</summary>
        public static string Growth(HeapCensus before, HeapCensus after, int count) =>
            string.Join(", ", after.Counts
                .Select(pair => (pair.Key, Was: before.Counts.TryGetValue(pair.Key, out long was) ? was : 0L, Now: pair.Value))
                .Where(entry => entry.Now > entry.Was)
                .OrderByDescending(entry => entry.Now - entry.Was)
                .Take(count)
                .Select(entry => $"{entry.Key} +{entry.Now - entry.Was} ({entry.Was}->{entry.Now})"));

        private static bool IsGameAssembly(System.Reflection.Assembly assembly)
        {
            string name = assembly.GetName().Name;
            return (name.StartsWith("SS3D", StringComparison.Ordinal) && !name.Contains("Tests") && !name.Contains("Editor"))
                || name.StartsWith("FishNet", StringComparison.Ordinal)
                || name == "Assembly-CSharp";
        }

        private static IEnumerable<Type> LoadableTypes(System.Reflection.Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                return exception.Types.Where(type => type != null);
            }
        }

        private static int CountElements(VisualElement element)
        {
            int count = 1;
            for (int i = 0; i < element.hierarchy.childCount; i++)
            {
                count += CountElements(element.hierarchy[i]);
            }

            return count;
        }

        private void Walk(IEnumerable<object> roots, IEnumerable<Type> staticTypes)
        {
            foreach (object root in roots)
            {
                if (root != null && _visited.Add(root))
                {
                    Visit(root, 0);
                }
            }

            foreach (Type type in staticTypes)
            {
                if (type.ContainsGenericParameters)
                {
                    continue;
                }

                foreach (FieldInfo field in type.GetFields(StaticFields))
                {
                    if (field.IsLiteral)
                    {
                        continue;
                    }

                    object value;
                    try
                    {
                        // Reading a static runs its type's initializer if it hasn't run; one that throws is skipped.
                        value = field.GetValue(null);
                    }
                    catch (Exception)
                    {
                        break;
                    }

                    Record(field, value, 0);
                }
            }
        }

        private void Visit(object instance, int depth)
        {
            ObjectsVisited++;
            if (ObjectsVisited > MaxObjects)
            {
                Truncated = true;
                return;
            }

            foreach (FieldInfo field in FieldsOf(instance.GetType()))
            {
                object value;
                try
                {
                    value = field.GetValue(instance);
                }
                catch (Exception)
                {
                    continue;
                }

                Record(field, value, depth);
            }
        }

        private void Record(FieldInfo field, object value, int depth)
        {
            if (value == null || Truncated)
            {
                return;
            }

            string key = $"{field.DeclaringType?.Name}.{field.Name}";
            switch (value)
            {
                case Delegate handlers:
                    Add(key + " handlers", handlers.GetInvocationList().Length);
                    return;
                case string:
                    return;
                case Array array:
                    Add(key, array.Length);
                    return;
                case ICollection collection:
                    Add(key, collection.Count);
                    return;
                case Object:
                    return;
            }

            Type type = value.GetType();
            if (type.IsValueType)
            {
                return;
            }

            PropertyInfo countProperty = CountOf(type);
            if (countProperty != null)
            {
                try
                {
                    Add(key, Convert.ToInt64(countProperty.GetValue(value)));
                }
                catch (Exception)
                {
                    // A collection that can't say its count now is left out.
                    return;
                }

                return;
            }

            if (depth < MaxDepth && _walkInto(type) && _visited.Add(value))
            {
                Visit(value, depth + 1);
            }
        }

        private void Add(string key, long count) => Counts[key] = Counts.TryGetValue(key, out long total) ? total + count : count;

        private static FieldInfo[] FieldsOf(Type type)
        {
            if (FieldsByType.TryGetValue(type, out FieldInfo[] fields))
            {
                return fields;
            }

            List<FieldInfo> all = new();
            for (Type current = type; current != null && current != typeof(object) && current != typeof(MonoBehaviour); current = current.BaseType)
            {
                all.AddRange(current.GetFields(InstanceFields | BindingFlags.DeclaredOnly).Where(field => !field.FieldType.IsPrimitive && !field.FieldType.IsEnum));
            }

            fields = all.ToArray();
            FieldsByType[type] = fields;
            return fields;
        }

        /// <summary>The <c>Count</c> of a generic collection that isn't an <see cref="ICollection"/> (a <c>HashSet</c>, say).</summary>
        private static PropertyInfo CountOf(Type type)
        {
            if (CountByType.TryGetValue(type, out PropertyInfo count))
            {
                return count;
            }

            Type collection = type.GetInterfaces().FirstOrDefault(face => face.IsGenericType
                && (face.GetGenericTypeDefinition() == typeof(ICollection<>) || face.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)));
            count = collection?.GetProperty("Count");
            CountByType[type] = count;
            return count;
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new();

            public new bool Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
