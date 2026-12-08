using System.Collections.Generic;
using FishNet.Object;
using FishNet.Observing;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace AssetAudit
{
    public class NestedObserverAuditTests
    {
        /// <summary>
        /// FishNet 4 hides a nested NetworkObject by its own observer conditions, apart from its root. A client that does
        /// not observe it has the object inactive and unspawned, so every RPC naming it arrives as null: the medkit and
        /// toolbox storage hid behind ContainerViewedCondition until opened, and the HUD open button did nothing on a
        /// dedicated server (playtest 2026-12-06). Nested storage shares its root's visibility.
        /// </summary>
        // Guards: no nested NetworkObject holding storage carries its own NetworkObserver · Not cheaper because: is the cheap check; the failure needs a dedicated server and a remote client
        [Test]
        public void NestedStorageHasNoObserverOfItsOwn()
        {
            List<string> violations = new();
            foreach (GameObject prefab in AssetAuditUtilities.AllPrefabs())
            {
                foreach (NetworkObserver observer in prefab.GetComponentsInChildren<NetworkObserver>(true))
                {
                    NetworkObject networkObject = observer.GetComponent<NetworkObject>();
                    if (networkObject != null && networkObject.transform != prefab.transform
                        && observer.GetComponent<AttachedContainer>() != null)
                    {
                        violations.Add($"{AssetDatabase.GetAssetPath(prefab)}: {observer.name}");
                    }
                }
            }

            Assert.IsEmpty(violations, "Nested storage with its own NetworkObserver:\n" + string.Join("\n", violations));
        }
    }
}
