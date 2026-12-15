using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Client-side runner for active construction/assembly work cues: periodic welder sparks/hiss,
    /// crowbar scrapes, work smoke + material debris pulses, and consumable held-item hiding.
    /// </summary>
    internal sealed class ConstructionWorkCuePlayer
    {
        private const float WeldSparkInterval = 0.25f;
        /// <summary>About one /tg/ welder clip, so the hiss runs on without stacking.</summary>
        private const float WeldSoundInterval = 1.6f;
        private const float ScrapeInterval = 1.4f;
        private const float WorkVfxFirstDelay = 0.15f;
        private const float WorkVfxInterval = 0.50f;

        private sealed class WorkCue
        {
            public int Id;
            public Vector3 Point;
            public Vector3 Normal;
            public AssemblyToolKind Tool;
            public AssemblyWorkVfxKind Vfx;
            public float EndTime;
            public float NextTime;
            public float NextSoundTime;
            public float NextVfxTime;
            public Item HiddenItem;
            public AttachedContainer HiddenContainer;
            public readonly List<Renderer> HiddenRenderers = new();
        }

        private readonly List<WorkCue> _cues = new();

        public void Begin(int id, Vector3 point, Vector3 normal, AssemblyToolKind tool,
            AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds)
        {
            WorkCue cue = new()
            {
                Id = id,
                Point = point,
                Normal = normal,
                Tool = tool,
                Vfx = vfx,
                EndTime = Time.time + seconds,
                NextTime = Time.time,
                NextVfxTime = Time.time + WorkVfxFirstDelay,
            };

            if (hiddenItem != null && hiddenItem.TryGetComponent(out Item item))
            {
                cue.HiddenItem = item;
                cue.HiddenContainer = item.Container;
                ConstructionWorkVfx.HideHeldItem(item, cue.HiddenRenderers);
            }

            _cues.Add(cue);
        }

        public void End(int id)
        {
            for (int i = _cues.Count - 1; i >= 0; i--)
            {
                if (_cues[i].Id == id)
                {
                    ConstructionWorkVfx.UnhideRenderers(_cues[i].HiddenRenderers);
                    _cues.RemoveAt(i);
                }
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _cues.Count; i++)
            {
                ConstructionWorkVfx.UnhideRenderers(_cues[i].HiddenRenderers);
            }

            _cues.Clear();
        }

        public void Update()
        {
            if (_cues.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = _cues.Count - 1; i >= 0; i--)
            {
                WorkCue cue = _cues[i];
                if (cue.HiddenItem != null && (cue.HiddenItem.Container != cue.HiddenContainer || cue.HiddenContainer == null))
                {
                    ConstructionWorkVfx.UnhideRenderers(cue.HiddenRenderers);
                    cue.HiddenItem = null;
                }

                if (now >= cue.EndTime)
                {
                    ConstructionWorkVfx.UnhideRenderers(cue.HiddenRenderers);
                    _cues.RemoveAt(i);
                    continue;
                }

                if (cue.Vfx != AssemblyWorkVfxKind.None && now >= cue.NextVfxTime)
                {
                    cue.NextVfxTime = now + WorkVfxInterval;
                    ConstructionWorkVfx.EmitWorkPulse(cue.Point, cue.Normal, cue.Vfx);
                }

                if (now < cue.NextTime)
                {
                    continue;
                }

                if (cue.Tool == AssemblyToolKind.Welder)
                {
                    cue.NextTime = now + WeldSparkInterval;
                    Vector3 jitter = Random.insideUnitSphere * 0.08f;
                    SteelWallDamageVfx.PlayImpact(cue.Point + jitter, cue.Normal, (byte)StructuralMaterial.Metal, chunks: false);
                    if (now >= cue.NextSoundTime)
                    {
                        cue.NextSoundTime = now + WeldSoundInterval;
                        PlayCueSound(cue.Point, ConstructionToolAudio.Welder, volume: 0.45f, pitch: Random.Range(0.95f, 1.05f));
                    }
                }
                else if (cue.Tool == AssemblyToolKind.Crowbar)
                {
                    cue.NextTime = now + ScrapeInterval;
                    PlayCueSound(cue.Point, ConstructionToolAudio.Crowbar, volume: 0.5f, pitch: Random.Range(0.95f, 1.05f));
                }
            }
        }

        public static int BeginInteractionCue(InteractionEvent interactionEvent, Transform target, bool isServer,
            ConstructionInput input, AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds)
        {
            if (!isServer || !SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                return 0;
            }

            ResolvePoints(interactionEvent, target, out Vector3 point, out Vector3 worker);
            return cues.ServerBeginWorkCue(point, worker, input, vfx, hiddenItem, seconds);
        }

        public static void PlayInteractionBurst(InteractionEvent interactionEvent, Transform target, bool isServer,
            AssemblyWorkVfxKind vfx)
        {
            if (!isServer || !SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                return;
            }

            ResolvePoints(interactionEvent, target, out Vector3 point, out Vector3 worker);
            cues.ServerPlayCompleteBurst(point, worker, vfx);
        }

        public static void EndInteractionCue(ref int cueId)
        {
            if (cueId > 0 && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                cues.ServerEndWorkCue(cueId);
            }

            cueId = 0;
        }

        private static void ResolvePoints(InteractionEvent interactionEvent, Transform target,
            out Vector3 point, out Vector3 worker)
        {
            point = interactionEvent.HasPoint ? interactionEvent.Point : target.position + Vector3.up;
            worker = interactionEvent.Source.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                ? root.GameObject.transform.position
                : point;
        }

        private static void PlayCueSound(Vector3 point, string[] clips, float volume, float pitch)
        {
            if (clips == null || clips.Length == 0 || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            string clip = clips[Random.Range(0, clips.Length)];
            audio.PlayAudioSourceLocal(AudioType.Sfx, clip, point, null, volume: volume, pitch: pitch, minRange: 1f, maxRange: 14f);
        }
    }
}
