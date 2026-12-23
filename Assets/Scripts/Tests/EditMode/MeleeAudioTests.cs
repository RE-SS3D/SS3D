using NUnit.Framework;
using SS3D.Systems.Combat;

namespace EditorTests
{
    /// <summary><see cref="MeleeAudio"/>: each melee weapon hits with its own /tg/ sound.</summary>
    public class MeleeAudioTests
    {
        [Test]
        public void EachMeleeWeapon_HitsWithItsOwnSound()
        {
            Assert.AreSame(MeleeAudio.Punch, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Fists));
            Assert.AreSame(MeleeAudio.BluntHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Crowbar));
            Assert.AreSame(MeleeAudio.BluntHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Improvised));
            Assert.AreSame(MeleeAudio.BladeHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Hatchet));
            Assert.AreSame(MeleeAudio.BladeHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.KitchenKnife));
            Assert.AreSame(MeleeAudio.StunHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.StunBaton));
            Assert.AreSame(MeleeAudio.BurnHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.LitWelder));
        }
    }
}
