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
    public sealed class ViewerGuns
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

        // How long the shot report watches each muzzle after a lone shot.
        private const float ShotReportSeconds = 0.4f;

        // How far the viewer's tracer runs: there is nothing to hit.
        private const float TracerMetres = 12f;

        private static readonly int ReloadRifleState = Animator.StringToHash(ActionPlayer.ReloadActionName);

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerGuns(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private int _shotSequence;
        private float _nextShotTime = float.NegativeInfinity;
        private float _reloadUntil = float.NegativeInfinity;
        private float _twinShotTime = float.NegativeInfinity;
        private float _twinReloadStart = float.NegativeInfinity;
        private readonly float[] _twinReloadMarks = new float[ReloadMarks.Length];
        private Transform _twinHandLeft;
        private ShotWatch _shotProcedural;
        private ShotWatch _shotTwin;
        private string _shotReport;

        /// <summary>The shots fired so far, which kick the procedural body's recoil.</summary>
        internal int ShotSequence => _shotSequence;

        /// <summary>A gun is held in the Rifle or Pistol stance, and nothing else holds the hands.</summary>
        public bool CanFire => (_viewer.Stance == ViewerStance.Rifle || _viewer.Stance == ViewerStance.Pistol) && _viewer.Loadout.Weapon != null
            && _viewer.ProceduralAnimator != null && !Reloading && !_viewer.ActionCapture.IsCapturing && !_viewer.Interactions.FullBodyInteractionPlaying
            && !_viewer.Throws.InProgress && !_viewer.Hits.Staggered;

        /// <summary>The rifle reload can start: a rifle held in two hands in the Rifle stance (the pistol and a gun held from the hip have no reload clip), not already reloading.</summary>
        public bool CanReload => _viewer.Stance == ViewerStance.Rifle && !_viewer.OneHandedAim && _viewer.Loadout.Weapon != null && _viewer.ProceduralAnimator != null && !Reloading
            && !_viewer.ActionCapture.IsCapturing && !_viewer.Interactions.FullBodyInteractionPlaying && !_viewer.Throws.InProgress && !_viewer.Hits.Staggered;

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
            EjectCasing();
            ShowTracer();
            ShowFlash();
            bool lone = !_shotProcedural.Watching && !_shotTwin.Watching;
            _shotSequence++;
            if (lone)
            {
                _shotProcedural = ShotWatch.Start(_viewer.Loadout.ProceduralMuzzle);
                _shotTwin = ShotWatch.Start(_viewer.Loadout.TwinMuzzle);
            }
            else
            {
                // Shots close together pile up: the report is about a lone shot.
                _shotProcedural = default;
                _shotTwin = default;
            }

            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf)
            {
                return;
            }

            if (_viewer.Stance == ViewerStance.Pistol)
            {
                // The pistol has no fire clip: the game's IK kick stands in.
                _twinShotTime = Time.time;
                return;
            }

            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.FireRifle);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.FireRifle);
        }

        /// <summary>Reloads the rifle on both bodies.</summary>
        public void Reload()
        {
            if (!CanReload)
            {
                return;
            }

            _viewer.Throws.DropUnreleasedThrow();
            _reloadUntil = Time.time + RifleReloadClipTiming.ReadySeconds;
            _viewer.Actions.Begin(ProceduralAction.Reload, 0, 0f);
            DropMagazine();
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf)
            {
                return;
            }

            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.Reload);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.Reload);
            // The Animator advances a whole frame on the frame its trigger is consumed.
            _twinReloadStart = Time.time - Time.deltaTime;
            for (int i = 0; i < _twinReloadMarks.Length; i++)
            {
                _twinReloadMarks[i] = float.NegativeInfinity;
            }
        }

        /// <summary>When the twin's reload passed mark <paramref name="index"/> of <see cref="ReloadMarks"/>, after it started.</summary>
        internal bool TryGetTwinReloadMark(int index, out float sinceStart)
        {
            sinceStart = _twinReloadMarks[index] - _twinReloadStart;
            return !float.IsNegativeInfinity(_twinReloadMarks[index]);
        }

        /// <summary>The procedural body's rifle drops its magazine as in the game.</summary>
        private void DropMagazine()
        {
            GameObject weapon = _viewer.Loadout.Weapon;
            Transform gun = _viewer.Loadout.ProceduralItemRoot;
            if (weapon == null || gun == null || !weapon.TryGetComponent(out RangedWeaponItemExtension ranged))
            {
                return;
            }

            Transform magazine = ViewerHeldItem.FindInCopy(weapon, ranged.Magazine, gun);
            if (magazine == null)
            {
                return;
            }

            if (!gun.TryGetComponent(out MagazineDrop drop))
            {
                drop = gun.gameObject.AddComponent<MagazineDrop>();
            }

            drop.Schedule(magazine);
        }

        /// <summary>The procedural body's gun throws its casing as in the game, so a gun's throw can be tuned here.</summary>
        private void EjectCasing()
        {
            GameObject weapon = _viewer.Loadout.Weapon;
            if (weapon != null && weapon.TryGetComponent(out CasingEjector casings))
            {
                Transform gun = _viewer.Loadout.ProceduralItemRoot;
                casings.Eject(gun, ViewerHeldItem.FindInCopy(weapon, casings.Port, gun));
            }
        }

        /// <summary>The procedural body's gun draws its tracer down the barrel, so a gun's tracer can be tuned here.</summary>
        private void ShowTracer()
        {
            GameObject weapon = _viewer.Loadout.Weapon;
            Transform muzzle = _viewer.Loadout.ProceduralMuzzle;
            if (weapon != null && muzzle != null && weapon.TryGetComponent(out ShotTracer tracer))
            {
                tracer.Show(muzzle.position, muzzle.position + (muzzle.forward * TracerMetres));
            }
        }

        private void ShowFlash()
        {
            GameObject weapon = _viewer.Loadout.Weapon;
            if (weapon != null)
            {
                MuzzleFlashVfx.Play(_viewer.Loadout.ProceduralMuzzle, weapon.GetComponent<ShotEffects>());
            }
        }

        private float FireCooldown()
        {
            GameObject weapon = _viewer.Loadout.Weapon;
            return weapon != null && weapon.TryGetComponent(out RangedWeaponItemExtension gun)
                ? Mathf.Max(0.01f, gun.Profile.FireCooldownSeconds)
                : 0.12f;
        }

        /// <summary>Before the bodies are driven: holding X keeps firing at the gun's rate.</summary>
        internal void Tick()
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
        internal void Track()
        {
            KickTwinPistol();
            float twinReload = -1f;
            if (_viewer.Twin.TryGetStateTime(ViewerTwin.UpperBodyLayer, ReloadRifleState, 1f, out float twinNormalized))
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

            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            _viewer.Loadout.ProceduralMagazine.Pose(rig != null ? rig.ArmLeft.End : null, _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.ReloadNormalizedTime : -1f);
            if (_twinHandLeft == null && _viewer.Twin.Body != null)
            {
                _twinHandLeft = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.HandLeft);
            }

            _viewer.Loadout.TwinMagazine.Pose(_twinHandLeft, twinReload);

            if (_shotProcedural.Watching || _shotTwin.Watching)
            {
                _shotProcedural.Track(_viewer.Loadout.ProceduralMuzzle);
                _shotTwin.Track(_viewer.Loadout.TwinMuzzle);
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
            if (kick <= 0f || _viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf || _viewer.Stance != ViewerStance.Pistol)
            {
                return;
            }

            Vector3 forward = _viewer.Twin.Body.transform.forward;
            forward.y = 0f;
            Vector3 right = Vector3.Cross(Vector3.up, forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward);
            Quaternion pitchUp = Quaternion.AngleAxis(-kick, right.normalized);
            KickTwinBone(_viewer.Loadout.WeaponInLeftHand ? HumanoidBoneNames.ForearmLeft : HumanoidBoneNames.ForearmRight, pitchUp);
            if (!_viewer.Loadout.OffHandBusy)
            {
                KickTwinBone(_viewer.Loadout.WeaponInLeftHand ? HumanoidBoneNames.ForearmRight : HumanoidBoneNames.ForearmLeft, pitchUp);
            }
        }

        private void KickTwinBone(string boneName, Quaternion rotation)
        {
            Transform bone = ViewerScene.FindDeep(_viewer.Twin.Body.transform, boneName);
            if (bone != null)
            {
                bone.rotation = rotation * bone.rotation;
            }
        }

        internal void ResetTwin()
        {
            _twinShotTime = float.NegativeInfinity;
            _twinReloadStart = float.NegativeInfinity;
            _reloadUntil = float.NegativeInfinity;
            for (int i = 0; i < _twinReloadMarks.Length; i++)
            {
                _twinReloadMarks[i] = float.NegativeInfinity;
            }
        }

        internal void DrawSection()
        {
            GUI.enabled = CanFire && !_viewer.TimingCheck.IsRunning;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fire (X)"))
            {
                Fire();
            }

            GUI.enabled = CanReload && !_viewer.TimingCheck.IsRunning;
            if (GUILayout.Button(Reloading ? "Reloading..." : "Reload (Z)"))
            {
                Reload();
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;
            if (_viewer.Stance != ViewerStance.Rifle && _viewer.Stance != ViewerStance.Pistol)
            {
                GUILayout.Label("Shots fire in the Rifle and Pistol stances; the reload plays with the rifle.", ViewerGui.SmallLabel());
            }
            else if (_viewer.Stance == ViewerStance.Pistol)
            {
                GUILayout.Label("The pistol has no reload clip (the game refills it on a timer).", ViewerGui.SmallLabel());
            }

            if (_viewer.ProceduralAnimator != null && Mathf.Abs(_viewer.ProceduralAnimator.ShotKick) > 0.001f)
            {
                GUILayout.Label($"Shot kick {_viewer.ProceduralAnimator.ShotKick:F2} of a lone shot's peak", ViewerGui.SmallLabel());
            }

            if (!string.IsNullOrEmpty(_shotReport))
            {
                GUILayout.Label(_shotReport, ViewerGui.SmallLabel());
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
