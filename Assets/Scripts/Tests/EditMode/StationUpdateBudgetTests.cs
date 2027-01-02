using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What a station holds dozens of has no Update that runs while nothing happens to it. Unity calls every one of them each
    /// frame, and on Firststation the idle ones together cost as much as a crowd's bodies. This reads the map and prefabs only;
    /// <c>FirststationScenarios</c> counts what really runs once the station has settled, its lockers' contents and event
    /// subscriptions included.
    /// </summary>
    public sealed class StationUpdateBudgetTests
    {
        private const string StationPath = "Builds/Game/Data/StationTemplates/Firststation.json";
        private const int MostCopies = 30;

        private static readonly string[] FrameMethods = { "Update", "LateUpdate", "FixedUpdate" };

        /// <summary>Components allowed more copies than <see cref="MostCopies"/>, and why.</summary>
        private static readonly Dictionary<string, string> Allowed = new()
        {
            ["ClothSoot"] = "turns itself off while there is nothing on the garment",
            ["EmergencyBeacon"] = "on only while it runs",
            ["ExtinguisherHose"] = "on only while the safety is off",
            ["StructuralIntegrityPresenter"] = "on only while its piece shows cracks",
            ["DoorwayClip"] = "on only while there are marks on the door",
            ["AirlockSetup"] = "on only while its setup holds the door open",
            ["LockerDoor"] = "on only while it swings",
            ["LockerContents"] = "on only while something in it moves",
            ["HeatExchangePipe"] = "on only while its glow changes",
            ["CanisterLeakVfx"] = "on only while its vessel leaks, releases or bursts",
            ["VentController"] = "its fan turns most of the time",
            ["ScrubberController"] = "its fan turns most of the time",
            ["SecurityCameraHead"] = "on only while this screen shows it",
            ["HologramFigure"] = "its object is off but while the station AI speaks through the pad",
            ["LockerSpill"] = "on only while it is dragged or something falls out of it",
        };

        [Test]
        public void WhatAStationHoldsDozensOf_HasNoUpdateOfItsOwn()
        {
            Dictionary<string, int> copies = CopiesOnStation();
            var perType = new Dictionary<Type, int>();
            foreach (GameObject prefab in PrefabsNamed(copies.Keys))
            {
                foreach (MonoBehaviour behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour == null || !behaviour.GetType().Assembly.GetName().Name.StartsWith("SS3D", StringComparison.Ordinal) || !RunsEachFrame(behaviour.GetType()))
                        continue;

                    perType.TryGetValue(behaviour.GetType(), out int count);
                    perType[behaviour.GetType()] = count + copies[prefab.name];
                }
            }

            Assert.IsNotEmpty(perType, "found components that run each frame");
            string[] tooMany = perType.Where(pair => pair.Value > MostCopies && !Allowed.ContainsKey(pair.Key.Name))
                .OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key.Name}: {pair.Value} copies").ToArray();
            Assert.IsEmpty(tooMany, "Run these only while they have something to do (SleepingUpdate, or their own enabled), then list them "
                + "in Allowed with the reason");
        }

        private static bool RunsEachFrame(Type type)
        {
            for (Type at = type; at != null && at != typeof(MonoBehaviour); at = at.BaseType)
            {
                if (FrameMethods.Any(name => at.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null))
                    return true;
            }

            return false;
        }

        private static Dictionary<string, int> CopiesOnStation()
        {
            var envelope = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(StationPath));
            var map = JsonUtility.FromJson<SavedTileMap>(envelope.chunks.Single(chunk => chunk.contributorId == "tilemap").payloadJson);
            IEnumerable<string> placed = map.savedChunkList.SelectMany(chunk => chunk.savedTiles).Where(tile => tile != null)
                .SelectMany(tile => tile.GetPlacedObjects()).Select(tile => tile.tileObjectSOName);
            IEnumerable<string> items = (map.savedItemList ?? new SavedPlacedItemObject[0]).Select(item => item.itemName);
            return placed.Concat(items).Where(name => !string.IsNullOrEmpty(name)).GroupBy(name => name)
                .ToDictionary(group => group.Key, group => group.Count());
        }

        private static IEnumerable<GameObject> PrefabsNamed(ICollection<string> names) =>
            AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => names.Contains(Path.GetFileNameWithoutExtension(path)))
                .GroupBy(Path.GetFileNameWithoutExtension).Select(paths => AssetDatabase.LoadAssetAtPath<GameObject>(paths.First()));
    }
}
