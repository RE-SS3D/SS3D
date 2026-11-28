using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Guns part of the Actions section: shots and the rifle reload on both bodies. A shot kicks the procedural body's recoil
    /// spring (<see cref="ProceduralCombatState.ShotSequence"/>) and plays the twin's as the game does: the rifle's fire clip on its
    /// Upper Body (<c>AnimationOrchestrator</c>), or for a pistol the forearm kick (a copy of <c>HumanoidIkController.ApplyShotKick</c>,
    /// which the viewer strips). Holding X fires at the gun's cooldown, as holding the game's fire button does. The reload plays
    /// on both bodies, and each body's magazine moves into its left hand between the grab and the insert, as
    /// <see cref="ReloadMagazineHandoff"/> poses it in the game. The report gives each muzzle's climb after a lone shot.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        /// <summary>The reload's timing marks (<see cref="RifleReloadClipTiming"/>), captured as keys and checked by the timing check.</summary>
        public static readonly (string Name, float Seconds)[] ReloadMarks =
        {
            ("GrabStart", RifleReloadClipTiming.GrabStartSeconds),
            ("GrabEnd", RifleReloadClipTiming.GrabEndSeconds),
            ("InsertStart", RifleReloadClipTiming.InsertStartSeconds),
            ("MagazineIn", RifleReloadClipTiming.MagazineInSeconds),
            ("BoltRelease", RifleReloadClipTiming.BoltReleaseSeconds),
            ("Ready", RifleReloadClipTiming.ReadySeconds),
        };

        // The controller's reload transitions (HumanoidLocomotionBlendSetup.WireRangedReloadOneshot).
        private const float ReloadBlendInSeconds = 0.1f;
        private const float ReloadBlendOutSeconds = 0.15f;
        // How long the shot report watches each muzzle after a lone shot.
        private const float ShotReportSeconds = 0.4f;

        private static readonly int ReloadRifleState = Animator.StringToHash(ProceduralHumanoidAnimator.ReloadActionName);

        private int _shotSequence;
        private float _nextShotTime = float.NegativeInfinity;
        private float _reloadUntil = float.NegativeInfinity;
        private float _twinShotTime = float.NegativeInfinity;
        private float _twinReloadStart = float.NegativeInfinity;
        private readonly float[] _twinReloadMarks = new float[ReloadMarks.Length];
        private Transform _twinMuzzle;
        private Transform _twinHandLeft;
        private HeldMagazine _proceduralMagazine;
        private HeldMagazine _twinMagazine;
        private ShotWatch _shotProcedural;
        private ShotWatch _shotTwin;
        private string _shotReport;

        /// <summary>A gun is held in the Rifle or Pistol stance, and nothing else holds the hands.</summary>
        public bool CanFire => (_stance == ViewerStance.Rifle || _stance == ViewerStance.Pistol) && Weapon != null
            && _proceduralAnimator != null && !Reloading && !CapturingActions && !FullBodyInteractionPlaying
            && float.IsNegativeInfinity(_throwRestoreAt) && !Staggered;

        /// <summary>The rifle reload can start: a rifle held in the Rifle stance (the pistol has no reload clip), not already reloading.</summary>
        public bool CanReload => _stance == ViewerStance.Rifle && Weapon != null && _proceduralAnimator != null && !Reloading
            && !CapturingActions && !FullBodyInteractionPlaying && float.IsNegativeInfinity(_throwRestoreAt) && !Staggered;

        /// <summary>A reload is under way: the gun cannot fire until the hands are back on it (the game's ready time).</summary>
        public bool Reloading => Time.time < _reloadUntil;

        /// <summary>The last lone shot's muzzle climb on each body (degrees up, and when it peaked), or null before one.</summary>
        public string ShotReport => _shotReport;

        /// <summary>Fires one shot on both bodies.</summary>
        public void Fire()
        {
            if (!CanFire)
            {
                return;
            }

            _nextShotTime = Time.time + FireCooldown();
            bool lone = !_shotProcedural.Watching && !_shotTwin.Watching;
            _shotSequence++;
            if (lone)
            {
                _shotProcedural = ShotWatch.Start(_proceduralMuzzle);
                _shotTwin = ShotWatch.Start(_twinMuzzle);
            }
            else
            {
                // Shots close together pile up: the report is about a lone shot.
                _shotProcedural = default;
                _shotTwin = default;
            }

            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            if (_stance == ViewerStance.Pistol)
            {
                // The pistol has no fire clip: the game's IK kick stands in.
                _twinShotTime = Time.time;
                return;
            }

            _twinAnimator.ResetTrigger(Animations.Humanoid.FireRifle);
            _twinAnimator.SetTrigger(Animations.Humanoid.FireRifle);
        }

        /// <summary>Reloads the rifle on both bodies.</summary>
        public void Reload()
        {
            if (!CanReload)
            {
                return;
            }

            DropUnreleasedThrow();
            _reloadUntil = Time.time + RifleReloadClipTiming.ReadySeconds;
            _actionKind = ProceduralAction.Reload;
            _actionVariant = 0;
            _actionWindup = 0f;
            _actionSequence++;
            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            _twinAnimator.ResetTrigger(Animations.Humanoid.Reload);
            _twinAnimator.SetTrigger(Animations.Humanoid.Reload);
            // The Animator advances a whole frame on the frame its trigger is consumed.
            _twinReloadStart = Time.time - Time.deltaTime;
            for (int i = 0; i < _twinReloadMarks.Length; i++)
            {
                _twinReloadMarks[i] = float.NegativeInfinity;
            }
        }

        /// <summary>When the twin's reload passed mark <paramref name="index"/> of <see cref="ReloadMarks"/>, after it started.</summary>
        private bool TryGetTwinReloadMark(int index, out float sinceStart)
        {
            sinceStart = _twinReloadMarks[index] - _twinReloadStart;
            return !float.IsNegativeInfinity(_twinReloadMarks[index]);
        }

        private float FireCooldown()
        {
            GameObject weapon = Weapon;
            return weapon != null && weapon.TryGetComponent(out RangedWeaponItemExtension gun)
                ? Mathf.Max(0.01f, gun.Profile.FireCooldownSeconds)
                : 0.12f;
        }

        /// <summary>Before the bodies are driven: holding X keeps firing at the gun's rate.</summary>
        private void TickGuns()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.xKey.isPressed && !keyboard.xKey.wasPressedThisFrame && Time.time >= _nextShotTime)
            {
                Fire();
            }
        }

        /// <summary>
        /// After both bodies are posed: kicks the twin's pistol forearms, moves each magazine to its body's left hand during the
        /// reload, notes when the twin's reload passes its marks, and watches the muzzles for the shot report.
        /// </summary>
        private void TrackGuns()
        {
            KickTwinPistol();
            float twinReload = -1f;
            if (TryGetTwinStateTime(UpperBodyLayer, ReloadRifleState, 1f, out float twinNormalized))
            {
                twinReload = twinNormalized;
                float seconds = twinNormalized * RifleReloadClipTiming.ClipSeconds;
                for (int i = 0; i < ReloadMarks.Length; i++)
                {
                    if (float.IsNegativeInfinity(_twinReloadMarks[i]) && !float.IsNegativeInfinity(_twinReloadStart) && seconds >= ReloadMarks[i].Seconds)
                    {
                        _twinReloadMarks[i] = Time.time;
                    }
                }
            }

            ProceduralRig rig = _proceduralAnimator != null ? _proceduralAnimator.Rig : null;
            _proceduralMagazine.Pose(rig != null ? rig.ArmLeft.End : null, _proceduralAnimator != null ? _proceduralAnimator.ReloadNormalizedTime : -1f);
            if (_twinHandLeft == null && _twin != null)
            {
                _twinHandLeft = FindDeep(_twin.transform, HumanoidBoneNames.HandLeft);
            }

            _twinMagazine.Pose(_twinHandLeft, twinReload);

            if (_shotProcedural.Watching || _shotTwin.Watching)
            {
                _shotProcedural.Track(_proceduralMuzzle);
                _shotTwin.Track(_twinMuzzle);
                if (!_shotProcedural.Watching && !_shotTwin.Watching)
                {
                    _shotReport = $"Muzzle climb after a lone shot: procedural {_shotProcedural.Describe()}, twin {_shotTwin.Describe()}";
                }
            }
        }

        /// <summary>As <c>HumanoidIkController.ApplyShotKick</c> on the twin: with a pistol the gun forearm (and the cupping one) pitch up.</summary>
        private void KickTwinPistol()
        {
            float kick = PistolStanceAnimation.EvaluateShotKick(Time.time - _twinShotTime);
            if (kick <= 0f || _twinAnimator == null || !_twin.activeSelf || _stance != ViewerStance.Pistol)
            {
                return;
            }

            Vector3 forward = _twin.transform.forward;
            forward.y = 0f;
            Vector3 right = Vector3.Cross(Vector3.up, forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward);
            Quaternion pitchUp = Quaternion.AngleAxis(-kick, right.normalized);
            KickTwinBone(_weaponInLeftHand ? HumanoidBoneNames.ForearmLeft : HumanoidBoneNames.ForearmRight, pitchUp);
            if (!_offHandBusy)
            {
                KickTwinBone(_weaponInLeftHand ? HumanoidBoneNames.ForearmRight : HumanoidBoneNames.ForearmLeft, pitchUp);
            }
        }

        private void KickTwinBone(string boneName, Quaternion rotation)
        {
            Transform bone = FindDeep(_twin.transform, boneName);
            if (bone != null)
            {
                bone.rotation = rotation * bone.rotation;
            }
        }

        private void ResetTwinGuns()
        {
            _twinShotTime = float.NegativeInfinity;
            _twinReloadStart = float.NegativeInfinity;
            _reloadUntil = float.NegativeInfinity;
            for (int i = 0; i < _twinReloadMarks.Length; i++)
            {
                _twinReloadMarks[i] = float.NegativeInfinity;
            }
        }

        private void DrawGuns()
        {
            GUI.enabled = CanFire && !CheckingTiming;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fire (X)"))
            {
                Fire();
            }

            GUI.enabled = CanReload && !CheckingTiming;
            if (GUILayout.Button(Reloading ? "Reloading..." : "Reload (Z)"))
            {
                Reload();
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;
            if (_stance != ViewerStance.Rifle && _stance != ViewerStance.Pistol)
            {
                GUILayout.Label("Shots fire in the Rifle and Pistol stances; the reload plays with the rifle.", SmallLabel());
            }
            else if (_stance == ViewerStance.Pistol)
            {
                GUILayout.Label("The pistol has no reload clip (the game refills it on a timer).", SmallLabel());
            }

            if (_proceduralAnimator != null && Mathf.Abs(_proceduralAnimator.ShotKick) > 0.001f)
            {
                GUILayout.Label($"Shot kick {_proceduralAnimator.ShotKick:F2} of a lone shot's peak", SmallLabel());
            }

            if (!string.IsNullOrEmpty(_shotReport))
            {
                GUILayout.Label(_shotReport, SmallLabel());
            }
        }

        /// <summary>A held gun's magazine copy, resting on the gun and carried by a hand during the reload, as <see cref="ReloadMagazineHandoff"/> does.</summary>
        private readonly struct HeldMagazine
        {
            private readonly Transform _magazine;
            private readonly Vector3 _restPosition;
            private readonly Quaternion _restRotation;
            private readonly Vector3 _handPosition;
            private readonly Quaternion _handRotation;

            public HeldMagazine(GameObject prefab, Transform itemRoot)
            {
                RangedWeaponItemExtension gun = prefab != null ? prefab.GetComponent<RangedWeaponItemExtension>() : null;
                _magazine = gun != null ? ViewerHeldItem.FindInCopy(prefab, gun.Magazine, itemRoot) : null;
                _restPosition = _magazine != null ? _magazine.localPosition : Vector3.zero;
                _restRotation = _magazine != null ? _magazine.localRotation : Quaternion.identity;
                _handPosition = gun != null ? gun.MagazineHandPosition : Vector3.zero;
                _handRotation = gun != null ? gun.MagazineHandRotation : Quaternion.identity;
            }

            /// <summary>Back on the gun, then toward the hand by the reload's hand weight (negative time: not reloading).</summary>
            public void Pose(Transform leftHand, float reloadNormalizedTime)
            {
                if (_magazine == null)
                {
                    return;
                }

                _magazine.SetLocalPositionAndRotation(_restPosition, _restRotation);
                float weight = leftHand != null && reloadNormalizedTime >= 0f ? ReloadMagazineHandoff.HandWeight(reloadNormalizedTime) : 0f;
                if (weight <= 0f)
                {
                    return;
                }

                _magazine.SetPositionAndRotation(
                    Vector3.Lerp(_magazine.position, leftHand.TransformPoint(_handPosition), weight),
                    Quaternion.Slerp(_magazine.rotation, leftHand.rotation * _handRotation, weight));
            }
        }

        /// <summary>One muzzle's climb after a lone shot: the largest pitch up from where it pointed before the shot, and when.</summary>
        private struct ShotWatch
        {
            private float _start;
            private float _baseElevation;
            private float _peak;
            private float _peakTime;

            public bool Watching { get; private set; }

            public static ShotWatch Start(Transform muzzle)
            {
                return muzzle == null ? default : new ShotWatch
                {
                    Watching = true,
                    _start = Time.time,
                    _baseElevation = Elevation(muzzle.forward),
                    _peak = 0f,
                };
            }

            public void Track(Transform muzzle)
            {
                if (!Watching)
                {
                    return;
                }

                if (muzzle == null || Time.time - _start > ShotReportSeconds)
                {
                    Watching = false;
                    return;
                }

                float climb = Elevation(muzzle.forward) - _baseElevation;
                if (Mathf.Abs(climb) > Mathf.Abs(_peak))
                {
                    _peak = climb;
                    _peakTime = Time.time - _start;
                }
            }

            public string Describe()
            {
                return $"{_peak:+0.0;-0.0;0.0}° at {_peakTime * 1000f:F0} ms";
            }

            private static float Elevation(Vector3 direction)
            {
                return Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
        }
    }
}
