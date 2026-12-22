using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// /tg/station's gib sounds, the owner's Sound Bible picks (Melee &amp; bodies): the wet burst of a body, and the squish
    /// of a foot landing on what is left of it (<see cref="FootstepAudio"/>). Both are played by each client for itself, as
    /// the gib's look is, so nothing is sent.
    /// </summary>
    public static class GibAudio
    {
        /// <summary>/tg/ <c>blobattack.ogg</c>, what its gib spawner plays: a body bursting.</summary>
        public const string Burst = "7416e4b6d2294c7ea4e6571d1eb42b36";

        /// <summary>/tg/ <c>gib_step.ogg</c>, its gibs' <c>squish_sound</c>: stepping on them.</summary>
        public const string Step = "9a770372aa7e4e8996c011b6c0b88a21";

        /// <summary>As loud as a step on plating, as /tg/ has it.</summary>
        public const float StepVolume = 0.5f;

        private const float BurstVolume = 0.75f;
        private const float BurstRange = 17f;

        // Metres from where a foot lands to what it treads on.
        private const float FootReach = 0.16f;

        // Litres of wet blood on a tile that a step squishes in: a pool, not the film at its edge. The pools are what a burst
        // body mostly leaves where it stood, as /tg/'s gibs are; the chunks fly metres off.
        private const float PoolLitres = 0.5f;

        [RoundScoped]
        private static readonly Collider[] Underfoot = new Collider[24];

        /// <summary>Client: a body bursting at <paramref name="at"/>.</summary>
        public static void PlayBurst(Vector3 at, float spread = 1f)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                // A small body's burst is quieter and higher.
                float volume = BurstVolume * Mathf.Lerp(0.4f, 1f, spread);
                float pitch = Random.Range(0.9f, 1.1f) * Mathf.Lerp(1.4f, 1f, spread);
                audio.PlayAudioSourceLocal(AudioType.Sfx, Burst, at, null, false, volume, pitch, 1f, BurstRange);
            }
        }

        /// <summary>Whether a foot landing at <paramref name="foot"/> treads on guts, an organ, a chunk of meat or a tile bloody enough.</summary>
        public static bool IsUnderfoot(Vector3 foot)
        {
            if (FloorLiquidView.WetLitresUnder(foot, CoreReagents.Blood) >= PoolLitres || GibChunks.LiesNear(foot, FootReach))
            {
                return true;
            }

            int count = Physics.OverlapSphereNonAlloc(foot, FootReach, Underfoot, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = Underfoot[i].attachedRigidbody;
                Underfoot[i] = null;
                found |= body != null && (body.TryGetComponent(out GibLink _) || body.TryGetComponent(out GutRope _)
                                          || body.TryGetComponent(out OrganInstance _));
            }

            return found;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            System.Array.Clear(Underfoot, 0, Underfoot.Length);
            return 0;
        }
    }
}
