using System;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>How far one way of speaking carries (comms.md §3, §8), eye to eye in metres.</summary>
    [Serializable]
    public struct SpeechRange
    {
        [Tooltip("Within this distance, with nothing blocking, the line reads in full.")]
        public float Clear;

        [Tooltip("Beyond this distance nothing of the line shows. Between Clear and here it is garbled (a whisper shows only '…').")]
        public float Reach;

        [Tooltip("A blocked line within this distance comes through garbled; beyond it, nothing shows. 0: a blocked line never shows.")]
        public float Grace;

        public SpeechRange(float clear, float reach, float grace)
        {
            Clear = clear;
            Reach = reach;
            Grace = grace;
        }
    }
}
