using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// Finds one half of every app by type: each non-abstract class derived from <typeparamref name="THalf"/>, with a
    /// parameterless constructor, in any assembly that uses this one. So an app's code sits with the system it belongs to,
    /// and no list names it.
    /// </summary>
    public static class ComputerAppHalves<THalf>
        where THalf : class, IComputerAppHalf
    {
        private static readonly IReadOnlyDictionary<string, Type> TypesById = Discover();

        public static IEnumerable<string> Ids => TypesById.Keys;

        /// <summary>A new half for the app, or null when it has none.</summary>
        public static THalf Create(string id) =>
            id != null && TypesById.TryGetValue(id, out Type type) ? (THalf)Activator.CreateInstance(type) : null;

        private static Dictionary<string, Type> Discover()
        {
            Dictionary<string, Type> found = new(StringComparer.Ordinal);
            string home = typeof(IComputerAppHalf).Assembly.GetName().Name;
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != home && assembly.GetReferencedAssemblies().All(name => name.Name != home))
                {
                    continue;
                }

                foreach (Type type in TypesIn(assembly))
                {
                    if (type != null && !type.IsAbstract && typeof(THalf).IsAssignableFrom(type)
                        && type.GetConstructor(Type.EmptyTypes) != null)
                    {
                        found[((THalf)Activator.CreateInstance(type)).Id] = type;
                    }
                }
            }

            return found;
        }

        private static Type[] TypesIn(System.Reflection.Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types;
            }
        }
    }
}
