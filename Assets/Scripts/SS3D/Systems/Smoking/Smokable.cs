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
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// A cigar or a cigarette (smoking.md, /tg/ <c>cigarettes.dm</c>): lit from a flame, it burns down by itself, faster while
    /// someone pulls on it, and leaves a butt. It is smoked from a hand or from between the lips (the mask slot). The server holds
    /// what has burnt and who pulls; each client shows it through <see cref="SmokableVisuals"/>.
    /// </summary>
    public sealed class Smokable : InteractionTargetNetworkBehaviour, IExamineContentProvider, IInteractionSourceExtension, ISmokeLight, IInventoryUseTarget
    {
        /// <summary>/tg/'s <c>dragtime</c>: a smoke between the lips is pulled on by itself this often.</summary>
        private const float SecondsBetweenLipPuffs = 10f;

        /// <summary>How long one puff pulls: until the gesture's hand leaves the lips.</summary>
        private const float PuffSeconds = 0.65f;

        /// <summary>How long each repeat of a held puff pulls: past the next repeat, so the pull has no gaps.</summary>
        private const float HeldPuffSeconds = 1.25f;

        /// <summary>Seconds between the ember's heat on its tile and its looks at the air.</summary>
        private const float EmberSeconds = 0.5f;

        /// <summary>/tg/'s <c>heat</c> of a lit cigarette.</summary>
        private const float EmberKelvin = 1000f;

        /// <summary>How far a breath of smoke reaches a face, and how squarely the two must face.</summary>
        private const float FaceMetres = 1.6f;
        private const float FaceCosine = 0.8f;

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

        [Header("Sounds")]
        [SerializeField, Tooltip("Coughs, by audio asset id; one is picked at random.")]
        private string[] _coughSoundIds = Array.Empty<string>();

        private readonly SyncVar<bool> _isLit = new();
        private readonly SyncVar<bool> _isPulled = new();
        private readonly SyncVar<byte> _burnt = new();

        private readonly SmokeDrag _drag = new();
        private Item _item;
        private Entity _smoker;
        private float _burntShare;
        private float _sinceEmber;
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

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new LightSmokeInteraction(this, HeldItems.GetHeldItem(interactionEvent)),
            new PuffInteraction(this),
            new SmokeToMouthInteraction(this, HeldItems.GetHeldItem(interactionEvent) == Item),
            new SmokeFromMouthInteraction(this),
            new PutOutSmokeInteraction(this),
        };

        /// <summary>A lit smoke lights the one between a clicked body's lips.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context) =>
            LightSmokeInteraction.AddFor(Item, targets, interactions);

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

        /// <summary>Server: lights it, unless there is nothing here to burn in. True when it burns.</summary>
        public bool ServerLight(NetworkObject actor)
        {
            if (this.RefuseOnClient() || _isLit.Value) return false;
            if (!SmokeAirCheck.CanBurnAt(transform.position))
            {
                Warn(SmokingLines.NoAir, actor);
                return false;
            }

            _isLit.Value = true;
            _sinceEmber = 0f;
            _nextLipPuff = Time.time + SecondsBetweenLipPuffs;

            // The first breath of a smoke lit in the mouth draws the flame in.
            Entity carrier = SmokerBody.Carrier(Item);
            if (carrier != null && Item.Container.Type == ContainerType.Mask)
            {
                ServerPull(carrier, PuffSeconds);
            }

            return true;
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
            if (!_isLit.Value || smoker == null)
            {
                return;
            }

            _smoker = smoker;
            _nextLipPuff = Time.time + SecondsBetweenLipPuffs;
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
            if (_drag.IsPulling && carrier != _smoker)
            {
                _drag.Stop(Time.time);
            }

            bool exhales = _drag.Tick(Time.time, out float strength);
            _isPulled.Value = _drag.IsPulling;
            if (exhales)
            {
                ServerExhale(strength);
            }

            _burntShare += Time.deltaTime * ((1f / _aloneSeconds) + (_drag.IsPulling ? 1f / _pullSeconds : 0f));
            _burnt.Value = (byte)Mathf.Clamp(Mathf.FloorToInt(_burntShare * 255f), 0, 255);
            if (_burntShare >= 1f && !_drag.IsPulling && !_drag.HoldsBreath)
            {
                Warn(SmokingLines.BurntOut, carrier != null ? carrier.NetworkObject : null);
                ServerPutOut();
                return;
            }

            if (carrier != null && Item.Container.Type == ContainerType.Mask && Time.time >= _nextLipPuff)
            {
                ServerPull(carrier, PuffSeconds);
            }

            _sinceEmber += Time.deltaTime;
            if (_sinceEmber >= EmberSeconds)
            {
                _sinceEmber = 0f;
                ServerBurnHere(carrier);
            }
        }

        // Plasma in the air round the ember catches (never spilled fuel or a tank, which want a flame), and it dies without oxygen.
        // Put away in a pocket or a bag it lights nothing.
        private void ServerBurnHere(Entity carrier)
        {
            Vector3 at = transform.position;
            if (carrier != null)
            {
                at = new Vector3(carrier.transform.position.x, at.y, carrier.transform.position.z);
            }

            if (!SmokeAirCheck.CanBurnAt(at))
            {
                _isLit.Value = false;
                _drag.Stop(Time.time);
                _isPulled.Value = false;
                return;
            }

            if ((carrier != null || Item.Container == null) && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeEmber(at, EmberKelvin);
            }
        }

        private void ServerExhale(float strength)
        {
            if (_smoker == null)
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
            if (_coughSoundIds.Length > 0 && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, _coughSoundIds[Random.Range(0, _coughSoundIds.Length)], body.transform.position,
                    body.NetworkObject, false, 0.6f, Random.Range(0.95f, 1.05f), 1f, 12f);
            }
        }

        // The nearest body ahead that faces the smoker (/tg/ long_exhale: face to face on the next tile).
        private static Entity FaceInFront(Entity smoker)
        {
            if (!SubSystems.TryGet(out EntitySubSystem entities))
            {
                return null;
            }

            Entity nearest = null;
            float best = FaceMetres;
            Transform from = smoker.transform;
            foreach (Entity other in entities.SpawnedPlayers)
            {
                if (other == null || other == smoker || other.IsGhost || Mathf.Abs(other.transform.position.y - from.position.y) > 1f)
                {
                    continue;
                }

                Vector3 toward = other.transform.position - from.position;
                toward.y = 0f;
                float distance = toward.magnitude;
                if (distance < best && Vector3.Dot(toward, from.forward) > FaceCosine * distance
                    && Vector3.Dot(other.transform.forward, from.forward) < 0f)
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
