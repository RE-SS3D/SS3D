using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Screens;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// What every client sees and hears when the station's gravity comes on or goes off: /tg/ <c>shake_everyone()</c>'s
    /// <c>shake_camera(15, 1)</c>, a 1.5 s shake, and <c>alert.ogg</c> at full volume. /tg/ plays the alert from the
    /// generator for everyone on the level; here it plays at the camera, so the whole station hears it alike.
    /// </summary>
    public static class GravityShiftPresentation
    {
        private const float ShakeAmplitude = 0.25f;
        private const float ShakeSeconds = 1.5f;
        private const float AlertVolume = 1f;
        private const float AlertMinRange = 20f;
        private const float AlertMaxRange = 60f;

        public static void Play()
        {
            CameraFollow follow = SceneRegistry<CameraFollow>.Count > 0 ? SceneRegistry<CameraFollow>.All[0] : null;
            if (follow == null)
                return;

            follow.AddImpulse(ShakeAmplitude, ShakeSeconds);
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSourceLocal(AudioType.Sfx, GravityGeneratorAudioTrackIds.Alert, follow.transform.position, null,
                    false, AlertVolume, 1f, AlertMinRange, AlertMaxRange);
            }
        }
    }
}
