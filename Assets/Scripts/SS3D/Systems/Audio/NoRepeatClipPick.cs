using SS3D.Data;
using SS3D.Data.Generated;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>Picks a random clip from a set of sound ids, never the one it picked last.</summary>
    public sealed class NoRepeatClipPick
    {
        private string _last;

        /// <summary>
        /// A clip from <paramref name="ids"/>, loaded from the Sounds database. False when the set is empty or the picked
        /// clip is missing; <paramref name="id"/> then names the missing one (null for an empty set).
        /// </summary>
        public bool TryPick(string[] ids, out AudioClip clip, out string id)
        {
            clip = null;
            id = null;
            if (ids == null || ids.Length == 0)
            {
                return false;
            }

            int pick = Random.Range(0, ids.Length);
            if (ids.Length > 1 && ids[pick] == _last)
            {
                pick = (pick + 1 + Random.Range(0, ids.Length - 1)) % ids.Length;
            }

            id = ids[pick];
            if (!Assets.TryGet(AssetDatabases.Sounds, id, out clip) || clip == null)
            {
                clip = null;
                return false;
            }

            _last = id;
            return true;
        }
    }
}
