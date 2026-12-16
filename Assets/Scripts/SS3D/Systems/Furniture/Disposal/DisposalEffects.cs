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
        /// <summary>How hard things are thrown out, m/s, along and up.</summary>
        private const float ItemSpeed = 2.2f;

        private const float ItemLift = 1.5f;
        private const float BodySpeed = 3f;

        public static void Play(string clip, Vector3 position)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null);
            }
        }

        /// <summary>A random way along the floor.</summary>
        public static Vector3 AnyWay()
        {
            float angle = Random.value * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        /// <summary>Lets <paramref name="item"/> out at <paramref name="origin"/> and tosses it along <paramref name="direction"/>.</summary>
        public static void Toss(Item item, Vector3 origin, Vector3 direction)
        {
            if (item == null || !ItemLifecycle.ServerReleaseToWorld(item, origin, Quaternion.Euler(0f, Random.value * 360f, 0f)))
            {
                return;
            }

            // A little off line each, so a flush of many lands in a spread rather than one heap.
            Vector3 way = Quaternion.AngleAxis(Random.Range(-15f, 15f), Vector3.up) * direction;
            item.ServerLaunch((way * (ItemSpeed * Random.Range(0.7f, 1f))) + (Vector3.up * ItemLift), Random.insideUnitSphere * 6f);
        }

        /// <summary>Puts a body that has just left a stow at <paramref name="origin"/> and shoves it along <paramref name="direction"/>.</summary>
        public static void Toss(GameObject body, Vector3 origin, Vector3 direction)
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
                ragdoll.ServerApplyBlast(direction * BodySpeed, false);
            }
        }
    }
}
