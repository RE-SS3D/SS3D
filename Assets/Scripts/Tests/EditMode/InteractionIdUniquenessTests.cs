using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Each interaction type has its own <c>GetGenericName()</c> (contributor-scale debt I7, TECH_DEBT §1.43). That string is
    /// the wire identity (<c>InteractionIdentifier</c>), the server's fallback match and the animation key, so two types
    /// sharing one are told apart only by <c>CanInteract</c>. Names read by calling <c>GetGenericName()</c> on an
    /// uninitialized instance; a type whose name comes from data it doesn't have yet (an assembly step, a wrapping
    /// requirement) throws there and can't be checked. Both lists below (shared names, unreadable types) may only shrink.
    /// </summary>
    public sealed class InteractionIdUniquenessTests
    {
        private const string Disposal = "SS3D.Systems.Furniture.Disposal.";
        private const string Inventory = "SS3D.Systems.Inventory.Interactions.";

        /// <summary>
        /// Generic names more than one type uses today (2026-12-20), with exactly those types. The menu-only variants (Drag,
        /// the paper mounts, WallPanelFit) share the name of the interaction they offer from the menu; I7 gives each its own id.
        /// </summary>
        private static readonly Dictionary<string, string[]> SharedToday = new()
        {
            { "Drag", new[] { "SS3D.Systems.Entities.Dragging.DragInteraction", "SS3D.Systems.Entities.Dragging.MenuOnlyDragInteraction" } },
            { "Dispose", new[] { Disposal + "DisposalConstruct+NotWeldedInteraction", Disposal + "DisposalDropInInteraction" } },
            { "Pickup", new[] { Inventory + "PickupInteraction", Inventory + "StackPickupInteraction" } },
            { "PaperMountStick", new[] { "SS3D.Systems.Paper.PaperMounts+MenuStickInteraction", "SS3D.Systems.Paper.PaperMounts+StickInteraction" } },
            { "PaperMountTakeOff", new[] { "SS3D.Systems.Paper.PaperMounts+MenuTakeOffInteraction", "SS3D.Systems.Paper.PaperMounts+TakeOffInteraction" } },
            { "Unwrap", new[] { Disposal + "FurnitureParcel+UnwrapInteraction", Disposal + "Parcel+UnwrapInteraction" } },
            { "WallPanelFit", new[] { "SS3D.Systems.Construction.WallPanels+FitInteraction", "SS3D.Systems.Construction.WallPanels+FitSplitInteraction" } },
            { "Wrap", new[] { Disposal + "PackageWrapper+WrapFurnitureInteraction", Disposal + "PackageWrapper+WrapInteraction" } },
        };

        /// <summary>
        /// Interaction types whose generic name can't be read without their data (2026-12-20), so the name check skips them.
        /// A new type must return a name from an uninitialized instance; I7's typed ids retire this list.
        /// </summary>
        private static readonly string[] UnreadableToday =
        {
            "SS3D.Systems.Assembly.AssemblyStepInteraction",
            "SS3D.Systems.Assembly.AssemblyStepInteraction+MenuOnlyAssemblyStepInteraction",
            Inventory + "StoreInteraction",
            Inventory + "TakeFirstInteraction",
            Inventory + "ViewContainerInteraction",
            "SS3D.Systems.Substances.KeyStepPourAmountInteraction",
        };

        [Test]
        public void EveryInteractionTypeHasItsOwnGenericName()
        {
            Dictionary<string, SortedSet<string>> byName = TypesByGenericName(out SortedSet<string> unreadable);
            Assert.That(byName.Count, Is.GreaterThan(100), "Found too few interaction types; check the assembly scan.");

            List<string> failures = new();
            foreach ((string name, SortedSet<string> types) in byName.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                SharedToday.TryGetValue(name, out string[] shared);
                if (types.Count > 1 && (shared == null || !types.SetEquals(shared)))
                {
                    failures.Add($"\"{name}\" is the generic name of {string.Join(", ", types)}. Give the new interaction its own name.");
                }
            }

            foreach ((string name, string[] shared) in SharedToday)
            {
                if (!byName.TryGetValue(name, out SortedSet<string> types) || types.Count < 2)
                {
                    failures.Add($"\"{name}\" is no longer shared. Good: remove it from SharedToday in this PR.");
                }
                else if (!types.SetEquals(shared) && types.IsSubsetOf(shared))
                {
                    failures.Add($"\"{name}\" is shared by fewer types now ({string.Join(", ", types)}). Lower its SharedToday entry in this PR.");
                }
            }

            foreach (string type in unreadable.Where(t => !UnreadableToday.Contains(t)))
            {
                failures.Add($"{type}'s generic name can't be read from an uninitialized instance, so it escapes this check. Return a constant name.");
            }

            foreach (string type in UnreadableToday.Where(t => !unreadable.Contains(t)))
            {
                failures.Add($"{type}'s generic name is readable now (or the type is gone). Good: remove it from UnreadableToday in this PR.");
            }

            Assert.That(failures, Is.Empty, "Interaction generic names (InteractionIdUniquenessTests):\n  " + string.Join("\n  ", failures));
        }

        private static Dictionary<string, SortedSet<string>> TypesByGenericName(out SortedSet<string> unreadable)
        {
            Dictionary<string, SortedSet<string>> byName = new();
            unreadable = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Type type in InteractionTypes())
            {
                string name;
                try
                {
                    name = ((IInteraction)FormatterServices.GetUninitializedObject(type)).GetGenericName();
                }
                catch (Exception)
                {
                    name = null;
                }

                if (string.IsNullOrEmpty(name))
                {
                    unreadable.Add(type.FullName);
                    continue;
                }

                if (!byName.TryGetValue(name, out SortedSet<string> types))
                {
                    byName[name] = types = new SortedSet<string>(StringComparer.Ordinal);
                }

                types.Add(type.FullName);
            }

            return byName;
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
