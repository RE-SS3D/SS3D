using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Client: a device that shows when a voice comes from it, such as a holopad. It registers in
    /// <see cref="SS3D.Core.SceneRegistry{T}"/>; <see cref="DeviceSpeech"/> finds it by where the line comes from.
    /// </summary>
    public interface IDeviceMouth
    {
        /// <summary>Where its voice comes from: the <see cref="DeviceSpeechSource.Point"/> the server gave.</summary>
        Vector3 Mouth { get; }

        /// <summary>A line begins. <paramref name="toward"/> is where the person spoken to stood; null for a warning to all.</summary>
        void BeginSpeaking(Vector3? toward);

        void EndSpeaking();
    }
}
