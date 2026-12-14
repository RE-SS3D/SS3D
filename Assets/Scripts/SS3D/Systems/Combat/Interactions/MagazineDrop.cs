using SS3D.Rendering.URP;
using SS3D.Systems.Interactions;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// The spent magazine of a reload: a copy of the gun's magazine falls to the floor (<see cref="GunLitter"/>). A pistol's
    /// <see cref="FirearmParts"/> says when its magazine is out of the grip. A rifle's goes when the reload clip has it in the left
    /// hand, and the gun's own magazine is hidden until the hand has the new one; this component does that, added to a rifle the
    /// first time it reloads.
    /// </summary>
    public sealed class MagazineDrop : MonoBehaviour
    {
        /// <summary>A rifle's new magazine shows halfway between the old one leaving the hand and the new one coming up.</summary>
        private const float NewMagazineSeconds = (RifleReloadClipTiming.GrabEndSeconds + RifleReloadClipTiming.InsertStartSeconds) * 0.5f;

        private const float FallSpeed = 0.6f;

        private Transform _magazine;
        private Renderer[] _hidden;
        private float _releaseAt = float.PositiveInfinity;
        private float _backAt = float.PositiveInfinity;

        /// <summary>
        /// Every client watching: <paramref name="weapon"/> started a reload. Only guns with a magazine to lose do anything.
        /// </summary>
        public static void ShowReload(RangedWeaponItemExtension weapon)
        {
            if (!MuzzleFlashVfx.IsSupported || weapon.Magazine == null || weapon.Profile.VisualStyle != RangedVisualStyle.Ballistic)
            {
                return;
            }

            if (weapon.TryGetComponent(out FirearmParts parts))
            {
                parts.PlayReload(weapon.Profile.ReloadSeconds);
                // A rifle's parts only move its slide: its magazine still goes with the left hand, below.
                if (!weapon.MagazineGoesToHand)
                {
                    return;
                }
            }

            if (!weapon.TryGetComponent(out MagazineDrop drop))
            {
                drop = weapon.gameObject.AddComponent<MagazineDrop>();
            }

            drop.Schedule(weapon.Magazine);
        }

        /// <summary>A copy of <paramref name="magazine"/> falls from where it is now.</summary>
        public static void Release(Transform magazine)
        {
            if (magazine == null || !MuzzleFlashVfx.IsSupported)
            {
                return;
            }

            GameObject copy = Instantiate(magazine.gameObject, magazine.position, magazine.rotation);

            // The gun's hover outline shells come along with the copy but not their colour (a property block), so one
            // left in drew the shader's default: a solid green magazine on the floor for whoever had hovered that gun.
            InteractionOutlineView.DestroyShells(copy.transform);
            copy.transform.localScale = magazine.lossyScale;
            foreach (Renderer part in copy.GetComponentsInChildren<Renderer>(true))
            {
                part.enabled = true;
                part.forceRenderingOff = false;
            }

            GunLitter litter = copy.AddComponent<GunLitter>();
            litter.Weigh(0.2f, 0.5f, new Vector2(60f, 220f));
            GunLitter.Launch(litter, Vector3.down * FallSpeed);
        }

        /// <summary>Takes a rifle's <paramref name="magazine"/> (the gun's, or the animation viewer's copy) through one reload.</summary>
        public void Schedule(Transform magazine)
        {
            Show();
            _magazine = magazine;
            _releaseAt = Time.time + RifleReloadClipTiming.GrabEndSeconds;
            _backAt = Time.time + NewMagazineSeconds;
        }

        private void Update()
        {
            if (Time.time >= _releaseAt)
            {
                _releaseAt = float.PositiveInfinity;
                Release(_magazine);
                Hide();
            }

            if (Time.time >= _backAt)
            {
                _backAt = float.PositiveInfinity;
                Show();
            }
        }

        private void OnDisable()
        {
            _releaseAt = float.PositiveInfinity;
            _backAt = float.PositiveInfinity;
            Show();
        }

        private void Hide()
        {
            if (_magazine == null)
            {
                return;
            }

            _hidden = _magazine.GetComponentsInChildren<Renderer>();
            SetShown(false);
        }

        private void Show()
        {
            SetShown(true);
            _hidden = null;
        }

        private void SetShown(bool shown)
        {
            if (_hidden != null)
            {
                SetPartsShown(_hidden, shown);
            }
        }

        /// <summary>
        /// Hides or shows a magazine's <paramref name="parts"/> through <see cref="RendererHiding"/>, as
        /// <see cref="FirearmParts"/> does a pistol's, not Renderer.enabled: storing the gun and the field of view hide the same
        /// renderers, and showing the magazine again must not undo their hide.
        /// </summary>
        public static void SetPartsShown(Renderer[] parts, bool shown)
        {
            foreach (Renderer part in parts)
            {
                RendererHiding.Set(part, RendererHiding.Reason.PartAway, !shown);
            }
        }
    }
}
