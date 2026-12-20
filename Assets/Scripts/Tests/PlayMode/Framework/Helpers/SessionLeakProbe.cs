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
