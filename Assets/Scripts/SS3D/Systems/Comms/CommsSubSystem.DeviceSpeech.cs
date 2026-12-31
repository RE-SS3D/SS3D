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
        public string Sender;
        public string Text;

        /// <summary>A warning: it cuts off what the same voice was saying.</summary>
        public bool IsUrgent;
    }

    /// <summary>Speech from a device (comms.md §3). It carries as a voice does and needs no headset.</summary>
    public partial class CommsSubSystem
    {
        /// <summary>Metres beyond which nobody is sent the line: the reach of normal speech (<c>LocalSpeechConfig.Speak</c>).</summary>
        public const float DeviceSpeechReach = 15f;

        /// <summary>Client: a device nearby said something.</summary>
        public event Action<DeviceSpeechMessage> DeviceSpeechReceived;

        /// <summary>
        /// Server: says <paramref name="text"/> out loud at each of <paramref name="points"/>. Someone near several hears it
        /// once, from the nearest.
        /// </summary>
        public void SendDeviceSpeech(IReadOnlyList<Vector3> points, string sender, string text, bool isUrgent)
        {
            if (!IsServerInitialized || points.Count == 0 || !TryNormalizeText(text, out text) || !SubSystems.TryGet(out EntitySubSystem entities)) return;
            _serverLog.Append($"[Device] [{sender}] {text}");
            foreach (NetworkConnection client in InstanceFinder.ServerManager.Clients.Values)
            {
                if (!entities.TryGetSpawnedEntity(client, out Entity listener)) continue;
                Vector3 ear = listener.ViewPoint != null ? listener.ViewPoint.transform.position : listener.Position;
                if (!TryNearest(points, ear, DeviceSpeechReach, out Vector3 point)) continue;
                InstanceFinder.ServerManager.Broadcast(client, new DeviceSpeechMessage { Point = point, Sender = sender, Text = text, IsUrgent = isUrgent });
            }
        }

        internal static bool TryNearest(IReadOnlyList<Vector3> points, Vector3 ear, float reach, out Vector3 nearest)
        {
            nearest = default;
            float best = reach * reach;
            bool found = false;
            foreach (Vector3 point in points)
            {
                float distance = (point - ear).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = point;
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
