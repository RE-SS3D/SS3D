using System.Collections.Generic;
using FishNet;
using FishNet.Managing.Client;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// What strikes the station from outside, and machines that spit sparks (event-director.md §5). The server decides where a
    /// meteor hits and when; every client only sees it fly. Plain and process-wide (SystemsBootstrap).
    /// </summary>
    public sealed class HazardSubSystem : SubSystem, ISessionScoped
    {
        /// <summary>From the first sight of a rock to its impact.</summary>
        public const float FlightSeconds = 2.5f;

        /// <summary>How far out a rock is first seen, in tiles; less when something else is built there.</summary>
        private const int FarthestStart = 40;

        /// <summary>Structural force: opens whatever it hits.</summary>
        private const float HullForce = 1000f;

        private const float Height = 1f;

        private readonly List<Meteor> _meteors = new();
        private ClientManager _client;

        /// <summary>Server: rocks that haven't hit yet.</summary>
        public int MeteorsInFlight => _meteors.Count;

        /// <summary>
        /// Server: a rock flies straight <paramref name="inward"/> at the wall or window on <paramref name="hull"/>, breaks it, and
        /// bursts in the room behind.
        /// </summary>
        /// <param name="outside">Open tiles in front of the hull.</param>
        /// <param name="yield">Of the blast behind the hull.</param>
        /// <param name="falloff">Of that blast.</param>
        public void ServerLaunchMeteor(TileCoord hull, Vector2Int inward, int outside, float yield, float falloff)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            _meteors.Add(new Meteor(hull, hull.Offset(inward), Time.time + FlightSeconds, yield, falloff));
            Vector3 up = Vector3.up * Height;
            InstanceFinder.ServerManager.Broadcast(new MeteorBroadcast
            {
                From = TileMaps.CentreOf(hull.Offset(inward * -Mathf.Min(outside, FarthestStart))) + up,
                To = TileMaps.CentreOf(hull) + up,
                Seconds = FlightSeconds,
                Size = MeteorView.SizeFor(yield),
            });
        }

        /// <summary>Server: <see cref="Sparks.ServerEmit"/>, with sparks to see.</summary>
        public static void ServerSpark(Vector3 position, object sender)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            Sparks.ServerEmit(position, sender);
            InstanceFinder.ServerManager.Broadcast(new SparksBroadcast { Position = position });
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Clears;

        /// <summary>A rock on its way belongs to the station it was thrown at.</summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _meteors.Count;
            _meteors.Clear();
            return found;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            SessionScope.Register(this);
        }

        protected override void OnDestroyed()
        {
            SessionScope.Unregister(this);
            Bind(null);
            base.OnDestroyed();
        }

        private void Update()
        {
            BindClient();
            if (_meteors.Count == 0)
            {
                return;
            }

            if (!InstanceFinder.IsServerStarted)
            {
                _meteors.Clear();
                return;
            }

            for (int i = _meteors.Count - 1; i >= 0; i--)
            {
                Meteor meteor = _meteors[i];
                if (Time.time >= meteor.HitsAt)
                {
                    _meteors.RemoveAt(i);
                    ServerHit(meteor);
                }
            }
        }

        private static void ServerHit(in Meteor meteor)
        {
            if (!SubSystems.TryGet(out StructuralDamageSubSystem structures))
            {
                return;
            }

            structures.TryApplyStructuralDamage(meteor.Hull, HullForce, StructuralDamageSource.Other);
            structures.QueueBlast(meteor.Behind, meteor.Yield, meteor.Falloff, smallSound: true);
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, StructuralAudioTrackIds.MetalBreak[0], TileMaps.CentreOf(meteor.Hull) + (Vector3.up * Height),
                    null, false, 1f, SoundPitch.Vary(), 4f, 45f);
            }
        }

        private void BindClient()
        {
            // InstanceFinder logs and rescans the scenes on every miss, and this runs each frame.
            if (FishNet.Managing.NetworkManager.Instances.Count > 0 && InstanceFinder.ClientManager is { } client && client != _client)
            {
                Bind(client);
            }
        }

        private void Bind(ClientManager client)
        {
            if (_client != null)
            {
                _client.UnregisterBroadcast<MeteorBroadcast>(HandleMeteor);
                _client.UnregisterBroadcast<SparksBroadcast>(HandleSparks);
            }

            _client = client;
            if (_client != null)
            {
                _client.RegisterBroadcast<MeteorBroadcast>(HandleMeteor);
                _client.RegisterBroadcast<SparksBroadcast>(HandleSparks);
            }
        }

        private static void HandleMeteor(MeteorBroadcast meteor, Channel channel) => MeteorView.Fly(meteor);

        private static void HandleSparks(SparksBroadcast sparks, Channel channel) => SteelWallDamageVfx.PlaySparks(sparks.Position, Vector3.up);

        private readonly struct Meteor
        {
            public Meteor(TileCoord hull, TileCoord behind, float hitsAt, float yield, float falloff)
            {
                Hull = hull;
                Behind = behind;
                HitsAt = hitsAt;
                Yield = yield;
                Falloff = falloff;
            }

            public TileCoord Hull { get; }

            public TileCoord Behind { get; }

            public float HitsAt { get; }

            public float Yield { get; }

            public float Falloff { get; }
        }
    }
}
