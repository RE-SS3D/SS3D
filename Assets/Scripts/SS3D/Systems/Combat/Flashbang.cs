using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Vision;
using System.Collections.Generic;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// /tg/'s flashbang (combat.md §5): everyone in its sight is flashed and deafened (<see cref="Senses"/>), drops what they
    /// hold, and goes down up close, by <see cref="FlashbangRules"/>. It wounds nobody.
    /// </summary>
    public sealed class Flashbang : Grenade
    {
        private const float BangRange = 25f;

        // The repo has no flashbang sound: a shotgun's crack over a small blast's thump, both pitched up.
        private const string CrackSound = "96a8d4bfd59a48749c0d06cbcb99ff00"; // TG/ShotgunShot.ogg
        private const string ThumpSound = "a320b9fb4ed255f388a483ffff0c5ad6"; // SS14/ExplosionSmall2.ogg

        // Together the loudest thing in a room, and just under where the two of them clip.
        private const float CrackVolume = 0.6f;
        private const float ThumpVolume = 0.5f;

        private readonly List<HumanHealthController> _bodies = new();

        public override void OnStartClient()
        {
            base.OnStartClient();
            FlashbangView.Attach(this, Item);
        }

        protected override void ServerGoOff(Vector3 at, Entity holder)
        {
            GamemodeEventLog.Write(this, "Flashbang primed by {ckey} went off at {location}", PrimedBy ?? "?", GamemodeEventLog.Where(at));
            Vector3 eye = new(at.x, StationBounds.DeckHeight + VisionOccluder.EyeHeight, at.z);
            RpcBang(eye);
            Sparks.ServerEmit(at, this);
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                float pitch = SoundPitch.Vary();
                audio.PlayAudioSource(AudioType.Sfx, CrackSound, at, null, false, CrackVolume, 1.3f * pitch, 3f, BangRange);
                audio.PlayAudioSource(AudioType.Sfx, ThumpSound, at, null, false, ThumpVolume, 1.5f * pitch, 3f, BangRange);
            }

            bool airCarries = AirCarries(at);
            SceneRegistry<HumanHealthController>.CopyTo(_bodies);
            foreach (HumanHealthController body in _bodies)
            {
                bool holds = holder != null && holder.gameObject == body.gameObject;
                if (Reaches(body, eye, holds))
                {
                    ServerHit(body, at, holds, airCarries);
                }
            }
        }

        private static bool Reaches(HumanHealthController body, Vector3 eye, bool holds)
        {
            if (body.Snapshot.State == HealthState.Dead || EntityInvincibility.IsInvincible(body)
                || (StowRegistry.TryGet(body.gameObject, out IBodyStow stow) && !stow.InTheOpen))
            {
                return false;
            }

            if (holds)
            {
                return true;
            }

            Vector3 head = body.TryGetComponent(out Entity entity) && entity.ViewPoint != null
                ? entity.ViewPoint.transform.position
                : body.transform.position + (Vector3.up * VisionOccluder.EyeHeight);
            return VisionLineOfSight.HasSight(eye, head);
        }

        private static void ServerHit(HumanHealthController body, Vector3 at, bool holds, bool airCarries)
        {
            Vector3 way = body.transform.position - at;
            (int eyes, int ears) = SenseProtectionItemExtension.Worn(body.GetComponent<HumanInventory>());
            FlashbangHit hit = FlashbangRules.On(new Vector2(way.x, way.z).magnitude, holds, eyes, ears, airCarries);
            if (hit.IsNothing)
            {
                return;
            }

            SensesModifier.ServerAdd(body, hit.Flash, hit.FlashSeconds, hit.Deafness, hit.DeafnessSeconds);
            if (!body.Snapshot.IsConscious)
            {
                return;
            }

            HealthBodyPresentation.DropHeldItems(body, lostArmControl: true, dropArmZones: 0);
            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            if (hit.KnockdownSeconds > 0f && ragdoll != null)
            {
                ragdoll.ServerKnockdownAtLeast(hit.KnockdownSeconds, at);
            }
            else if (hit.StaggerSeconds > 0f && (ragdoll == null || !ragdoll.IsKnockedDown)
                && body.TryGetComponent(out HumanoidCombatController combat))
            {
                combat.OnHitReceived(hit.StaggerSeconds, at);
            }
        }

        /// <summary>Whether there is air at <paramref name="at"/> for a bang to travel through. A tile the simulation doesn't know counts as air, unless it is space.</summary>
        private static bool AirCarries(Vector3 at)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
            {
                return true;
            }

            TileCoord tile = TileMaps.TileUnder(at);
            return atmos.Simulation.TryGetCellTemperature(tile, out _)
                ? AudioAirState.AirFromPressure(atmos.Simulation.GetCellPressure(tile)) > 0f
                : HumanoidSpaceSupport.GetDeckAt(at) != HumanoidSupportState.Unsupported;
        }

        [ObserversRpc]
        private void RpcBang(Vector3 at) => FlashbangView.Bang(at);
    }
}
