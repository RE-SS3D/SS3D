#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: throws the organs out of gibbed bodies, <see cref="PerFrame"/> a frame over all of them, from the frame after
    /// each burst. Spawning an item is slow, and a body's ten organs on top of its parts made one long frame; hidden behind
    /// the burst, an organ a few frames late doesn't show. The body parts don't wait: the body vanishes the moment it bursts.
    /// </summary>
    internal static class GibOrgans
    {
        private const int PerFrame = 4;

        // The organs a body is thrown apart into, and the zone each comes out of.
        private static readonly (string Id, BodyZone Zone)[] Organs =
        {
            (Items.HumanBrain, BodyZone.Head),
            (Items.HumanEye, BodyZone.Head),
            (Items.HumanEye, BodyZone.Head),
            (Items.HumanHeart, BodyZone.Chest),
            (Items.HumanLungLeft, BodyZone.Chest),
            (Items.HumanLungRight, BodyZone.Chest),
            (Items.HumanLiver, BodyZone.Groin),
            (Items.HumanStomach, BodyZone.Groin),
            (Items.HumanIntestineSmall, BodyZone.Groin),
            (Items.HumanIntestineLarge, BodyZone.Groin),
        };

        private static readonly Queue<Organ> Waiting = new();

        private readonly struct Organ
        {
            public Organ(string id, Bounds from, Vector3 middle, System.Random random)
            {
                Added = Time.frameCount;
                Id = id;
                From = from;
                Middle = middle;
                Random = random;
            }

            /// <summary>The frame its body burst in.</summary>
            public int Added { get; }

            public string Id { get; }

            /// <summary>The zone of the body it comes out of, as the body stood.</summary>
            public Bounds From { get; }

            /// <summary>The middle of the body, which it is thrown away from.</summary>
            public Vector3 Middle { get; }

            public System.Random Random { get; }
        }

        /// <summary>Server: the organs of a body about to burst, without its head's when <paramref name="hasHead"/> is false.</summary>
        /// <returns>How many there are.</returns>
        public static int Add(IReadOnlyDictionary<BodyZone, Bounds> zones, Bounds whole, bool hasHead, System.Random random)
        {
            int added = 0;
            foreach ((string id, BodyZone zone) in Organs)
            {
                if (zone != BodyZone.Head || hasHead)
                {
                    Waiting.Enqueue(new Organ(id, zones.TryGetValue(zone, out Bounds bounds) ? bounds : whole, whole.center, random));
                    added++;
                }
            }

            return added;
        }

        /// <summary>Once a frame, from <see cref="GibRunner"/>.</summary>
        public static void Tick()
        {
            if (Waiting.Count == 0)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = GibProfiling.ServerGib.Auto();
            if (!SubSystems.TryGet(out ItemSubSystem items) || !items.IsServerInitialized)
            {
                // The server stopped with some still to come.
                Waiting.Clear();
                return;
            }

            for (int i = 0; i < PerFrame && Waiting.Count > 0 && Waiting.Peek().Added != Time.frameCount; i++)
            {
                Spawn(items, Waiting.Dequeue());
            }
        }

        private static void Spawn(ItemSubSystem items, Organ organ)
        {
            System.Random random = organ.Random;
            Vector3 at = organ.From.center + Vector3.Scale(GibRemains.InsideSphere(random), organ.From.extents * 0.5f);
            Quaternion rotation = Quaternion.Euler(GibRemains.Range(random, 0f, 360f), GibRemains.Range(random, 0f, 360f),
                GibRemains.Range(random, 0f, 360f));
            Item item = items.SpawnItem(organ.Id, at, rotation, isLogged: false);
            HumanGibbing.ThrowPiece(item, organ.Middle, random);
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Waiting.Count;
            Waiting.Clear();
            return found;
        }
    }
}
