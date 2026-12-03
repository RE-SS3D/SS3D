using System;
using NUnit.Framework;
using SS3D.Systems.Comms;

namespace SS3D.Tests.EditMode
{
    // Guards: the shocked stutter (a port of /tg/'s speech stutter): which words stutter, how many times the first sound repeats, digraphs, leading punctuation and numbers · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class SpeechStutterTests
    {
        [Test]
        public void HighRolls_LeaveSpeechAlone()
        {
            Assert.That(SpeechStutter.Apply("cut the power", Always(0.99f)), Is.EqualTo("cut the power"));
        }

        [Test]
        public void TheLowestRoll_RepeatsTheFirstSoundFourTimes()
        {
            Assert.That(SpeechStutter.Apply("power", Always(0f)), Is.EqualTo("p-p-p-power"));
        }

        [Test]
        public void TheRepeatCount_FollowsTheRolls()
        {
            // Word roll, then the four-times roll, the three-times roll and the twice roll.
            Assert.That(SpeechStutter.Apply("power", Rolls(0.5f, 0.5f, 0.1f)), Is.EqualTo("p-p-power"));
            Assert.That(SpeechStutter.Apply("power", Rolls(0.5f, 0.5f, 0.5f, 0.5f)), Is.EqualTo("p-power"));
            Assert.That(SpeechStutter.Apply("power", Rolls(0.5f, 0.5f, 0.5f, 0.95f)), Is.EqualTo("power"));
        }

        [Test]
        public void Digraphs_RepeatAsOneSound()
        {
            Assert.That(SpeechStutter.Apply("the", Rolls(0.5f, 0.5f, 0.5f, 0.5f)), Is.EqualTo("th-the"));
            Assert.That(SpeechStutter.Apply("quick", Rolls(0.5f, 0.5f, 0.5f, 0.5f)), Is.EqualTo("qu-quick"));
        }

        [Test]
        public void LeadingPunctuation_StaysInFront()
        {
            Assert.That(SpeechStutter.Apply("\"help", Rolls(0.5f, 0.5f, 0.5f, 0.5f)), Is.EqualTo("\"h-help"));
        }

        [Test]
        public void Numbers_DontStutter()
        {
            Assert.That(SpeechStutter.Apply("42", Always(0f)), Is.EqualTo("42"));
        }

        [Test]
        public void EmptySpeech_ComesBackAsIs()
        {
            Assert.That(SpeechStutter.Apply(string.Empty, Always(0f)), Is.Empty);
            Assert.That(SpeechStutter.Apply(null, Always(0f)), Is.Null);
        }

        private static Func<float> Always(float value) => () => value;

        /// <summary>Hands out <paramref name="values"/> in order, then 0.99 (no stutter) for anything after.</summary>
        private static Func<float> Rolls(params float[] values)
        {
            int next = 0;
            return () => next < values.Length ? values[next++] : 0.99f;
        }
    }
}
