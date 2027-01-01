#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="LockerPrefabSetup"/>): what each type of locker comes with, as
    /// <see cref="ContainerStartingContents"/> on its prefab: what /tg/ puts in it (<see cref="TgClosets"/>), as the SS3D
    /// items those are (<see cref="TgItems"/>). Edit those tables, not the prefab: a rerun applies them again. Idempotent.
    /// </summary>
    public static class LockerPresetSetup
    {
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";

        /// <summary>An item /tg/ rolls for is packed when it is there at least this often, in percent: a preset has no dice.</summary>
        private const int LikelyPercent = 50;

        /// <summary>Lockers whose contents are known but wait for the owner: the armory's guns are expected-content C10.</summary>
        private static readonly HashSet<string> OnHold = new() { "LockerArmory" };

        /// <summary>Where SS3D has a better match in one locker than the item is everywhere else.</summary>
        private static readonly Dictionary<(string Locker, string Id), string> Instead = new()
        {
            // /tg/'s atmospherics shares engineering's headset; here it has its own.
            [("LockerAtmospherics", "radio/headset/headset_eng")] = "HeadsetAtmospheric",
        };

        /// <summary>Locker prefab name → item asset names, in the order they are packed. A type that isn't here comes empty.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> Presets = TgClosets.ByLocker
            .Where(locker => !OnHold.Contains(locker.Key))
            .Select(locker => (Name: locker.Key, Items: locker.Value.Items.SelectMany(item => InGame(locker.Key, item)).ToArray()))
            .Where(locker => locker.Items.Length > 0)
            .ToDictionary(locker => locker.Name, locker => locker.Items);

        /// <summary>How many lockers it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in LockerPrefabSetup.LockerPaths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(path);
                    if (Presets.TryGetValue(name, out string[] items) && items.Length > SlotsOf(root))
                    {
                        Debug.LogWarning($"{name} has no room for the last of its preset: {string.Join(", ", items.Skip(SlotsOf(root)))}");
                        items = items.Take(SlotsOf(root)).ToArray();
                    }

                    if (!Setup(root, items))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>The container a player opens, which the preset goes into; a locker's note slot is a container too.</summary>
        public static AttachedContainer StorageOf(GameObject locker) =>
            locker.GetComponentInChildren<ContainerInteractive>(true).attachedContainer;

        /// <summary>How many items the locker has room for; what /tg/ lists after those is left out.</summary>
        public static int SlotsOf(GameObject locker)
        {
            Vector2Int size = StorageOf(locker).Size;
            return size.x * size.y;
        }

        /// <summary>The item's asset reference, or null when there is no item of that name.</summary>
        public static ObjectAssetReference FindReference(string item) =>
            DB.LoadAssetAtPath<ObjectAssetReference>(References + item + ".asset");

        private static bool Setup(GameObject root, string[] items)
        {
            bool has = root.TryGetComponent(out ContainerStartingContents preset);
            if (items == null)
            {
                if (has)
                {
                    Object.DestroyImmediate(preset, true);
                }

                return has;
            }

            if (!has)
            {
                preset = root.AddComponent<ContainerStartingContents>();
            }

            AttachedContainer storage = StorageOf(root);
            bool changed = !has;

            // On, so a mapper's additions save beside the preset.
            SerializedObject container = new(storage);
            container.FindProperty("_saveContents").boolValue = true;
            changed |= container.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject packed = new(preset);
            packed.FindProperty("_container").objectReferenceValue = storage;
            SerializedProperty list = packed.FindProperty("_items");
            list.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = Reference(items[i]);
            }

            return packed.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        /// <summary>The SS3D items a /tg/ item is packed as; for a bag SS3D doesn't have, what is in it.</summary>
        private static IEnumerable<string> InGame(string locker, TgClosets.TgItem item)
        {
            if (item.Percent < LikelyPercent)
            {
                return Enumerable.Empty<string>();
            }

            if (!Instead.TryGetValue((locker, item.Id), out string name))
            {
                name = TgItems.InGame[item.Id];
            }

            if (name != TgItems.Missing)
            {
                return Enumerable.Repeat(name, item.Count);
            }

            return TgClosets.Bags.TryGetValue(item.Id, out TgClosets.TgItem[] inside)
                ? Enumerable.Repeat(inside, item.Count).SelectMany(bag => bag).SelectMany(packed => InGame(locker, packed))
                : Enumerable.Empty<string>();
        }

        private static ObjectAssetReference Reference(string item)
        {
            ObjectAssetReference reference = FindReference(item);
            return reference != null ? reference : throw new System.IO.FileNotFoundException($"No item asset reference named {item}");
        }
    }
}
#endif
