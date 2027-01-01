using System;
using Coimbra;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Comms.Emotes;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Attached to a player Entity. Client -> server request to speak, and the per-speaker RPC
    /// surface that broadcasts the resulting line to nearby observers. This is a component on the
    /// speaking Entity itself (rather than logic living solely on CommsSubSystem) because a FishNet
    /// RPC must be declared on a NetworkBehaviour that's part of the observed object graph - the
    /// singleton CommsSubSystem can't fire an RPC scoped to a specific Entity's observers.
    /// </summary>
    [RequireComponent(typeof(Entity))]
    public class LocalSpeechEmitter : NetworkActor
    {
        /// <summary>A change of <see cref="_typing"/> goes out at most this often, however fast a client reports.</summary>
        private const float TypingSendSeconds = 0.1f;

        /// <summary>
        /// A line takes the place of the dots, but the owner's "stopped typing" arrives a moment after it: until then the
        /// dots would show over the new line.
        /// </summary>
        private const float LandedQuietSeconds = 0.5f;

        private readonly SyncVar<TypingState> _typing = new(new SyncTypeSettings(TypingSendSeconds));

        private Entity _entity;
        private float _typingQuietUntil;

        /// <summary>Server: speech stutters until this time (<see cref="SpeechStutter"/>).</summary>
        private float _stutterUntil;

        /// <summary>Client: this body emoted, whether or not the local viewer sees or hears it.</summary>
        public event Action<EmoteDefinition, EmoteHow> EmoteReceived;

        /// <summary>Server: when this body may emote again.</summary>
        internal EmoteCooldowns EmoteCooldowns { get; } = new();

        /// <summary>Server: whether this speaker's words come out stuttered right now (/tg/ <c>adjust_stutter</c>).</summary>
        public bool IsStuttering => Time.time < _stutterUntil;

        /// <summary>Server: stutter for at least <paramref name="seconds"/> from now; a longer stutter already running is kept.</summary>
        public void ServerStutterFor(float seconds)
        {
            if (this.RefuseOnClient()) return;
            _stutterUntil = Mathf.Max(_stutterUntil, Time.time + seconds);
        }

        /// <summary>
        /// Server: the line as it comes out of this speaker: slurred when drunk, stuttered for a few seconds after a shock
        /// (/tg/ <c>adjust_stutter</c>).
        /// </summary>
        internal string ServerImpair(string text, int maxLength)
        {
            float drunk = TryGetComponent(out HumanHealthController health) ? health.Snapshot.Drunk : 0f;
            if (drunk >= Drunkenness.SlursFrom)
            {
                text = SpeechSlur.Apply(text, drunk, maxLength);
            }

            return IsStuttering ? SpeechStutter.Apply(text) : text;
        }

        /// <summary>Health gates in-character speech on the server, including radio.</summary>
        public bool CanSpeak => (!TryGetComponent(out Ragdoll ragdoll) || ragdoll.Presentation != BodyPresentationState.Dead)
            && (!TryGetComponent(out HumanHealthController health)
                || (health.Snapshot.State is HealthState.Healthy or HealthState.Downed
                    && health.Snapshot.IsConscious && !health.Snapshot.IsCardiacArrest));

        public Entity Speaker => _entity;

        /// <summary>Whether this speaker is writing a line, for the dots over their head (<see cref="TypingBubbles"/>).</summary>
        public TypingState Typing => _typing.Value != TypingState.None && Time.time >= _typingQuietUntil && CanSpeak
            ? _typing.Value
            : TypingState.None;

        /// <summary>What the server stores for a client's report: nothing it can't name, and nothing from someone who can't speak.</summary>
        internal static TypingState AcceptTyping(TypingState reported, bool canSpeak) =>
            canSpeak && Enum.IsDefined(typeof(TypingState), reported) ? reported : TypingState.None;

        protected override void OnAwake()
        {
            base.OnAwake();

            _entity = GetComponent<Entity>();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            SceneRegistry<LocalSpeechEmitter>.Register(this);
        }

        public override void OnStopClient()
        {
            SceneRegistry<LocalSpeechEmitter>.Unregister(this);
            base.OnStopClient();
        }

        /// <summary>A player who leaves the body, or the server, leaves no dots behind.</summary>
        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            _typing.Value = TypingState.None;
        }

        /// <summary>Client -> server: the player started, paused or stopped writing (<see cref="TypingReporter"/>).</summary>
        [ServerRpc]
        public void CmdReportTyping(TypingState state)
        {
            _typing.Value = AcceptTyping(state, CanSpeak);
        }

        /// <summary>
        /// Client -> server: ask to speak locally as this entity.
        /// </summary>
        [ServerRpc]
        public void CmdSpeak(string text, SpeechMode mode)
        {
            SubSystems.Get<CommsSubSystem>().HandleSpeakRequest(this, text, mode);
        }

        /// <summary>
        /// Client -> server: send on a non-positional radio channel.
        /// </summary>
        [ServerRpc]
        public void CmdSendRadio(string channelId, string text)
        {
            SubSystems.Get<CommsSubSystem>().HandleRadioRequest(this, channelId, text);
        }

        /// <summary>Client -> server: do an emote (comms.md §5a), named only by its number; the line and the rest are the server's.</summary>
        [ServerRpc]
        public void CmdEmote(EmoteId id) => EmoteServer.Handle(this, id);

        /// <summary>Server: shows everyone the emote this body does.</summary>
        internal void ServerBroadcastEmote(EmoteId id, EmoteHow how)
        {
            if (this.RefuseOnClient()) return;
            RpcReceiveEmote(id, how);
        }

        /// <summary>Server: tells this body's player alone why their emote didn't go out.</summary>
        internal void ServerRefuseEmote(EmoteRefusal refusal)
        {
            if (this.RefuseOnClient()) return;
            if (Owner != null && Owner.IsActive)
            {
                TargetEmoteRefused(Owner, refusal);
            }
        }

        /// <summary>
        /// Server-only: broadcasts a validated speech event to this entity's current observers.
        /// </summary>
        public void ServerBroadcastSpeech(SpeechEvent speechEvent)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            RpcReceiveSpeech(speechEvent);
        }

        [ObserversRpc]
        private void RpcReceiveSpeech(SpeechEvent speechEvent)
        {
            _typingQuietUntil = Time.time + LandedQuietSeconds;
            SubSystems.Get<CommsSubSystem>().NotifyLocalSpeechReceived(_entity, speechEvent);
        }

        /// <summary>Everyone gets every emote: each client then shows what its viewer sees or hears of it.</summary>
        [ObserversRpc]
        private void RpcReceiveEmote(EmoteId id, EmoteHow how)
        {
            if (!EmoteTable.TryGet(id, out EmoteDefinition emote))
            {
                return;
            }

            _typingQuietUntil = Time.time + LandedQuietSeconds;
            if ((how & EmoteHow.Posed) != 0 && TryGetComponent(out Hands _))
            {
                HandSide side = (how & EmoteHow.LeftArm) != 0 ? HandSide.Left : HandSide.Right;
                gameObject.GetOrAddComponent<HumanoidEmoteGesture>().Play(emote.Gesture, side, (how & EmoteHow.ShouldersOnly) == 0);
            }

            EmoteReceived?.Invoke(emote, how);
            foreach (LocalSpeechBubbleController bubbles in SceneRegistry<LocalSpeechBubbleController>.All)
            {
                bubbles.ShowEmote(_entity, emote, how);
            }
        }

        [TargetRpc]
        private void TargetEmoteRefused(NetworkConnection connection, EmoteRefusal refusal) => EmoteMenu.Tell(EmoteText.Refusal(refusal));
    }
}
