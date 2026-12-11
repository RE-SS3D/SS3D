using System.Collections;
using FishNet;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Keeps the gib look running on every machine: listens for <see cref="GibBroadcast"/> on whichever client is
    /// connected, draws the falling blood, the chunks and the blood splats each frame, settles guts and body parts
    /// (<see cref="GibSettle"/>), and on the server throws the organs out (<see cref="GibOrgans"/>), pours the blood
    /// (<see cref="GibPools"/>) and takes a gibbed body away a moment after it burst (<see cref="HumanGibbing"/>). Made by
    /// itself when play starts, and kept across scenes.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class GibRunner : MonoBehaviour
    {
        private static GibRunner Running;

        private ClientManager _clientManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Ensure()
        {
            if (Running != null || !UnityEngine.Application.isPlaying)
            {
                return;
            }

            GameObject holder = new("Gib Runner") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(holder);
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
            }
        }

        private void OnDestroy()
        {
            if (_clientManager != null)
            {
                _clientManager.UnregisterBroadcast<GibBroadcast>(HandleGib);
                _clientManager = null;
            }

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

            if (_clientManager != null)
            {
                _clientManager.UnregisterBroadcast<GibBroadcast>(HandleGib);
            }

            _clientManager = client;
            _clientManager.RegisterBroadcast<GibBroadcast>(HandleGib);
        }

        private static void HandleGib(GibBroadcast gib, Channel channel)
        {
            GameObject body = gib.Body != null ? gib.Body.gameObject : null;
            GibRemains.Burst(body, gib.Centre, gib.Extents, gib.Seed);
            GibAudio.PlayBurst(gib.Centre);
        }

        private IEnumerator Despawn(NetworkObject body, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            HumanGibbing.ServerRemoveBody(body);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Running = null;
        }
    }
}
