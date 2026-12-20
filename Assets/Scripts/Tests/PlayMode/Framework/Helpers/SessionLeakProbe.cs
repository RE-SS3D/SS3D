using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SS3D.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    /// <summary>
    /// Looks for state a finished session or round left behind, without relying on anything registering itself
    /// (contributor-scale debt E4): static fields in SS3D code that still reference destroyed Unity objects, directly,
    /// in a collection or as a delegate target, and <see cref="SimulationClock"/> channels that still have subscribers.
    /// </summary>
    public static class SessionLeakProbe
    {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;

        // A collection this long is a cache, not session state; looking at every entry would make the probe slow.
        private const int MaxEntriesPerCollection = 4096;

        /// <summary>
        /// Every static field in an SS3D runtime or editor assembly (tests and vendored code excluded) whose value is, holds
        /// or calls into a destroyed <see cref="Object"/>, one line per field.
        /// </summary>
        public static List<string> StaticsReferencingDestroyedObjects()
        {
            List<string> found = new();
            foreach (Type type in SS3DTypes())
            {
                FieldInfo[] fields;
                try
                {
                    fields = type.GetFields(StaticFields);
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (FieldInfo field in fields)
                {
                    if (field.IsLiteral)
                        continue;

                    object value;
                    try
                    {
                        value = field.GetValue(null);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    int destroyed = CountDestroyed(value, 0);
                    if (destroyed > 0)
                        found.Add($"{type.FullName}.{field.Name}: {destroyed} destroyed");
                }
            }

            return found;
        }

        /// <summary>
        /// The roots in the DontDestroyOnLoad scene that nothing declared (E-30): not kept through
        /// <see cref="SessionScope.KeepAcrossScenes"/>, with no <c>[ProcessScoped]</c> component, and not vendored (every
        /// component from an assembly outside SS3D, such as FishNet's NetworkManager or DOTween).
        /// </summary>
        public static List<string> UndeclaredPersistentRoots()
        {
            IReadOnlyDictionary<GameObject, Type> kept = SessionScope.KeptRoots;
            List<string> found = new();
            foreach (GameObject root in PersistentRoots())
            {
                if (kept.ContainsKey(root))
                    continue;

                bool declared = false;
                bool vendored = false;
                List<string> types = new();
                foreach (MonoBehaviour component in root.GetComponents<MonoBehaviour>())
                {
                    if (component == null)
                        continue;
                    Type type = component.GetType();
                    types.Add(type.Name);
                    if (!IsOurs(type))
                        vendored = true;
                    if (type.IsDefined(typeof(Attributes.ProcessScopedAttribute), inherit: false)
                        || typeof(ISessionScoped).IsAssignableFrom(type))
                        declared = true;
                }

                if (!vendored && !declared)
                    found.Add($"{root.name} [{string.Join(", ", types)}]");
            }

            return found;
        }

        /// <summary>
        /// Instance fields of SS3D components on the DontDestroyOnLoad roots that still reference destroyed objects: a
        /// process-wide service holding on to a finished session's objects.
        /// </summary>
        public static List<string> PersistentComponentsReferencingDestroyedObjects()
        {
            List<string> found = new();
            foreach (GameObject root in PersistentRoots())
            {
                // The root's own components: the services. What a kept rig holds inside (the lobby preview's body) is its own.
                foreach (MonoBehaviour component in root.GetComponents<MonoBehaviour>())
                {
                    if (component == null || !IsOurs(component.GetType()))
                        continue;

                    for (Type type = component.GetType(); type != null && IsOurs(type); type = type.BaseType)
                    {
                        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public
                            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            // A serialized field left unassigned holds the editor's "fake null", which reads as destroyed;
                            // what a service picks up from a session goes in its private fields.
                            if (field.IsPublic || field.IsDefined(typeof(SerializeField), inherit: false))
                                continue;

                            object value;
                            try
                            {
                                value = field.GetValue(component);
                            }
                            catch (Exception)
                            {
                                continue;
                            }

                            int destroyed = CountDestroyed(value, 0);
                            if (destroyed > 0)
                                found.Add($"{type.FullName}.{field.Name}: {destroyed} destroyed");
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The handlers on SS3D static events and delegate fields that belong to the whole process: a static method, a
        /// static lambda, or a component under a root kept with <see cref="SessionScope.KeepAcrossScenes"/>. One line per
        /// handler, "Owner.field -> Type.Method". Compared across a Leave and a rejoin, a missing one is wiring that a reset
        /// cleared and only startup puts back.
        /// </summary>
        public static HashSet<string> ProcessWiring()
        {
            HashSet<string> wiring = new();
            foreach (Type type in SS3DTypes())
            {
                foreach (FieldInfo field in type.GetFields(StaticFields))
                {
                    if (!typeof(Delegate).IsAssignableFrom(field.FieldType) || field.GetValue(null) is not Delegate value)
                        continue;

                    foreach (Delegate handler in value.GetInvocationList())
                    {
                        Type declaring = handler.Method.DeclaringType;
                        if (declaring != null && IsOurs(declaring) && LivesForTheProcess(handler.Target))
                            wiring.Add($"{type.FullName}.{field.Name} -> {declaring.Name}.{handler.Method.Name}");
                    }
                }
            }

            return wiring;
        }

        private static bool LivesForTheProcess(object target) =>
            target == null
            // A lambda that captures nothing is cached on its compiler-generated "<>c" class.
            || target.GetType().Name == "<>c"
            || (target is Component component && component != null
                && SessionScope.KeptRoots.ContainsKey(component.transform.root.gameObject));

        /// <summary>The DontDestroyOnLoad scene's roots, found through a probe object put there for the moment.</summary>
        private static List<GameObject> PersistentRoots()
        {
            GameObject probe = new("SessionLeakProbe");
            Object.DontDestroyOnLoad(probe);
            List<GameObject> roots = new();
            try
            {
                foreach (GameObject root in probe.scene.GetRootGameObjects())
                {
                    if (root != probe)
                        roots.Add(root);
                }
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }

            return roots;
        }

        private static bool IsOurs(Type type)
        {
            string assembly = type.Assembly.GetName().Name;
            return assembly.StartsWith("SS3D", StringComparison.Ordinal) && !assembly.StartsWith("SS3D.Tests", StringComparison.Ordinal);
        }

        /// <summary>Every <see cref="SimulationClock"/> channel that still has subscribers, as "name: count".</summary>
        public static List<string> ClockChannelsWithSubscribers()
        {
            FieldInfo subscribers = typeof(SimulationChannel).GetField("_subscribers", BindingFlags.Instance | BindingFlags.NonPublic);
            List<string> found = new();
            foreach (SimulationChannel channel in SimulationClock.All)
            {
                int count = subscribers?.GetValue(channel) is ICollection list ? list.Count : 0;
                if (count > 0)
                    found.Add($"{channel.Name}: {count}");
            }

            return found;
        }

        private static IEnumerable<Type> SS3DTypes()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (!name.StartsWith("SS3D", StringComparison.Ordinal) || name.StartsWith("SS3D.Tests", StringComparison.Ordinal)
                    || name.Contains("Analyzers"))
                    continue;

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }

                foreach (Type type in types)
                {
                    // An open generic's statics have no value; closed ones (SceneRegistry<T>) are reached through SceneRegistry's list.
                    if (!type.ContainsGenericParameters)
                        yield return type;
                }
            }
        }

        private static int CountDestroyed(object value, int depth)
        {
            switch (value)
            {
                case null:
                    return 0;
                case Object unityObject:
                    return unityObject == null ? 1 : 0;
                case Delegate callback:
                    int stale = 0;
                    foreach (Delegate single in callback.GetInvocationList())
                    {
                        if (single.Target is Object target && target == null)
                            stale++;
                        else if (depth < 2 && single.Target is ICollection collection)
                            stale += CountDestroyed(collection, depth + 1); // SceneRegistry keeps its lists as Clear delegates
                    }

                    return stale;
                case string:
                    return 0;
                case IDictionary dictionary when depth < 2:
                    int inDictionary = 0;
                    int seen = 0;
                    foreach (DictionaryEntry entry in dictionary)
                    {
                        if (++seen > MaxEntriesPerCollection)
                            break;
                        inDictionary += CountDestroyed(entry.Key, depth + 1) + CountDestroyed(entry.Value, depth + 1);
                    }

                    return inDictionary;
                case IEnumerable sequence when depth < 2 && IsCollection(value):
                    int inSequence = 0;
                    int count = 0;
                    foreach (object item in sequence)
                    {
                        if (++count > MaxEntriesPerCollection)
                            break;
                        inSequence += CountDestroyed(item, depth + 1);
                    }

                    return inSequence;
                default:
                    return 0;
            }
        }

        // Only materialized collections: enumerating an arbitrary IEnumerable could run code or never end.
        private static bool IsCollection(object value)
        {
            Type type = value.GetType();
            if (type.IsArray)
                return true;
            if (!type.IsGenericType)
                return false;
            Type definition = type.GetGenericTypeDefinition();
            return definition == typeof(List<>) || definition == typeof(HashSet<>) || definition == typeof(Queue<>)
                || definition == typeof(Stack<>) || definition == typeof(LinkedList<>);
        }
    }
}
