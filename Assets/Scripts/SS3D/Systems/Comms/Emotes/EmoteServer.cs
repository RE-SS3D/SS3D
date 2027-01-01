using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Server: a player asked for an emote by its number (<see cref="LocalSpeechEmitter.CmdEmote"/>). Decides whether the body can
    /// do it, plays its recording and sends it to everyone, or tells the player why not (comms.md §5a).
    /// </summary>
    public static class EmoteServer
    {
        private const float MouthHeight = 1.5f;
        private const float FullVolumeMetres = 1f;

        /// <param name="emitter">The body whose own player asks.</param>
        /// <param name="id">What it asks for. Anything may come in from a changed client.</param>
        public static void Handle(LocalSpeechEmitter emitter, EmoteId id)
        {
            if (emitter == null || emitter.RefuseOnClient() || !EmoteTable.TryGet(id, out EmoteDefinition emote))
            {
                return;
            }

            EmoteRefusal refusal = EmoteRules.Judge(emote, StateOf(emitter));
            if (refusal == EmoteRefusal.None && !emitter.EmoteCooldowns.TryUse(emote, Time.time))
            {
                refusal = EmoteRefusal.TooSoon;
            }

            if (refusal != EmoteRefusal.None)
            {
                emitter.ServerRefuseEmote(refusal);
                return;
            }

            EmoteHow how = EmoteArms.Choose(emote.Gesture, emitter.GetComponent<Hands>());
            // A choked body acts its voice out in silence, as /tg/'s mute does.
            if (emote.Heard && BodyGrab.StageOn(emitter) != GrabStage.Choke)
            {
                how |= EmoteHow.Voiced;
                PlayClip(emitter, emote);
            }

            SubSystems.Get<CommsSubSystem>().ServerKeepOnRecord($"[Emote] [{CommsServerLog.SpeakerLabel(emitter)}] *{emote.Word}");
            emitter.ServerBroadcastEmote(emote.Id, how);
        }

        private static EmoteBody StateOf(LocalSpeechEmitter emitter)
        {
            HealthState state = HealthState.Healthy;
            bool isAwake = true;
            if (emitter.TryGetComponent(out HumanHealthController health))
            {
                state = health.Snapshot.State;
                isAwake = health.Snapshot.IsConscious && !health.Snapshot.IsCardiacArrest;
            }

            if (emitter.TryGetComponent(out Ragdoll ragdoll) && ragdoll.Presentation == BodyPresentationState.Dead)
            {
                state = HealthState.Dead;
            }

            return new EmoteBody(state, isAwake, emitter.TryGetComponent(out Hands _), BodyGrab.HandsBound(emitter));
        }

        /// <summary>One of the emote's recordings, from the mouth. They are human voices, so only a human body has one.</summary>
        private static void PlayClip(LocalSpeechEmitter emitter, EmoteDefinition emote)
        {
            if (emote.Clips.Count == 0 || !emitter.TryGetComponent(out HumanHealthController _) || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            string clip = emote.Clips[Random.Range(0, emote.Clips.Count)];
            Transform body = emitter.transform;
            audio.PlayAudioSource(AudioType.Sfx, clip, body.position + (body.up * MouthHeight), null, false, emote.Volume,
                emote.Pitch * SoundPitch.VaryVoice(), FullVolumeMetres, emote.SilentMetres);
        }
    }
}
