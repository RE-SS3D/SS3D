using System;
using System.Collections;
using System.Linq;
using FishNet;
using FishNet.Connection;
using FishNet.Managing.Scened;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Networking;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using UnityEngine;
using UnityEngine.TestTools;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace SS3D.Tests
{
    // Guards: a host whose client connects before Game has loaded still logs in (player-control.md Pitfalls) · Not cheaper because: the bug is the order of FishNet's start-scene handshake, Unity's scene swap and the login spawn
    [Category(TestCategories.Lifecycle)]
    [Category(TestCategories.Nightly)]
    public class HostLogin_GameStillLoading_HostPerspective : PlayModeTest
    {
        private SceneProcessorBase _defaultProcessor;
        private HeldSceneProcessor _heldProcessor;

        /// <summary>
        /// How long Game stays held after the host's client has answered that it has no start scenes. At 0 Game replaces
        /// the menu scene around the moment the login object reaches the client; at 0.5 s a login sent then has passed,
        /// and its Player spawned, with the menu scene still up.
        /// </summary>
        private static float[] HeldSeconds() => new[] { 0f, 0.5f };

        [UnityTearDown]
        public IEnumerator UnityTearDown()
        {
            if (_heldProcessor != null)
            {
                _heldProcessor.Release();
                InstanceFinder.SceneManager.SetSceneProcessor(_defaultProcessor);
                UnityEngine.Object.Destroy(_heldProcessor);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator HostLogsInWhenItsClientConnectsBeforeGameHasLoaded([ValueSource(nameof(HeldSeconds))] float heldSeconds)
        {
            yield return PrepareNetworkTestEnvironment();
            SetApplicationSettings(NetworkType.Host);

            // The first test of a Play session boots from scratch; later ones keep the NetworkManager.
            bool alreadyBooted = InstanceFinder.NetworkManager != null;
            if (alreadyBooted)
            {
                HoldSceneLoads(heldSeconds);
            }

            LoadStartupScene();

            if (!alreadyBooted)
            {
                yield return WaitFor(() => InstanceFinder.NetworkManager != null, 30f, "a NetworkManager");
                HoldSceneLoads(heldSeconds);
            }

            yield return WaitFor(() => _heldProcessor.SceneWhenClientAnswered != null, 30f, "the host's client to report its start scenes");
            Assert.AreNotEqual(Scenes.Game, _heldProcessor.SceneWhenClientAnswered, "Game must still be loading then, or this test proves nothing.");

            yield return WaitForLobbyLoaded();
            ServerHelpers.UseTestEndBeat();
            yield return WaitFor(IsLoggedIn, 10f, "the host to log in");

            // The menu scene unloads in the background: what was spawned into it goes a few frames after Game is up.
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(IsLoggedIn(), "The host's Player went away with the menu scene.");
            Assert.IsEmpty(
                InstanceFinder.ServerManager.Objects.Spawned.Values.Where(spawned => spawned.GetComponent<UnauthorizedPlayer>() != null),
                "A finished login must leave no UnauthorizedPlayer behind.");
        }

        protected override bool UseMockUpInputs() => false;

        private static bool IsLoggedIn()
        {
            Player player = SubSystems.Get<PlayerSubSystem>().GetPlayer(ServerHelpers.LocalCkey);
            return player != null && player.Owner.IsLocalClient;
        }

        private static IEnumerator WaitFor(Func<bool> condition, float timeout, string what)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, $"Timed out after {timeout} s waiting for {what}.");
                yield return null;
            }
        }

        private void HoldSceneLoads(float heldSeconds)
        {
            SceneManager sceneManager = InstanceFinder.SceneManager;
            _defaultProcessor = sceneManager.GetSceneProcessor();
            _heldProcessor = sceneManager.gameObject.AddComponent<HeldSceneProcessor>();
            _heldProcessor.Initialize(sceneManager);
            _heldProcessor.Hold(heldSeconds);
            sceneManager.SetSceneProcessor(_heldProcessor);
        }

        /// <summary>FishNet's own scene loading, except that no load activates until a client has answered on its start scenes.</summary>
        private sealed class HeldSceneProcessor : DefaultSceneProcessor
        {
            private float _heldSeconds;
            private float _releaseTime = float.PositiveInfinity;

            /// <summary>The active scene when the client answered; null until it has.</summary>
            public string SceneWhenClientAnswered { get; private set; }

            public override bool IsPercentComplete() => Time.realtimeSinceStartup >= _releaseTime && base.IsPercentComplete();

            public void Hold(float heldSeconds)
            {
                _heldSeconds = heldSeconds;
                SceneManager.OnClientLoadedStartScenes += HandleClientLoadedStartScenes;
            }

            public void Release()
            {
                SceneManager.OnClientLoadedStartScenes -= HandleClientLoadedStartScenes;
                _releaseTime = 0f;
            }

            private void HandleClientLoadedStartScenes(NetworkConnection connection, bool asServer)
            {
                if (asServer)
                {
                    SceneWhenClientAnswered = UnitySceneManager.GetActiveScene().name;
                    _releaseTime = Time.realtimeSinceStartup + _heldSeconds;
                }
            }
        }
    }
}
