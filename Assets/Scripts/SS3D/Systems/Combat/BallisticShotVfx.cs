using SS3D.Systems.Combat.Interactions;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>What a client shows for one ballistic shot: the muzzle flash, the ejected casing and the tracer.</summary>
    public static class BallisticShotVfx
    {
        /// <summary>
        /// <paramref name="weapon"/> is null when this peer cannot find the gun: the flash then plays at the server's muzzle pose
        /// and there is no casing or tracer. <paramref name="endpoint"/> is where the round went, from the server's hitscan.
        /// </summary>
        public static void Play(RangedWeaponItemExtension weapon, Vector3 fallbackPosition, Vector3 fallbackForward, Vector3 endpoint)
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
