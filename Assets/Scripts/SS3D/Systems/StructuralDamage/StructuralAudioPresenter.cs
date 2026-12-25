using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Client-side sounds for structural impacts, breaks and blasts. Plays from the messages that
    /// already drive their visuals, through the occluded pool. Added by <see cref="TileSubSystem"/>.
    /// </summary>
    public sealed class StructuralAudioPresenter : MonoBehaviour
    {
        /// <summary>
        /// How far past a blast's reach its boom is heard as the near one: /tg/'s <c>shake_the_room</c> plays the near
        /// sound within <c>near_distance + world.view - 2</c>, close enough to see the blast first-hand.
        /// </summary>
        public const float NearBlastViewTiles = 6f;

        /// <summary>
        /// The least range past which a big blast is only its echo through the hull, as /tg/'s <c>shake_the_room</c>
        /// plays <c>echo_sound</c> past <c>far_dist</c>; a bigger blast's far rumble carries further
        /// (<see cref="EchoBlastDistance"/>). A small blast isn't heard this far away.
        /// </summary>
        public const float BlastEchoDistance = 120f;

        private const float ImpactMinRange = 6f;
        private const float ImpactMaxRange = 50f;
        private const float BreakMinRange = 8f;
        private const float BreakMaxRange = 60f;
        private const float BlastNearMinRange = 12f;
        private const float BlastNearMaxRange = 90f;
        private const float BlastFarMinRange = 40f;
        private const float BlastFarMaxRange = 200f;
        private const float BlastFarVolume = 0.7f;
        private const float BlastEchoVolume = 0.4f;
        private const float BlastEchoRange = 1000f;
        private const float WoodStrainPitch = 0.65f;

        private readonly StructuralSoundScheduler _scheduler = new();
        private readonly List<StructuralSound> _due = new();

        /// <summary>Within this of a blast reaching <paramref name="reach"/> tiles, its boom is the near one.</summary>
        public static float NearBlastDistance(float reach) => reach + NearBlastViewTiles;

        /// <summary>Past this from a blast reaching <paramref name="reach"/> tiles, it is only its echo (/tg/ <c>far_dist</c>).</summary>
        public static float EchoBlastDistance(float reach) => Mathf.Max(BlastEchoDistance, reach * BlastVfxFalloff.FarReachPerTile);

        /// <summary>Whether a listener this far from a blast hears the distant rumble.</summary>
        public static bool IsDistantBlast(float distance, float reach) => distance > NearBlastDistance(reach);

        /// <summary>Whether a listener this far from a blast hears only its echo, or nothing for a small blast.</summary>
        public static bool IsEchoBlast(float distance, float reach) => distance > EchoBlastDistance(reach);

        /// <summary>
        /// The clips a cue draws on, or empty for a cue that has none. Living targets keep their
        /// own hit sounds, and a bullet only ricochets off metal.
        /// </summary>
        public static string[] ClipsFor(StructuralImpactCue cue, StructuralMaterial material)
        {
            switch (cue)
            {
                case StructuralImpactCue.Hit:
                    return material switch
                    {
                        StructuralMaterial.Wood => StructuralAudioTrackIds.WoodHit,
                        StructuralMaterial.Glass => StructuralAudioTrackIds.GlassHit,
                        _ => StructuralAudioTrackIds.MetalHit,
                    };
                case StructuralImpactCue.Ricochet:
                    return CombatAudioTrackIds.SurfaceHit;
                case StructuralImpactCue.Strain:
                    return material switch
                    {
                        StructuralMaterial.Wood => StructuralAudioTrackIds.WoodStrain,
                        StructuralMaterial.Glass => StructuralAudioTrackIds.GlassStrain,
                        _ => StructuralAudioTrackIds.MetalStrain,
                    };
                case StructuralImpactCue.Break:
                case StructuralImpactCue.BlastBreak:
                    return material switch
                    {
                        StructuralMaterial.Wood => StructuralAudioTrackIds.WoodBreak,
                        StructuralMaterial.Glass => StructuralAudioTrackIds.GlassBreak,
                        _ => StructuralAudioTrackIds.MetalBreak,
                    };
                default:
                    return System.Array.Empty<string>();
            }
        }

        public void OnImpact(Vector3 point, StructuralMaterial material, StructuralImpactCue cue)
        {
            switch (cue)
            {
                case StructuralImpactCue.None:
                    return;
                case StructuralImpactCue.Break:
                    _scheduler.OnBreak(point, material, false, Time.time);
                    return;
                case StructuralImpactCue.BlastBreak:
                    _scheduler.OnBreak(point, material, false, Time.time, fromBlast: true);
                    return;
                case StructuralImpactCue.Strain:
                    Play(ClipsFor(StructuralImpactCue.Hit, material), point, 0.95f, ImpactMinRange, ImpactMaxRange);
                    Play(ClipsFor(cue, material), point, 1f, BreakMinRange, BreakMaxRange,
                        material == StructuralMaterial.Wood ? WoodStrainPitch : 1f);
                    return;
                default:
                    Play(ClipsFor(cue, material), point, 0.95f, ImpactMinRange, ImpactMaxRange);
                    return;
            }
        }

        /// <summary>A steel wall or table came down, with wreckage that lands a moment later; a blast's is its debris.</summary>
        public void OnSteelBreakup(Vector3 position, bool fromBlast)
        {
            _scheduler.OnBreak(position, StructuralMaterial.Metal, true, Time.time, fromBlast);
        }

        /// <param name="reach">Tiles the blast reaches: past it and a view, the boom is the distant one.</param>
        public void OnBlast(Vector3 epicenter, float yield, float reach, bool smallSound = false)
        {
            _scheduler.OnBlast(Time.time);

            float volume = Mathf.Clamp01(0.55f + 0.35f * Mathf.Max(0.35f, BlastVfxFalloff.YieldScale(yield)));
            float distance = AudioSourceOcclusion.TryGetListenerPosition(out Vector3 listener)
                ? Vector3.Distance(listener, epicenter)
                : 0f;
            if (IsEchoBlast(distance, reach))
            {
                // /tg/ plays the echo at a flat volume however far away, so its range spans the station.
                if (!smallSound)
                    HoldStartAir(PlayClip(StructuralAudioTrackIds.BlastEcho, epicenter, BlastEchoVolume, BlastEchoRange,
                        BlastEchoRange * 2f, 1f), throughWalls: true);
                return;
            }

            if (IsDistantBlast(distance, reach))
            {
                HoldStartAir(PlayClip(StructuralAudioTrackIds.BlastFar, epicenter, volume * BlastFarVolume,
                    BlastFarMinRange, BlastFarMaxRange, 1f), throughWalls: true);
                return;
            }

            HoldStartAir(smallSound
                ? Play(StructuralAudioTrackIds.BlastSmall, epicenter, volume, 5f, 45f)
                : Play(StructuralAudioTrackIds.BlastNear, epicenter, volume, BlastNearMinRange, BlastNearMaxRange));
        }

        /// <summary>
        /// A blast's breach empties the room within a second or two, while its clip runs 3-5 s. The boom keeps the
        /// air it started in, so the venting doesn't swallow it.
        /// </summary>
        /// <param name="throughWalls">The distant boom and echo: felt through the hull, not muffled by its walls.</param>
        private static void HoldStartAir(AudioSource source, bool throughWalls = false)
        {
            if (source == null || !source.TryGetComponent(out AudioSourceOcclusion occlusion))
                return;

            occlusion.HoldStartAir();
            if (throughWalls)
                occlusion.HearThroughWalls();
        }

        private void Update()
        {
            if (!AudioSourceOcclusion.TryGetListenerPosition(out Vector3 listener))
                listener = transform.position;

            _due.Clear();
            _scheduler.Tick(Time.time, listener, _due);
            foreach (StructuralSound sound in _due)
            {
                string[] clips = sound.Kind == StructuralSoundKind.Thud
                    ? StructuralAudioTrackIds.WreckageThud
                    : ClipsFor(StructuralImpactCue.Break, sound.Material);
                Play(clips, sound.Position, sound.Volume, BreakMinRange, BreakMaxRange);
            }
        }

        private static AudioSource Play(string[] clips, Vector3 position, float volume, float minRange, float maxRange,
            float basePitch = 1f)
        {
            return clips.Length > 0
                ? PlayClip(clips[Random.Range(0, clips.Length)], position, volume, minRange, maxRange, basePitch)
                : null;
        }

        private static AudioSource PlayClip(string clipId, Vector3 position, float volume, float minRange, float maxRange,
            float basePitch)
        {
            return SubSystems.TryGet(out AudioSubSystem audio)
                ? audio.PlayAudioSourceLocal(AudioType.Sfx, clipId, position, null, false, volume,
                    basePitch * Random.Range(0.92f, 1.08f), minRange, maxRange, HitClipLeadIn.Of(clipId))
                : null;
        }
    }
}
