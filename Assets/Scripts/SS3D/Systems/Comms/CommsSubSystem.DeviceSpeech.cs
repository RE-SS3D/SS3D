using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>A line said out loud by something that isn't a body, such as the station AI through a camera.</summary>
    [Serializable]
    public struct DeviceSpeechMessage : IBroadcast
    {
        /// <summary>Where it comes from.</summary>
        public Vector3 Point;
        /// <summary>Where the person it speaks to stands; the same as <see cref="Point"/> when it speaks to nobody in particular.</summary>
        public Vector3 Toward;
        public string Sender;
        public string Text;

        /// <summary>A warning: it cuts off what the same voice was saying.</summary>
        public bool IsUrgent;

        /// <summary>Speed and pitch of the voice, 1 for its own; a station AI on its last battery drags.</summary>
        public float Tempo;
    }

    /// <summary>Server: one device a line comes from, and where the person it speaks to stands; null for everyone in reach.</summary>
    public readonly struct DeviceSpeechSource
    {
        public DeviceSpeechSource(Vector3 point, Vector3? toward = null)
        {
            Point = point;
            Toward = toward;
        }

        public Vector3 Point { get; }

        public Vector3? Toward { get; }
    }

    /// <summary>Speech from a device (comms.md §3). It carries as a voice does and needs no headset.</summary>
    public partial class CommsSubSystem
    {
        /// <summary>Metres beyond which nobody is sent the line: the reach of normal speech (<c>LocalSpeechConfig.Speak</c>).</summary>
        public const float DeviceSpeechReach = 15f;

        /// <summary>Client: a device nearby said something.</summary>
        public event Action<DeviceSpeechMessage> DeviceSpeechReceived;

        /// <summary>
        /// Server: says <paramref name="text"/> out loud from each of <paramref name="sources"/>. Someone near several hears it
        /// once, from the nearest.
        /// </summary>
        public void SendDeviceSpeech(IReadOnlyList<DeviceSpeechSource> sources, string sender, string text, bool isUrgent, float tempo = 1f)
        {
            if (!IsServerInitialized || sources.Count == 0 || !TryNormalizeText(text, out text) || !SubSystems.TryGet(out EntitySubSystem entities)) return;
            _serverLog.Append($"[Device] [{sender}] {text}");
            foreach (NetworkConnection client in InstanceFinder.ServerManager.Clients.Values)
            {
                if (!entities.TryGetSpawnedEntity(client, out Entity listener)) continue;
                Vector3 ear = listener.ViewPoint != null ? listener.ViewPoint.transform.position : listener.Position;
                if (!TryNearest(sources, ear, DeviceSpeechReach, out DeviceSpeechSource source)) continue;
                InstanceFinder.ServerManager.Broadcast(client, new DeviceSpeechMessage
                {
                    Point = source.Point, Toward = source.Toward ?? source.Point, Sender = sender, Text = text, IsUrgent = isUrgent, Tempo = tempo,
                });
            }
        }

        internal static bool TryNearest(IReadOnlyList<DeviceSpeechSource> sources, Vector3 ear, float reach, out DeviceSpeechSource nearest)
        {
            nearest = default;
            float best = reach * reach;
            bool found = false;
            foreach (DeviceSpeechSource source in sources)
            {
                float distance = (source.Point - ear).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = source;
                found = true;
            }

            return found;
        }

        private void RegisterDeviceSpeechBroadcast() =>
            InstanceFinder.ClientManager.RegisterBroadcast<DeviceSpeechMessage>(OnClientReceiveDeviceSpeech);

        private void UnregisterDeviceSpeechBroadcast()
        {
            if (InstanceFinder.ClientManager != null)
                InstanceFinder.ClientManager.UnregisterBroadcast<DeviceSpeechMessage>(OnClientReceiveDeviceSpeech);
        }

        private void OnClientReceiveDeviceSpeech(DeviceSpeechMessage message, Channel channel) => DeviceSpeechReceived?.Invoke(message);
    }
}
