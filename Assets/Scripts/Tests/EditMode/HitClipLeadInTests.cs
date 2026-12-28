using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A hit is heard as it lands: its clip opens with the blow. Imports often come with up to a second of near silence first,
    /// which sounded late (the owner, 2026-12-25); trim it off the file.
    /// </summary>
    public class HitClipLeadInTests
    {
        private const float MaxWait = 0.03f;

        /// <summary>Not the energy hits, which start at once: they stay compressed in memory, so their samples can't be read.</summary>
        private static IEnumerable<string> Clips()
        {
            foreach (string[] set in new[]
            {
                MeleeAudio.Punch, MeleeAudio.BluntHit, MeleeAudio.BladeHit, MeleeAudio.StunHit, MeleeAudio.BurnHit,
                CombatAudioTrackIds.FleshHit, CombatAudioTrackIds.BulletFleshHit, CombatAudioTrackIds.SurfaceHit, StructuralAudioTrackIds.MetalHit,
                StructuralAudioTrackIds.WoodHit, StructuralAudioTrackIds.GlassHit, new[] { MeleeAudio.Miss, MeleeAudio.Shove, HealthAudioTrackIds.Splat, HealthAudioTrackIds.Blood1 },
            })
            {
                foreach (string clip in set)
                {
                    yield return clip;
                }
            }
        }

        [TestCaseSource(nameof(Clips))]
        public void Clip_SoundsAtOnceFromItsStart(string clipId)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(clipId));
            Assert.IsNotNull(clip, clipId);
            Assert.IsTrue(clip.LoadAudioData());
            float[] samples = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(samples, 0));

            float peak = 0f;
            foreach (float sample in samples)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            int first = System.Array.FindIndex(samples, sample => Mathf.Abs(sample) >= 0.25f * peak);
            float wait = first / (float)(clip.channels * clip.frequency);
            Assert.That(wait, Is.LessThan(MaxWait), $"{clip.name}: seconds of near silence to trim off its start");
        }
    }
}
