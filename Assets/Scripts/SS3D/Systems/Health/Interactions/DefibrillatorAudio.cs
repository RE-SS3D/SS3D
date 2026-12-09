using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health.Interactions
{
    /// <summary>
    /// /tg/station's defibrillator sounds, the owner's Sound Bible picks: the zap of every shock, then the unit's
    /// success chime or failure buzz. SS3D's defibrillator shocks at once and never recharges, so /tg/'s
    /// <c>defib_charge</c> and <c>defib_ready</c> have nothing to play on yet.
    /// </summary>
    public static class DefibrillatorAudio
    {
        /// <summary>/tg/ <c>defib_zap.ogg</c>.</summary>
        public const string Zap = "855cf068caaf4587942b1c029ae91979";

        /// <summary>/tg/ <c>defib_success.ogg</c>: the heart restarted.</summary>
        public const string Success = "9c3ff4366bf144929e5a767f735d7819";

        /// <summary>/tg/ <c>defib_failed.ogg</c>: no response.</summary>
        public const string Failed = "85851c6a680c439ea98e09cf47d9a48d";

        /// <summary>
        /// The unit's verdict after the zap. A shock to a beating heart buzzes too, as /tg/'s defibrillator does for a
        /// patient "not in a valid state".
        /// </summary>
        public static string VerdictFor(DefibrillatorOutcome outcome) => outcome switch
        {
            DefibrillatorOutcome.Success => Success,
            DefibrillatorOutcome.NoResponse or DefibrillatorOutcome.UnnecessaryShock => Failed,
            _ => null,
        };

        /// <summary>Server: the shock's zap and the unit's verdict, at the patient.</summary>
        public static void ServerPlay(Vector3 position, DefibrillatorOutcome outcome)
        {
            if (outcome == DefibrillatorOutcome.WrongZone || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            audio.PlayAudioSource(AudioType.Sfx, Zap, position, null, false, 0.6f);
            string verdict = VerdictFor(outcome);
            if (verdict != null)
            {
                audio.PlayAudioSource(AudioType.Sfx, verdict, position, null, false, 0.5f);
            }
        }
    }
}
