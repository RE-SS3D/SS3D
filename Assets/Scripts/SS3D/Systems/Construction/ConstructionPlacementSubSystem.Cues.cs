using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Assembly;
using SS3D.Systems.Audio;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Work cues that carry a timed step alongside the ring (construction.md §11): a welder throws sparks
    /// and hisses, a crowbar pries. Unbuffered and one-shot: a late joiner misses work already under way. The
    /// sounds are /tg/'s welder and crowbar (<see cref="ConstructionToolAudio"/>), the owner's Sound Bible picks.
    /// </summary>
    public sealed partial class ConstructionPlacementSubSystem
    {
        private const float WeldSparkInterval = 0.25f;
        /// <summary>About one /tg/ welder clip, so the hiss runs on without stacking.</summary>
        private const float WeldSoundInterval = 1.6f;
        private const float ScrapeInterval = 1.4f;

        private sealed class WorkCue
        {
            public int Id;
            public Vector3 Point;
            public Vector3 Normal;
            public ConstructionInput Input;
            public float EndTime;
            public float NextTime;
            public float NextSoundTime;
        }

        private readonly List<WorkCue> _workCues = new();
        private int _nextCueId = 1;

        [Server]
        private int HandleBeginWorkCue(Vector3 point, Vector3 worker, AssemblyToolKind tool, float seconds)
        {
            if (!IsServerInitialized)
            {
                return 0;
            }

            return tool switch
            {
                AssemblyToolKind.Welder => ServerBeginWorkCue(point, worker, ConstructionInput.Welder, seconds),
                AssemblyToolKind.Crowbar => ServerBeginWorkCue(point, worker, ConstructionInput.Crowbar, seconds),
                _ => 0,
            };
        }

        /// <summary>
        /// Starts the cue for a step at <paramref name="point"/>, facing the worker at <paramref name="worker"/>.
        /// Returns an id for <see cref="ServerEndWorkCue"/>, or 0 when the input has no cue.
        /// </summary>
        [Server]
        public int ServerBeginWorkCue(Vector3 point, Vector3 worker, ConstructionInput input, float seconds)
        {
            if (!IsServerInitialized || (input != ConstructionInput.Welder && input != ConstructionInput.Crowbar))
            {
                return 0;
            }

            Vector3 normal = worker - point;
            normal.y = 0f;
            normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            int id = _nextCueId++;
            RpcBeginWorkCue(id, point, normal, (byte)input, seconds);
            return id;
        }

        [Server]
        public void ServerEndWorkCue(int id)
        {
            if (IsServerInitialized && id > 0)
            {
                RpcEndWorkCue(id);
            }
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcBeginWorkCue(int id, Vector3 point, Vector3 normal, byte input, float seconds)
        {
            if (!IsClientInitialized)
            {
                return;
            }

            _workCues.Add(new WorkCue
            {
                Id = id,
                Point = point,
                Normal = normal,
                Input = (ConstructionInput)input,
                EndTime = Time.time + seconds,
                NextTime = Time.time,
            });
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcEndWorkCue(int id)
        {
            for (int i = _workCues.Count - 1; i >= 0; i--)
            {
                if (_workCues[i].Id == id)
                {
                    _workCues.RemoveAt(i);
                }
            }
        }

        private void UpdateWorkCues()
        {
            if (_workCues.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = _workCues.Count - 1; i >= 0; i--)
            {
                WorkCue cue = _workCues[i];
                if (now >= cue.EndTime)
                {
                    _workCues.RemoveAt(i);
                    continue;
                }

                if (now < cue.NextTime)
                {
                    continue;
                }

                if (cue.Input == ConstructionInput.Welder)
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
                else
                {
                    cue.NextTime = now + ScrapeInterval;
                    PlayCueSound(cue.Point, ConstructionToolAudio.Crowbar, volume: 0.5f, pitch: Random.Range(0.95f, 1.05f));
                }
            }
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
