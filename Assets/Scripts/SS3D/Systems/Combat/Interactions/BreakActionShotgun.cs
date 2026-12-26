using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Rendering.URP;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// The debug double-barrel shotgun's action (design combat.md §3): two barrels with a shell each, loaded by hand
    /// (<see cref="BreakActionChambers"/>). The trigger fires one loaded barrel, then the other; open or empty it clicks dry.
    /// Breaking it open throws the spent shells out as items and keeps the live ones; a live <see cref="ShotgunShell"/> goes into
    /// an empty barrel while it is open; it fires again once shut. The server owns the state and syncs it as one byte, so every
    /// peer swings the barrels and shows the shells in them. The verbs are <see cref="BreakActionInteraction"/>s: Use on the held
    /// gun breaks it open, loads the shell held in the other hand, then shuts it.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class BreakActionShotgun : NetworkBehaviour, IManualFeed, IInteractionTarget, IExamineContentProvider
    {
        [Header("Parts")]
        [Tooltip("The barrels, pivoting at the hinge: they turn about their own X axis to break the gun open.")]
        [SerializeField] private Transform _barrels;
        [Tooltip("The shell drawn in each barrel's chamber while that barrel holds one, first barrel first. Children of the barrels; "
            + "their own mesh is the live shell.")]
        [SerializeField] private Transform[] _chamberShells = new Transform[BreakActionChambers.Barrels];
        [Tooltip("The fired shell drawn in each chamber instead of the live one, first barrel first. Each a child of its chamber shell.")]
        [SerializeField] private Renderer[] _chamberSpentShells = new Renderer[BreakActionChambers.Barrels];

        [Header("Break open")]
        [Tooltip("How far the barrels drop when the gun is broken open, in degrees.")]
        [Range(10f, 80f)] [SerializeField] private float _openDegrees = 40f;
        [Tooltip("How long the barrels take to swing open or shut, in seconds.")]
        [Range(0.02f, 0.4f)] [SerializeField] private float _swingSeconds = 0.08f;

        [Header("Spent shells")]
        [Tooltip("The item a spent shell becomes when breaking the gun open throws it out.")]
        [SerializeField] private ObjectAssetReference _spentShell;
        [Tooltip("How fast a spent shell leaves the breech, in m/s (slowest, fastest).")]
        [SerializeField] private Vector2 _ejectSpeed = new(1.5f, 2.5f);
        [Tooltip("How fast a spent shell spins as it leaves, in turns per second.")]
        [Range(0f, 10f)] [SerializeField] private float _ejectSpin = 3f;

        private readonly SyncVar<byte> _state = new(BreakActionChambers.Loaded.Packed);

        private Item _item;
        private Quaternion _barrelsShut = Quaternion.identity;
        /// <summary>How far open the barrels are drawn, 0 shut to 1 open.</summary>
        private float _swing;
        private byte _shownState;
        private bool _shown;

        /// <summary>The action as this peer last heard it from the server.</summary>
        public BreakActionChambers Chambers => new(_state.Value);

        public int ReadyRounds => Chambers.ReadyRounds;

        /// <summary>The gun's own item (set in Awake).</summary>
        public Item GunItem => _item;

        private void Awake()
        {
            _item = GetComponent<Item>();
            if (_barrels != null)
            {
                _barrelsShut = _barrels.localRotation;
            }
        }

        private void Update()
        {
            BreakActionChambers chambers = Chambers;
            float target = chambers.IsOpen ? 1f : 0f;
            if (_shown && _shownState == chambers.Packed && Mathf.Approximately(_swing, target))
            {
                return;
            }

            _swing = Mathf.MoveTowards(_swing, target, Time.deltaTime / Mathf.Max(0.01f, _swingSeconds));
            if (_barrels != null)
            {
                // Eased out: quick off the mark, settling into the stop with no bounce.
                float eased = 1f - ((1f - _swing) * (1f - _swing));
                _barrels.localRotation = _barrelsShut * Quaternion.Euler(_openDegrees * eased, 0f, 0f);
            }

            for (int barrel = 0; barrel < BreakActionChambers.Barrels && barrel < _chamberShells.Length; barrel++)
            {
                if (_chamberShells[barrel] != null)
                {
                    ShowChamberShell(barrel, chambers[barrel]);
                }
            }

            _shownState = chambers.Packed;
            _shown = true;
        }

        public bool ServerTryFireRound()
        {
            if (!IsServerInitialized || !Chambers.TryFire(out BreakActionChambers next, out _))
            {
                return false;
            }

            _state.Value = next.Packed;
            return true;
        }

        /// <summary>Server: breaks it open, throwing out the spent shells. Already open does nothing.</summary>
        public void ServerBreakOpen()
        {
            BreakActionChambers before = Chambers;
            BreakActionChambers next = before.Open(out int ejected);
            if (!IsServerInitialized || next.Equals(before))
            {
                return;
            }

            _state.Value = next.Packed;
            for (int barrel = 0; barrel < BreakActionChambers.Barrels; barrel++)
            {
                if ((ejected & (1 << barrel)) != 0)
                {
                    ServerThrowOutSpentShell(barrel);
                }
            }

            // /tg/'s unload_ammo plays its eject_sound, magazine_remove_full, as the shells come out.
            PlaySound(CombatAudioTrackIds.MagazineOutFull[0], 0.9f);
        }

        /// <summary>Server: shuts it. Already shut does nothing.</summary>
        public void ServerClose()
        {
            BreakActionChambers before = Chambers;
            if (!IsServerInitialized || !before.IsOpen)
            {
                return;
            }

            _state.Value = before.Close().Packed;
            PlaySound(CombatAudioTrackIds.ShotgunClose, 0.9f);
        }

        /// <summary>Server: puts a live <paramref name="shell"/> into the first empty barrel, using the shell item up.</summary>
        public bool ServerTryLoad(Item shell)
        {
            if (!IsServerInitialized || !IsLiveShell(shell) || !Chambers.TryLoad(out BreakActionChambers next, out _))
            {
                return false;
            }

            _state.Value = next.Packed;
            shell.Delete();
            PlaySound(CombatAudioTrackIds.ShotgunInsertShell, 0.9f);
            return true;
        }

        public static bool IsLiveShell(Item item) =>
            item != null && item.TryGetComponent(out ShotgunShell shell) && shell.IsLive;

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new BreakActionInteraction(this, BreakActionVerb.LoadFromOtherHand),
            new BreakActionInteraction(this, BreakActionVerb.Load),
            new BreakActionInteraction(this, BreakActionVerb.Open),
            new BreakActionInteraction(this, BreakActionVerb.Close),
        };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            BreakActionChambers chambers = Chambers;
            int live = chambers.Count(ChamberState.Live);
            sections.Add(new ExamineSection(ExamineText.GetAmount(ExamineWeaponKeys.Shells, ExamineWeaponKeys.ShellsFallback, live <= 0,
                live, chambers.Count(ChamberState.Spent)), ExamineBand.Close));
            if (chambers.IsOpen)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineWeaponKeys.BrokenOpen, ExamineWeaponKeys.BrokenOpenFallback),
                    ExamineBand.Close));
            }
        }

        /// <summary>The live shell's mesh for a live round, the fired shell for a spent one, nothing for an empty chamber.</summary>
        private void ShowChamberShell(int barrel, ChamberState state)
        {
            Transform chamber = _chamberShells[barrel];
            chamber.gameObject.SetActive(state != ChamberState.Empty);
            Renderer spent = barrel < _chamberSpentShells.Length ? _chamberSpentShells[barrel] : null;
            if (spent == null)
            {
                return;
            }

            spent.gameObject.SetActive(state == ChamberState.Spent);
            if (chamber.TryGetComponent(out Renderer live))
            {
                // Through RendererHiding, not enabled: FishNet writes enabled back on a host as the gun comes into view.
                RendererHiding.Set(live, RendererHiding.Reason.PartAway, state != ChamberState.Live);
            }
        }

        /// <summary>
        /// A spent shell item thrown back out of <paramref name="barrel"/>'s chamber along the bore, from where the chamber is once
        /// the barrels have swung open (the server breaks it open before any peer draws the swing).
        /// </summary>
        private void ServerThrowOutSpentShell(int barrel)
        {
            if (_spentShell == null || string.IsNullOrEmpty(_spentShell.Id) || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            Transform chamber = barrel < _chamberShells.Length ? _chamberShells[barrel] : null;
            Vector3 position = chamber != null ? chamber.position : transform.position;
            Quaternion rotation = chamber != null ? chamber.rotation : transform.rotation;
            Vector3 bore = transform.forward;
            if (_barrels != null && chamber != null && chamber.parent == _barrels)
            {
                Transform hinge = _barrels.parent;
                Quaternion open = _barrelsShut * Quaternion.Euler(_openDegrees, 0f, 0f);
                Matrix4x4 openBarrels = hinge.localToWorldMatrix * Matrix4x4.TRS(_barrels.localPosition, open, _barrels.localScale);
                position = openBarrels.MultiplyPoint3x4(chamber.localPosition);
                rotation = hinge.rotation * open * chamber.localRotation;
                bore = hinge.rotation * open * Vector3.forward;
            }

            Item spent = items.SpawnItem(_spentShell.Id, position, rotation, isLogged: false);
            if (spent == null || !spent.TryGetComponent(out Rigidbody body))
            {
                return;
            }

            if (body.isKinematic)
            {
                spent.Unfreeze();
                if (body.isKinematic)
                {
                    return;
                }
            }

            // Out of the back of the chamber and up, a little to either side.
            Vector3 direction = (-bore + (Vector3.up * 0.6f) + (Random.insideUnitSphere * 0.25f)).normalized;
            body.linearVelocity = direction * Random.Range(_ejectSpeed.x, _ejectSpeed.y);
            body.angularVelocity = Random.onUnitSphere * (_ejectSpin * Mathf.PI * 2f);
        }

        private void PlaySound(string clipId, float volume)
        {
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, clipId, transform.position, null, false, volume, Random.Range(0.95f, 1.05f), 2f, 16f);
        }
    }
}
