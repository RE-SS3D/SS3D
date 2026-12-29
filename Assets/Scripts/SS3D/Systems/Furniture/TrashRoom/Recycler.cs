using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using FishNet.Object;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The recycler (/tg/ <c>machinery/recycler</c>, design disposal.md "The trash room"): what a belt brings to its wheel is
    /// ground up, half of its steel, glass, plasma and wood comes out in front as sheets, and the rest is gone. Somebody at the
    /// wheel stops it for ten seconds; with its safety broken by a sequencer it crushes them instead. As on /tg/'s maps a
    /// belt runs through under the wheel (the <see cref="ConveyorBelt"/> beside this), so what isn't ground rides on: people,
    /// crates, and everything while it is switched off.
    /// </summary>
    [RequireComponent(typeof(ConveyorBelt))]
    public sealed class Recycler : InteractionTargetNetworkBehaviour, IEmaggable, IExamineContentProvider
    {
        private const float LookSeconds = 0.1f;
        private const float WheelDegreesPerSecond = 220f;

        /// <summary>One crushed body is left alone this long, so it isn't crushed again each look.</summary>
        private const float CrushAgainSeconds = 2f;

        [SerializeField] private MachinePowerConsumer _power;

        /// <summary>The trigger box in front of the wheel.</summary>
        [SerializeField] private BoxCollider _mouth;
        [SerializeField] private Transform _wheel;

        /// <summary>Where the sheets come out.</summary>
        [SerializeField] private Transform _out;

        /// <summary>Stopped by its safety.</summary>
        private readonly SyncVar<bool> _halted = new();
        private readonly SyncVar<bool> _emagged = new();
        private readonly SyncVar<bool> _off = new();
        private IInteraction[] _interactions;

        private ConveyorBelt _belt;
        private readonly MachineSpot _spot = new();
        private readonly List<Item> _inside = new();
        private MaterialAmounts _stored;
        private float _nextLook;
        private float _restartAt;
        private float _crushAgainAt;

        public bool Emagged => _emagged.Value;

        public bool Halted => _halted.Value;

        public bool IsOff => _off.Value;

        public bool IsRunning => !_off.Value && !_halted.Value && _power.PowerStatus == PowerStatus.Powered;

        protected override void OnAwake()
        {
            base.OnAwake();
            _belt = GetComponent<ConveyorBelt>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineUseVerb("switch", 30, InteractionIconLookup.Power, () => IsOff ? "Switch on" : "Switch off", _ => ServerSwitch(!IsOff)),
            };

        /// <summary>Server: switched off, its belt carries everything through whole.</summary>
        public void ServerSwitch(bool off)
        {
            if (this.RefuseOnClient()) return;
            _off.Value = off;
            ServerSetDraw();
        }

        public bool ServerEmag()
        {
            if (!IsServerInitialized || _emagged.Value)
            {
                return false;
            }

            _emagged.Value = true;
            _halted.Value = false;
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection($"Reclaiming {RecyclerRules.Yield * 100f:0}% of materials."));
            if (_off.Value)
            {
                sections.Add(new ExamineSection("It's switched off."));
            }
            else if (_halted.Value)
            {
                sections.Add(new ExamineSection("Its safety has stopped it."));
            }

            if (_emagged.Value)
            {
                sections.Add(new ExamineSection("Its safety sensors are off."));
            }
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + LookSeconds;
            if (_halted.Value)
            {
                if (Time.time < _restartAt)
                {
                    return;
                }

                _halted.Value = false;
                DisposalEffects.Play(MachineSounds.Ping, transform.position);
            }

            // It takes things in from behind only (/tg/ CanAllowThrough): a line run backwards would bring it its own sheets.
            if (_off.Value || _power.PowerStatus != PowerStatus.Powered || _belt.Run < 0)
            {
                return;
            }

            _spot.Look(_mouth);
            ServerSetDraw();
            _inside.Clear();
            foreach (Item item in _spot.Items)
            {
                Gather(item, _inside);
            }

            if (ServerFeedsOnBody())
            {
                return;
            }

            ServerGrind();
        }

        /// <summary>The wheel and the belt under it are one consumer: it idles when neither works.</summary>
        private void ServerSetDraw() => _power.IsIdle = (_off.Value || _spot.Items.Count == 0) && !_belt.IsWanted;

        private void Update()
        {
            if (_wheel != null && IsSpawned && IsRunning)
            {
                _wheel.Rotate(0f, 0f, WheelDegreesPerSecond * Time.deltaTime, Space.Self);
            }
        }

        /// <summary>Somebody or a living creature in the mouth, or a brain that may be somebody, loose or in a bag. True when it stopped for them.</summary>
        private bool ServerFeedsOnBody()
        {
            bool mind = false;
            foreach (Item item in _inside)
            {
                mind |= item.TryGetComponent(out MayHoldMind _);
            }

            if (!mind && _spot.Bodies.Count == 0 && _spot.Flingables.Count == 0)
            {
                return false;
            }

            if (!_emagged.Value)
            {
                _halted.Value = true;
                _restartAt = Time.time + RecyclerRules.SafetySeconds;
                DisposalEffects.Play(MachineSounds.BuzzSigh, transform.position);
                return true;
            }

            if ((_spot.Bodies.Count > 0 || _spot.Flingables.Count > 0) && Time.time >= _crushAgainAt)
            {
                _crushAgainAt = Time.time + CrushAgainSeconds;
                foreach (Entity body in _spot.Bodies)
                {
                    Crush(body);
                }

                foreach (IFlingTarget creature in _spot.Flingables)
                {
                    if (creature is Component component && component.TryGetComponent(out ICreatureHealth health))
                    {
                        DisposalEffects.Play(MachineSounds.Splat, transform.position);
                        health.ServerApplyHit(new CreatureHit(RecyclerRules.CrushBrute, 0f, 0f, 0f, _mouth.transform.position));
                    }
                }
            }

            return false;
        }

        private void Crush(Entity body)
        {
            DisposalEffects.Play(MachineSounds.Splat, transform.position);
            if (body.GetComponentInChildren<Ragdoll>() is Ragdoll ragdoll && ragdoll != null)
            {
                ragdoll.ServerKnockdownAtLeast(CrushAgainSeconds * 2f, _mouth.transform.position);
            }

            if (body.GetComponentInChildren<HumanHealthController>() is HumanHealthController health && health != null)
            {
                health.ApplyDamage(BodyZone.Chest, RecyclerRules.CrushBrute, 0f);
            }
        }

        private void ServerGrind()
        {
            if (_inside.Count == 0)
            {
                return;
            }

            bool ground = false;
            foreach (Item item in _inside)
            {
                // The nuke's disk goes back to the station instead, out of whatever held it.
                if (StationBound.TryRescue(item))
                {
                    continue;
                }

                if (item.TryGetComponent(out ItemMaterials madeOf))
                {
                    _stored = _stored.Plus(madeOf.Amounts, RecyclerRules.Yield * (item.IsStackable ? item.StackCount : 1));
                }

                ground = true;
            }

            // What an item holds goes with it.
            foreach (Item item in _spot.Items)
            {
                if (item != null && !item.Deleting && !item.TryGetComponent(out StationBound _))
                {
                    ItemLifecycle.ServerDelete(item);
                }
            }

            if (ground)
            {
                DisposalEffects.Play(MachineSounds.Welder, transform.position);
                ServerPutOut();
            }
        }

        /// <summary>The item and everything in it, however deep.</summary>
        private static void Gather(Item item, List<Item> into)
        {
            if (into.Contains(item))
            {
                return;
            }

            into.Add(item);
            foreach (AttachedContainer container in item.GetComponentsInChildren<AttachedContainer>(true))
            {
                foreach (Item stored in container.Items)
                {
                    if (stored != null)
                    {
                        Gather(stored, into);
                    }
                }
            }
        }

        private void ServerPutOut()
        {
            PutOut("SteelSheet", MaterialAmounts.TakeSheets(ref _stored.Steel));
            PutOut("GlassSheet", MaterialAmounts.TakeSheets(ref _stored.Glass));
            PutOut("PlasmaSheet", MaterialAmounts.TakeSheets(ref _stored.Plasma));
            PutOut("WoodPlank", MaterialAmounts.TakeSheets(ref _stored.Wood));
        }

        private void PutOut(string asset, int sheets)
        {
            if (sheets > 0)
            {
                Vector2 off = Random.insideUnitCircle * 0.12f;
                MachineSheets.Drop(asset, sheets, _out.position + new Vector3(off.x, 0f, off.y), Random.value * 360f);
            }
        }
    }
}
