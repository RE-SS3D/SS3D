using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// A cigar or a cigarette (smoking.md, /tg/ <c>cigarettes.dm</c>): lit from a flame, it burns down by itself, faster while
    /// someone pulls on it, and leaves a butt. It is smoked from a hand or from between the lips (the mask slot). What it holds, the
    /// tobacco's nicotine and what it was dipped in, burns with it, and what is pulled on reaches the smoker's blood. The server
    /// holds what has burnt and who pulls; each client shows it through <see cref="SmokableVisuals"/>.
    /// </summary>
    public sealed class Smokable : InteractionTargetNetworkBehaviour, IExamineContentProvider, IInteractionSourceExtension, ISmokeLight, IInventoryUseTarget, IDippable
    {
        /// <summary>/tg/'s <c>dragtime</c>: a smoke between the lips is pulled on by itself this often.</summary>
        private const float SecondsBetweenLipPuffs = 10f;

        /// <summary>How long one puff pulls: until the gesture's hand leaves the lips.</summary>
        private const float PuffSeconds = 0.65f;

        /// <summary>How long each repeat of a held puff pulls: past the next repeat, so the pull has no gaps.</summary>
        private const float HeldPuffSeconds = 1.25f;

        /// <summary>/tg/'s chance that smoke in the face makes someone cough; full lungs can do it to the smoker too.</summary>
        private const float FaceCoughChance = 0.2f;
        private const float OwnCoughChance = 0.3f;

        /// <summary>A breath this strong is a big cloud: it gets a line, reaches a face, and ends in a smoke ring.</summary>
        public const float BigBreath = 0.4f;

        private const string ExtinguishSoundId = "6cd945e409b2710caa76d60393d7aa8a";

        [Header("Burning")]
        [SerializeField, Tooltip("Seconds it burns left alone (/tg/ smoketime: 360 for a cigarette, 660 for a cigar).")]
        private float _aloneSeconds = 360f;
        [SerializeField, Tooltip("Seconds of pulling that smoke it whole.")]
        private float _pullSeconds = 14f;
        [SerializeField, Tooltip("What is left of it.")]
        private ObjectAssetReference _butt;

        [Header("The smoker")]
        [SerializeField, Range(0f, 1f), Tooltip("The share of what burns under a pull that reaches the lungs; the rest is lost to the air.")]
        private float _inhaledShare = 0.5f;
        [SerializeField, Tooltip("% of their function the lungs lose to a whole one, all of it pulled on.")]
        private float _lungWear = 10f;

        [Header("The room")]
        [SerializeField, Min(0f), Tooltip("Moles of smoke a whole one leaves in the air of the room. A tile shows a haze from about 0.06.")]
        private float _smokeMoles = 3f;

        private readonly SyncVar<bool> _isLit = new();
        private readonly SyncVar<bool> _isPulled = new();
        private readonly SyncVar<byte> _burnt = new();

        private readonly SmokeDrag _drag = new();
        private readonly SmokeDose _dose = new();
        private readonly CarriedFlame _ember = new();
        private Item _item;
        private SubstanceContainer _contents;
        private Entity _smoker;
        private float _nextLipPuff;

        /// <summary>A breath went out on this client: whose, how strong (0 to 1), and whether it is a cough.</summary>
        public event Action<NetworkObject, float, bool> BreathShown;

        public bool IsLit => _isLit.Value;

        public bool IsBurning => _isLit.Value;

        /// <summary>Someone pulls on it now: the ember glows.</summary>
        public bool IsPulled => _isPulled.Value;

        /// <summary>The share of it that is gone, 0 to 1.</summary>
        public float Burnt => _burnt.Value / 255f;

        public Item Item => _item != null ? _item : _item = GetComponent<Item>();

        /// <summary>What it holds: nicotine, and what it soaked up.</summary>
        public SubstanceContainer Contents => _contents != null ? _contents : _contents = GetComponent<SubstanceContainer>();

        /// <summary>mL it could still soak up: less as it gets shorter.</summary>
        public float SoakRoomMl => Contents != null ? Mathf.Max(0f, (Contents.CapacityMl * (1f - Burnt)) - Contents.CurrentVolumeMl) : 0f;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            LightOffered(HeldItems.GetHeldItem(interactionEvent)),
            new PuffInteraction(this),
            new SmokeToMouthInteraction(this, HeldItems.GetHeldItem(interactionEvent) == Item),
            new SmokeFromMouthInteraction(this),
            new PutOutSmokeInteraction(this),
        };

        /// <summary>A lit smoke lights the one between a clicked body's lips; an unlit one is dipped in a clicked puddle.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            LightSmokeInteraction.AddFor(Item, targets, interactions);
            var inPuddle = new DipSmokeInteraction(this, null);
            if (inPuddle.CanInteract(context))
            {
                interactions.Add(InteractionEntry.SourceOnly(inPuddle));
            }
        }

        /// <summary>Offered by a clicked vessel, wherever it is: in the other hand's slot no source verb of the smoke is asked for.</summary>
        public IInteraction DipInto(SubstanceContainer vessel) => new DipSmokeInteraction(this, vessel);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_isLit.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSmokingKeys.Lit, ExamineSmokingKeys.LitFallback), ExamineBand.Any));
            }
            else if (_burnt.Value > 0)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSmokingKeys.HalfSmoked, ExamineSmokingKeys.HalfSmokedFallback), ExamineBand.Close));
            }
        }

        /// <summary>Server: lights it, unless there is nothing here to burn in. True when it burns; soaked in something that burns, it goes off.</summary>
        public bool ServerLight(NetworkObject actor)
        {
            if (this.RefuseOnClient() || _isLit.Value) return false;
            CarriedFlame.IsInTheOpen(Item, out Vector3 at);
            if (!SmokeAirCheck.CanBurnAt(at))
            {
                Warn(SmokingLines.NoAir, actor);
                return false;
            }

            if (Contents != null && SmokeDose.FlammableMl(Contents.Entries, SubstanceContainer.Registry) >= SmokeDose.GoesOffFromMl)
            {
                ServerGoOff(actor, at);
                return false;
            }

            _isLit.Value = true;
            _ember.Restart();
            _nextLipPuff = Time.time + SecondsBetweenLipPuffs;

            // The first breath of a smoke lit in the mouth draws the flame in.
            Entity carrier = SmokerBody.Carrier(Item);
            if (carrier != null && Item.Container.Type == ContainerType.Mask)
            {
                ServerPull(carrier, PuffSeconds);
            }

            return true;
        }

        /// <summary>Server: soaks up as much of what pours from <paramref name="vessel"/> as it can hold. Returns the mL it took.</summary>
        public float ServerSoak(SubstanceContainer vessel)
        {
            if (this.RefuseOnClient() || _isLit.Value || vessel == null || Contents == null) return 0f;
            return vessel.TransferVolume(Contents, SoakRoomMl);
        }

        /// <summary>Server: soaks up as much of what lies wet on the floor at <paramref name="point"/> as it can hold. Returns the mL it took.</summary>
        public float ServerSoak(Vector3 point)
        {
            if (this.RefuseOnClient() || _isLit.Value || Contents == null || !SubSystems.TryGet(out FloorLiquidSubSystem liquids)) return 0f;
            using (Contents.BatchPut())
            {
                return liquids.Moves.Scoop(point, Contents.Site, SoakRoomMl * 0.001f).Total * 1000f;
            }
        }

        /// <summary>Server: <paramref name="smoker"/> takes a puff, or goes on with the one they are taking.</summary>
        public void ServerPuff(Entity smoker)
        {
            if (this.RefuseOnClient()) return;
            ServerPull(smoker, _drag.IsPulling ? HeldPuffSeconds : PuffSeconds);
        }

        /// <summary>Server: puts it out for good: only its butt is left, at the feet of whoever had it.</summary>
        public void ServerPutOut()
        {
            if (this.RefuseOnClient()) return;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, ExtinguishSoundId, transform.position, null, false, 0.3f, 1.2f, 1f, 8f);
            }

            Entity carrier = SmokerBody.Carrier(Item);
            Vector3 at = transform.position;
            Quaternion turn = transform.rotation;
            Item.Delete();
            if (_butt == null || string.IsNullOrEmpty(_butt.Id) || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            if (carrier != null)
            {
                // Dropped beside the feet, never through a wall the ember pokes into.
                at = carrier.transform.position + (carrier.transform.forward * 0.25f) + (Vector3.up * 0.4f);
                turn = Random.rotation;
            }

            items.SpawnItem(_butt.Id, at, turn, isLogged: false);
        }

        private void ServerPull(Entity smoker, float seconds)
        {
            _nextLipPuff = Time.time + SecondsBetweenLipPuffs;
            if (!_isLit.Value || smoker == null || IsDead(smoker))
            {
                return;
            }

            _smoker = smoker;
            _drag.Pull(Time.time, seconds);
            _isPulled.Value = _drag.IsPulling;
        }

        private void Update()
        {
            if (!IsServerInitialized || !_isLit.Value)
            {
                return;
            }

            Entity carrier = SmokerBody.Carrier(Item);
            if (_drag.IsPulling && (carrier != _smoker || IsDead(_smoker)))
            {
                _drag.Stop(Time.time);
            }

            bool exhales = _drag.Tick(Time.time, out float strength);
            _isPulled.Value = _drag.IsPulling;
            if (exhales)
            {
                ServerExhale(strength);
            }

            _dose.Burn(Time.deltaTime * ((1f / _aloneSeconds) + (_drag.IsPulling ? 1f / _pullSeconds : 0f)), _drag.IsPulling);
            _burnt.Value = (byte)Mathf.Clamp(Mathf.FloorToInt(_dose.Burnt * 255f), 0, 255);

            // One that burns out in a disposal pipe leaves its butt where it comes out, not in the room above.
            if (_dose.Burnt >= 1f && !_drag.IsPulling && !_drag.HoldsBreath && !CarriedFlame.IsInPipe(Item))
            {
                CarriedFlame.IsInTheOpen(Item, out Vector3 end);
                ServerGiveOff(end);
                Warn(SmokingLines.BurntOut, carrier != null ? carrier.NetworkObject : null);
                ServerPutOut();
                return;
            }

            if (carrier != null && Item.Container.Type == ContainerType.Mask && Time.time >= _nextLipPuff)
            {
                ServerPull(carrier, PuffSeconds);
            }

            // Now and then: its heat, a look at the air, its smoke, and what it gives the smoker.
            if (_ember.IsDue(Time.deltaTime))
            {
                bool isInTheOpen = CarriedFlame.IsInTheOpen(Item, out Vector3 at);
                ServerGiveOff(at);
                ServerBurnAt(at, isInTheOpen);
            }
        }

        // What has burnt since the last time leaves its smoke in the room, and takes its share of what the tobacco holds: what was
        // pulled on, in part, into the smoker's blood, and the rest is lost.
        private void ServerGiveOff(Vector3 at)
        {
            SmokeDose.Burning burning = _dose.Take();
            if (!CarriedFlame.IsInPipe(Item))
            {
                SmokeAirCheck.GiveSmoke(at, burning.OfWhole * _smokeMoles);
            }

            if (Contents == null || burning.OfContents <= 0f)
            {
                return;
            }

            float burntMl = Contents.CurrentVolumeMl * burning.OfContents;
            float inhaledMl = 0f;
            if (burning.Pulled > 0f && _smoker != null && _smoker.TryGetComponent(out IInhaler lungs))
            {
                inhaledMl = lungs.ServerInhaleFrom(Contents, burntMl * burning.Pulled * _inhaledShare, burning.PulledOfWhole * _lungWear);
            }

            Contents.RemoveVolume(MatterAccount.Fire, burntMl - inhaledMl);
        }

        // Soaked in fuel, it blows up in the hands or the face it was lit in (/tg/ spark_act): on their tile, or a wall it is held
        // into would shield them from it.
        private void ServerGoOff(NetworkObject actor, Vector3 at)
        {
            Narrate(SmokingLines.GoesOff, actor, null);
            Contents.Empty(MatterAccount.Fire);
            ContainerHazards.Raise(Contents, HazardKind.SmallBlast, at);
            Item.Delete();
        }

        // An unlit smoke is lit by the light used on it, and a lit one lights the smoke used on it. Used on itself it lights
        // nothing: that is a puff, whatever else its smoker has between the lips.
        private LightSmokeInteraction LightOffered(Item held) => _isLit.Value
            ? new LightSmokeInteraction(held != null && held != Item ? held.GetComponent<Smokable>() : null, Item)
            : new LightSmokeInteraction(this, held);

        // Plasma in the air round the ember catches (never spilled fuel or a tank, which want a flame), and it dies without oxygen.
        // Put away in a pocket or a bag it lights nothing, and the rooms a disposal pipe passes under are not its air.
        private void ServerBurnAt(Vector3 at, bool isInTheOpen)
        {
            if (!CarriedFlame.IsInPipe(Item) && !SmokeAirCheck.CanBurnAt(at))
            {
                _isLit.Value = false;
                _drag.Reset();
                _isPulled.Value = false;
                return;
            }

            if (isInTheOpen && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeEmber(at);
            }
        }

        // The dead don't breathe: a smoke between their lips only burns down.
        private static bool IsDead(Entity body) =>
            body != null && body.TryGetComponent(out HumanHealthController health) && health.Snapshot.State == HealthState.Dead;

        private void ServerExhale(float strength)
        {
            // The rooms a rider in a disposal pipe passes see nothing of them (disposal.md §8).
            if (_smoker == null || IsDead(_smoker) || StowRegistry.IsInPipe(_smoker.gameObject))
            {
                return;
            }

            NetworkObject body = _smoker.NetworkObject;
            RpcBreath(body, (byte)Mathf.RoundToInt(strength * 255f), false);
            if (strength < BigBreath)
            {
                return;
            }

            Entity facing = FaceInFront(_smoker);
            Narrate(facing != null ? SmokingLines.InFace : SmokingLines.BigCloud, body, facing != null ? facing.NetworkObject : null);
            if (facing != null && Random.value < FaceCoughChance)
            {
                ServerCough(facing);
            }
            else if (strength >= 1f && Random.value < OwnCoughChance)
            {
                ServerCough(_smoker);
            }
        }

        private void ServerCough(Entity body)
        {
            Narrate(SmokingLines.Coughs, body.NetworkObject, null);
            RpcBreath(body.NetworkObject, 60, true);
            MouthAudio.PlayCough(body);
        }

        // The nearest of those the smoker is face to face with, both of them up.
        private static Entity FaceInFront(Entity smoker)
        {
            if (!SmokerBody.IsUp(smoker) || !SubSystems.TryGet(out EntitySubSystem entities))
            {
                return null;
            }

            Entity nearest = null;
            float best = float.PositiveInfinity;
            foreach (Entity other in entities.SpawnedPlayers)
            {
                if (other == null || other == smoker || other.IsGhost)
                {
                    continue;
                }

                float distance = Vector3.Distance(smoker.transform.position, other.transform.position);
                if (distance < best && SmokerBody.IsUp(other) && SmokerBody.AreFaceToFace(smoker.transform, other.transform))
                {
                    best = distance;
                    nearest = other;
                }
            }

            return nearest;
        }

        [ObserversRpc]
        private void RpcBreath(NetworkObject body, byte strength, bool isCough) => BreathShown?.Invoke(body, strength / 255f, isCough);

        private void Warn(string key, NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: NetworkObject);
            }
        }

        private void Narrate(string key, NetworkObject actor, NetworkObject target)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, target, NetworkObject, ActionVisibility.Public);
            }
        }
    }
}
