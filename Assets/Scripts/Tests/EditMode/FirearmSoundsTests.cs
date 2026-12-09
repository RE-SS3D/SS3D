using System;
using NUnit.Framework;
using SS3D.Systems.Combat;

namespace EditorTests
{
    /// <summary>
    /// <see cref="FirearmSounds.MagazineOutFor"/>: every ballistic gun ejects with /tg/'s empty-magazine clips when no
    /// rounds are left and its full-magazine clip otherwise, as /tg/'s <c>eject_empty_sound</c> / <c>eject_sound</c>.
    /// </summary>
    public class FirearmSoundsTests
    {
        private const int Draws = 64;

        [Test]
        public void MagazineOut_PicksTheEjectByRoundsLeft()
        {
            foreach (FirearmSoundSet set in Enum.GetValues(typeof(FirearmSoundSet)))
            {
                FirearmSounds sounds = CombatAudioTrackIds.SoundsFor(set);
                for (int i = 0; i < Draws; i++)
                {
                    CollectionAssert.Contains(CombatAudioTrackIds.MagazineOutEmpty, sounds.MagazineOutFor(0), $"{set}, empty");
                    CollectionAssert.Contains(CombatAudioTrackIds.MagazineOutFull, sounds.MagazineOutFor(1), $"{set}, one left");
                    CollectionAssert.Contains(CombatAudioTrackIds.MagazineOutFull, sounds.MagazineOutFor(30), $"{set}, full");
                }
            }
        }
    }
}
