#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections;
using FishNet;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Keeps the gib look running on every machine: listens for <see cref="GibBroadcast"/> and <see cref="DustBroadcast"/> on
    /// whichever client is connected, draws the falling blood, the chunks and the blood splats each frame, settles
    /// guts and body parts (<see cref="GibSettle"/>), and on the server throws the organs out (<see cref="GibOrgans"/>),
    /// pours the blood (<see cref="GibPools"/>) and takes a gibbed body away a moment after it burst
    /// (<see cref="HumanGibbing"/>). Made by itself when play starts, and kept across scenes.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class GibRunner : MonoBehaviour
    {
#if !UNITY_EDITOR
        // Far under any station, where no camera looks and nothing lies.
        private static readonly Vector3 OutOfSight = new(0f, -5000f, 0f);
#endif

        private static GibRunner Running;

        private ClientManager _clientManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Ensure()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (Running != null || !UnityEngine.Application.isPlaying)
            {
                return;
            }

            GameObject holder = new("Gib Runner") { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(holder, typeof(GibRunner));
            Running = holder.AddComponent<GibRunner>();
        }

        /// <summary>Server: despawns <paramref name="body"/> after <paramref name="seconds"/>, unless a player is still in it.</summary>
        internal static void DespawnLater(NetworkObject body, float seconds)
        {
            Ensure();
            if (Running != null)
            {
                Running.StartCoroutine(Running.Despawn(body, seconds));
            }
        }

#if !UNITY_EDITOR
        /// <summary>
        /// Players: plays one burst out of sight as the game starts, and clears it a frame later. A round's first gib
        /// otherwise loads the look, and compiles what it calls in the engine, in the middle of play: 13 ms of a 36 ms frame.
        /// <c>CodeWarmup</c> compiles our own methods, and can't know those.
        /// </summary>
        private IEnumerator Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                yield break;
            }

            GibRemains.Burst(null, OutOfSight, Vector3.one * 0.5f, 0);
            // The chunks fly and are drawn for a frame, which is as much again to compile.
            yield return null;
            GibRemains.ClearAll();
        }
#endif

        private void Update()
        {
            BindClient();
            GibOrgans.Tick();
            GibPools.Tick();
        }

        private void FixedUpdate() => GibSettle.Tick();

        private void LateUpdate()
        {
            // Before the splats: a chunk leaves one where it sticks.
            using (GibProfiling.Chunks.Auto())
            {
                BloodFall.Tick();
                GibChunks.Tick();
            }

            using (GibProfiling.Splats.Auto())
            {
                BloodSplats.Tick();
                GibSpatter.Tick();
            }
        }

        private void OnDestroy()
        {
            UnbindClient();

            if (Running == this)
            {
                Running = null;
            }
        }

        private void BindClient()
        {
            // InstanceFinder logs and rescans the scenes on every miss, and this runs each frame.
            if (NetworkManager.Instances.Count == 0)
            {
                return;
            }

            ClientManager client = InstanceFinder.ClientManager;
            if (client == null || client == _clientManager)
            {
                return;
            }

            UnbindClient();
            _clientManager = client;
            _clientManager.RegisterBroadcast<GibBroadcast>(HandleGib);
            _clientManager.RegisterBroadcast<DustBroadcast>(HandleDust);
        }

        private void UnbindClient()
        {
            if (_clientManager != null)
            {
                _clientManager.UnregisterBroadcast<GibBroadcast>(HandleGib);
                _clientManager.UnregisterBroadcast<DustBroadcast>(HandleDust);
                _clientManager = null;
            }
        }

        private static void HandleGib(GibBroadcast gib, Channel channel)
        {
            GameObject body = gib.Body != null ? gib.Body.gameObject : null;
            float share = gib.Share > 0f ? gib.Share : 1f;
            GibRemains.Burst(body, gib.Centre, gib.Extents, gib.Seed, share);
            GibAudio.PlayBurst(gib.Centre, GibRemains.Spread(share));
        }

        private static void HandleDust(DustBroadcast dust, Channel channel)
        {
            // A host showed it as it happened: what the person wore is gone by now.
            if (dust.Body == null || dust.Body.IsServerInitialized)
            {
                return;
            }

            HumanSkeleton skeleton = dust.Skeleton != null ? dust.Skeleton.GetComponent<HumanSkeleton>() : null;
            if (skeleton != null)
            {
                skeleton.PoseLike(HumanGibbing.Skeleton(dust.Body.gameObject));
            }

            DustAway.Show(dust.Body, skeleton, dust.Seed);
        }

        private IEnumerator Despawn(NetworkObject body, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            HumanGibbing.ServerRemoveBody(body);
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Running = null;
            return 0;
        }
    }
}
