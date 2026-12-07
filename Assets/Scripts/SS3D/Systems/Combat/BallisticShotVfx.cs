using SS3D.Systems.Combat.Interactions;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>What a client shows at the gun for one ballistic shot: the muzzle flash and the ejected casing.</summary>
    public static class BallisticShotVfx
    {
        /// <summary>
        /// <paramref name="weapon"/> is null when this peer cannot find the gun: the flash then plays at the server's muzzle pose
        /// and no casing comes out.
        /// </summary>
        public static void Play(RangedWeaponItemExtension weapon, Vector3 fallbackPosition, Vector3 fallbackForward)
        {
            if (weapon != null)
            {
                if (weapon.TryGetComponent(out CasingEjector casings))
                {
                    casings.Eject();
                }

                Transform muzzle = weapon.Muzzle;
                if (muzzle != null)
                {
                    MuzzleFlashVfx.Play(muzzle);
                    return;
                }

                weapon.GetMuzzleWorldPose(out fallbackPosition, out fallbackForward);
            }

            MuzzleFlashVfx.Play(fallbackPosition, fallbackForward);
        }
    }
}
