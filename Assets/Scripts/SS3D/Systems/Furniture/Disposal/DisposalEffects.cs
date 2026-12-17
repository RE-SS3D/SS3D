using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Server: the disposal network's sounds, and the throwing out of what leaves it.</summary>
    public static class DisposalEffects
    {
        /// <summary>How fast things leave the floor, m/s: more for a longer throw.</summary>
        private const float Lift = 1.5f;

        private const float LiftPerTile = 0.15f;

        /// <summary>A body is pushed no harder than this, m/s.</summary>
        private const float MaxBodySpeed = 8f;

        public static void Play(string clip, Vector3 position)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null);
            }
        }

        /// <summary>Server: the paper a torn-open parcel leaves on the floor at <paramref name="at"/>, a mop's to take up.</summary>
        public static void LeaveShreds(NetworkObject shreds, Vector3 at)
        {
            if (shreds == null)
            {
                return;
            }

            // In the middle of its tile, as /tg/'s decal lies.
            Vector3 tile = new(Mathf.Round(at.x), at.y, Mathf.Round(at.z));
            NetworkObject left = Object.Instantiate(shreds, tile, Quaternion.Euler(0f, Random.value * 360f, 0f));
            InstanceFinder.ServerManager.Spawn(left);
        }

        /// <summary>A random way along the floor.</summary>
        public static Vector3 AnyWay()
        {
            float angle = Random.value * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        /// <summary>Lets <paramref name="item"/> out at <paramref name="origin"/> and tosses it along <paramref name="direction"/>.</summary>
        public static void Toss(Item item, Vector3 origin, Vector3 direction, float tiles)
        {
            if (item == null || !ItemLifecycle.ServerReleaseToWorld(item, origin, Quaternion.Euler(0f, Random.value * 360f, 0f)))
            {
                return;
            }

            // A little off line each, so a flush of many lands in a spread rather than one heap.
            Vector3 way = Quaternion.AngleAxis(Random.Range(-15f, 15f), Vector3.up) * direction;
            item.ServerLaunch((way * (SpeedFor(tiles) * Random.Range(0.8f, 1f))) + (Vector3.up * LiftFor(tiles)),
                Random.insideUnitSphere * 6f);
        }

        /// <summary>Puts a body that has just left a stow at <paramref name="origin"/> and shoves it along <paramref name="direction"/>.</summary>
        public static void Toss(GameObject body, Vector3 origin, Vector3 direction, float tiles)
        {
            if (body == null)
            {
                return;
            }

            bool lying = body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown;
            if (lying)
            {
                StowRegistry.Place(body, origin);
            }
            else
            {
                BodyMover.ServerTeleport(body, origin, direction.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(direction, Vector3.up)
                    : body.transform.rotation);
            }

            if (ragdoll != null)
            {
                ragdoll.ServerApplyBlast(direction * Mathf.Min(SpeedFor(tiles), MaxBodySpeed), false);
            }
        }

        private static float LiftFor(float tiles) => Lift + (LiftPerTile * tiles);

        /// <summary>The speed along the floor that carries a thing about <paramref name="tiles"/> before it lands.</summary>
        private static float SpeedFor(float tiles)
        {
            float lift = LiftFor(tiles);
            float airtime = (lift + Mathf.Sqrt((lift * lift) + 9.81f)) / 9.81f;
            return tiles / airtime;
        }
    }
}
