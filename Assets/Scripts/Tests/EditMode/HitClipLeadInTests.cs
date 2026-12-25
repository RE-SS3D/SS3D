using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>A hit is heard as it lands: from where its clip starts, the blow comes at once.</summary>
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

            int start = (int)(HitClipLeadIn.Of(clipId) * clip.frequency) * clip.channels;
            int first = System.Array.FindIndex(samples, sample => Mathf.Abs(sample) >= 0.25f * peak);
            float wait = (first - start) / (float)(clip.channels * clip.frequency);
            Assert.That(wait, Is.InRange(-0.002f, MaxWait), $"{clip.name}: seconds from its start to its blow");
        }
    }
}
