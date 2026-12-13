using SS3D.Systems.Combat.Interactions;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What a client shows for one ballistic shot: the muzzle flash, the ejected casing, the tracer and, for the shooter, the
    /// camera's kick.
    /// </summary>
    public static class BallisticShotVfx
    {
        /// <summary>
        /// <paramref name="weapon"/> is null when this peer cannot find the gun: the flash then plays at the server's muzzle pose
        /// and there is no casing, tracer or kick. <paramref name="endpoint"/> is where the round went, from the server's hitscan.
        /// <paramref name="ownShot"/>: this client's player fired it.
        /// </summary>
        public static void Play(RangedWeaponItemExtension weapon, Vector3 fallbackPosition, Vector3 fallbackForward, Vector3 endpoint,
            bool ownShot)
        {
            if (weapon != null)
            {
                if (weapon.TryGetComponent(out CasingEjector casings))
                {
                    casings.Eject();
                }

                if (weapon.TryGetComponent(out ShotTracer tracer))
                {
                    weapon.GetMuzzleWorldPose(out Vector3 barrelEnd, out _);
                    tracer.Show(barrelEnd, endpoint);
                }

                if (weapon.TryGetComponent(out ShotEffects effects) && ownShot)
                {
                    effects.KickCamera(endpoint - fallbackPosition);
                }

                Transform muzzle = weapon.Muzzle;
                if (muzzle != null)
                {
                    MuzzleFlashVfx.Play(muzzle, effects);
                    return;
                }

                weapon.GetMuzzleWorldPose(out fallbackPosition, out fallbackForward);
            }

            MuzzleFlashVfx.Play(fallbackPosition, fallbackForward);
        }
    }
}
