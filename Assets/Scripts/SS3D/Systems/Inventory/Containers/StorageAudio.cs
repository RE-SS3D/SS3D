using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The rustle of an item going into or out of carried storage, as /tg/'s <c>atom_storage</c> plays <c>SFX_RUSTLE</c>
    /// (<c>rustle1-5.ogg</c>, volume 50, a shorter range) on every insert and removal (the owner's Sound Bible pick).
    /// </summary>
    public static class StorageAudio
    {
        /// <summary>/tg/station <c>sound/effects/rustle1.ogg</c> to <c>rustle5.ogg</c>.</summary>
        public static readonly string[] Rustle =
        {
            "687334f343a743f0ac6dff82fd196a8c", "1c7bdac7a66b4736985f3d36668beb2e", "4cfee38211944f3994ffd220c890b44e",
            "b2c911015a2d4ba2b804862570daaeef", "66a2a83e955f4ece815b33d8fe1d684f",
        };

        private const float Volume = 0.5f;
        private const float MaxRange = 10f;

        /// <summary>
        /// Storage you carry: a storage panel on an item, such as a backpack or a toolbelt. A locker's or a cargo
        /// crate's storage and the body's own slots don't rustle, as /tg/'s closets, crates and worn slots don't. A
        /// crate is an item you can drag, so what sets it apart is its door: storage behind an
        /// <see cref="IStorageAccessGate"/> is furniture, not a bag.
        /// </summary>
        public static bool IsCarriedStorage(AttachedContainer container) =>
            container != null && container.HasUi && container.GetComponentInParent<Item>(true) != null
            && container.GetComponentInParent<IStorageAccessGate>(true) == null;

        /// <summary>Server: rustles at whichever end of a move is carried storage, if either is.</summary>
        public static void ServerPlayRustle(AttachedContainer from, AttachedContainer to)
        {
            AttachedContainer storage = IsCarriedStorage(to) ? to : IsCarriedStorage(from) ? from : null;
            if (storage == null || !storage.IsServerInitialized || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            audio.PlayAudioSource(AudioType.Sfx, Rustle[Random.Range(0, Rustle.Length)], storage.transform.position, null,
                false, Volume, Random.Range(0.9f, 1.1f), 1f, MaxRange);
        }
    }
}
