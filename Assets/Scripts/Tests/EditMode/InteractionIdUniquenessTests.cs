using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Health.Interactions;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// An interaction's id comes from its type (contributor-scale debt I7, TECH_DEBT §1.43), so two types can't share one by
    /// accident. What can still go wrong is checked here: two type names hashing to one wire value, and an <c>Id</c> or
    /// <c>Clip</c> a class declares that the interface never calls.
    /// </summary>
    public sealed class InteractionIdUniquenessTests
    {
        [Test]
        public void EveryInteractionTypeHasItsOwnWireValue()
        {
            List<Type> types = InteractionTypes().ToList();
            Assert.That(types.Count, Is.GreaterThan(100), "Found too few interaction types; check the assembly scan.");

            List<string> failures = types
                .GroupBy(type => InteractionId.Of(type).Value)
                .Where(group => group.Count() > 1)
                .Select(group => $"{string.Join(" and ", group.Select(t => t.FullName))} hash to {group.Key:x8}. Rename one.")
                .ToList();

            Assert.That(failures, Is.Empty, "Interaction ids (InteractionIdUniquenessTests):\n  " + string.Join("\n  ", failures));
        }

        /// <summary>
        /// Variant ids share the wire with every type's own: each assembly step and each dressing kind, hashed with its type,
        /// must not land on another interaction's value. Variants from per-object data (a store per container name) differ
        /// within their object and aren't enumerable here.
        /// </summary>
        [Test]
        public void VariantIdsDoNotShareAWireValue()
        {
            List<(string Label, InteractionId Id)> ids = InteractionTypes().Select(type => (type.FullName, InteractionId.Of(type))).ToList();
            ids.AddRange(AssemblyRecipes.Steps.Select(step => step.GenericName).Distinct()
                .Select(name => ($"{nameof(AssemblyStepInteraction)} step {name}", InteractionId.Of(typeof(AssemblyStepInteraction), name))));
            ids.AddRange(Enum.GetValues(typeof(DressingKind)).Cast<DressingKind>()
                .Select(kind => ($"{nameof(DressingInteraction)} {kind}", ((IInteraction)new DressingInteraction(kind)).Id)));
            Assert.That(ids.Count(id => id.Label.Contains(" step ")), Is.GreaterThan(20), "Found too few assembly steps; check AssemblyRecipes.Steps.");

            List<string> failures = ids
                .GroupBy(id => id.Id.Value)
                .Where(group => group.Count() > 1)
                .Select(group => $"{string.Join(" and ", group.Select(id => id.Label))} hash to {group.Key:x8}. Rename one.")
                .ToList();

            Assert.That(failures, Is.Empty, "Variant ids (InteractionIdUniquenessTests):\n  " + string.Join("\n  ", failures));
        }

        /// <summary>
        /// A branch from before I7 can still declare <c>GetGenericName()</c>: a plain public method compiles, but nothing calls it,
        /// so its name no longer reaches the wire or picks an animation.
        /// </summary>
        [Test]
        public void NoInteractionDeclaresTheRetiredGenericName()
        {
            List<string> failures = InteractionTypes()
                .Where(type => type.GetMethod("GetGenericName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null)
                .Select(type => $"{type.FullName} declares GetGenericName(), which nothing calls since typed ids. Delete it; declare Clip for its gesture and, if one type stands for several interactions, Id with a variant.")
                .ToList();

            Assert.That(failures, Is.Empty, "Retired generic names (InteractionIdUniquenessTests):\n  " + string.Join("\n  ", failures));
        }

        /// <summary>
        /// <c>Id</c> and <c>Clip</c> have default bodies on <see cref="IInteraction"/>. A class's own only replaces the default
        /// when the class implements the interface itself or overrides a base class's; a plain property on a subclass, under a
        /// base that implements <see cref="IInteraction"/>, is never called, and its interaction plays no clip or sends the
        /// base's id.
        /// </summary>
        [TestCase(nameof(IInteraction.Id))]
        [TestCase(nameof(IInteraction.Clip))]
        public void ADeclaredMemberIsTheOneTheInterfaceCalls(string member)
        {
            MethodInfo interfaceGetter = typeof(IInteraction).GetProperty(member).GetMethod;
            List<string> failures = new();
            foreach (Type type in InteractionTypes())
            {
                PropertyInfo declared = type.GetProperty(member, BindingFlags.Public | BindingFlags.Instance);
                if (declared == null)
                {
                    continue;
                }

                InterfaceMapping map = type.GetInterfaceMap(typeof(IInteraction));
                MethodInfo target = map.TargetMethods[Array.IndexOf(map.InterfaceMethods, interfaceGetter)];
                if (target.DeclaringType.IsInterface)
                {
                    failures.Add($"{type.FullName}.{member} is never called: declare it virtual on the base that implements "
                        + "IInteraction and override it, or list IInteraction on the class.");
                }
            }

            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        private static IEnumerable<Type> InteractionTypes()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string assemblyName = assembly.GetName().Name;
                if (!assemblyName.StartsWith("SS3D", StringComparison.Ordinal) || assemblyName.StartsWith("SS3D.Tests", StringComparison.Ordinal))
                {
                    continue;
                }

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
                    if (typeof(IInteraction).IsAssignableFrom(type) && type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters)
                    {
                        yield return type;
                    }
                }
            }
        }
    }
}
