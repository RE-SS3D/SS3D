using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    // Guards: a quit or Play Mode exit takes the world down in no fixed order, with items still on their holders'
    // displays and sometimes no NetworkManager left to stop the server's systems, and logs errors · Not cheaper
    // because: Unity refuses to move only what it is destroying, and only Play Mode runs Awake and OnDestroy
    public class PlayModeExitTeardownTests
    {
        private readonly List<GameObject> _made = new();
        private NetworkObject _unspawned;

        [SetUp]
        public void SetUp()
        {
            // Inactive, so it never wakes: a NetworkObject a test adds has none of a prefab's import data.
            GameObject offline = new("Offline");
            offline.SetActive(false);
            _unspawned = offline.AddComponent<NetworkObject>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _made.Clear();
            Object.DestroyImmediate(_unspawned.gameObject);
        }

        [UnityTest]
        public IEnumerator UnloadingAScene_DoesNotMoveADisplayedItem()
        {
            Scene scene = SceneManager.CreateScene(nameof(PlayModeExitTeardownTests));
            Item item = PutOnDisplay(out GameObject holder);
            SceneManager.MoveGameObjectToScene(holder, scene);
            item.gameObject.AddComponent<ForgetWhenDestroyed>();

            // Unity logs an error, which fails the test, for moving what it is destroying.
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        // The station hangs in DontDestroyOnLoad, where a mid-round removal still has to take the item off.
        [Test]
        public void ForgettingAnItemMidRound_TakesItOffItsDisplay()
        {
            Item item = PutOnDisplay(out GameObject holder);
            Object.DontDestroyOnLoad(holder);

            ItemPlacementApplier.Forget(item);

            Assert.IsNull(item.transform.parent);
        }

        [Test]
        public void ADestroyedRoundSubSystem_StopsItsAutoStartLoop()
        {
            GameObject go = new("Rounds");
            _made.Add(go);
            RoundSubSystem rounds = go.AddComponent<RoundSubSystem>();
            typeof(RoundSubSystem).GetMethod("StartAutoStartLoop", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rounds, null);
            CancellationTokenSource source = (CancellationTokenSource)PrivateFields.Get(rounds, "_autoStartCts");
            CancellationToken loop = source.Token;

            // As when the NetworkManager is destroyed first: no OnStopServer, only the destroy.
            Object.DestroyImmediate(go);

            bool stopped = loop.IsCancellationRequested;
            if (!stopped)
            {
                source.Cancel();
            }

            Assert.IsTrue(stopped, "the loop outlives its subsystem");
        }

        /// <summary>An item on a container's display, as a PDA in a body's ID slot.</summary>
        private Item PutOnDisplay(out GameObject holder)
        {
            holder = new GameObject("IdSlot");
            _made.Add(holder);
            holder.SetActive(false);
            AttachedContainer container = holder.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            Link(container);
            Transform slot = new GameObject("Slot").transform;
            slot.SetParent(holder.transform, false);
            PrivateFields.Set(container, "_displays", new[] { slot });
            holder.AddComponent<ContainerItemDisplay>().attachedContainer = container;
            holder.SetActive(true);

            GameObject itemObject = new("Pda");
            _made.Add(itemObject);
            itemObject.SetActive(false);
            Item item = itemObject.AddComponent<Item>();
            Link(item);
            // Its Start registers with a booted world, which this test has none of.
            itemObject.GetComponent<Selectable>().enabled = false;
            itemObject.SetActive(true);
            item.Init("PDA", 1f, new List<Trait>());
            PrivateFields.Set(item, "_holder", ItemHolder.In(container));
            ItemPlacementApplier.Apply(item);
            Assert.IsTrue(item.transform.IsChildOf(slot), "on the display");
            return item;
        }

        /// <summary>FishNet links a behaviour to its NetworkObject at import, not when a test adds one.</summary>
        private void Link(NetworkBehaviour behaviour) =>
            PrivateFields.Set(behaviour, "_networkObjectCache", _unspawned);

        /// <summary>Stands in for <see cref="Item.OnStopNetwork"/>, which FishNet calls from a destroy.</summary>
        private sealed class ForgetWhenDestroyed : MonoBehaviour
        {
            private void OnDestroy() => ItemPlacementApplier.Forget(GetComponent<Item>());
        }
    }
}
