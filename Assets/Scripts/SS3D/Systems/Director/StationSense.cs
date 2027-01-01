using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>
    /// Server: fills a <see cref="StationReading"/> from the running round. Crew are the living bodies whose player is on the public
    /// crew manifest, so nothing here asks who is an antagonist.
    /// </summary>
    public sealed class StationSense
    {
        private readonly Dictionary<string, int> _jobs = new();
        private readonly List<HumanHealthController> _crew = new();
        private readonly List<HumanHealthController> _before = new();
        private readonly List<float> _deaths = new();
        private readonly List<float> _deathAges = new();
        private readonly HashSet<string> _unpowered = new();
        private HashSet<PlacedTileObject> _oldPipes;

        /// <summary>
        /// From the round's first second, also while the director is off: what stands now came with the station, and what comes
        /// later somebody laid.
        /// </summary>
        public void NoteOldPipes()
        {
            if (_oldPipes == null && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                _oldPipes = atmos.PipeFaultSync?.Faults.AllPipes();
            }
        }

        /// <param name="now">Seconds into the round.</param>
        /// <param name="secondsLeft">Of the round timer; infinite while something holds it.</param>
        public StationReading Read(float now, float secondsLeft)
        {
            GatherCrew();
            NoteDeaths(now);

            StationReading reading = new()
            {
                LivingCrew = _crew.Count,
                DeathAges = _deathAges,
                HostilesNearCrew = CountHostiles(),
                UnpoweredDepartments = CountUnpowered(),
                NukeArmed = AnyNukeArmed(),
                EngineFailing = AnyEngineFailing(),
                Jobs = _jobs,
                OldPipes = _oldPipes,
            };
            ReadHealth(ref reading);
            EvacPhase shuttle = SubSystems.TryGet(out EvacuationSubSystem evacuation) ? evacuation.Phase : EvacPhase.Idle;
            reading.ShuttleHere = IsHere(shuttle);
            reading.ShuttleCalled = shuttle == EvacPhase.Called || secondsLeft <= DirectorTuning.LastStretch;
            return reading;
        }

        /// <summary>From the dock on. One flying back after a recall is neither here nor coming.</summary>
        public static bool IsHere(EvacPhase shuttle) => shuttle is EvacPhase.Docked or EvacPhase.InTransit or EvacPhase.Arrived;

        /// <summary>What is left of the round timer, as the round loop counts it.</summary>
        public static float SecondsLeft(RoundSubSystem rounds, int roundLengthMinutes) =>
            rounds.Holds.TimeLimitHeld ? float.PositiveInfinity : (roundLengthMinutes * 60) - rounds.CurrentTimerSeconds;

        private void GatherCrew()
        {
            _before.Clear();
            _before.AddRange(_crew);
            _crew.Clear();
            _jobs.Clear();
            if (!SubSystems.TryGet(out RoleSubSystem roles) || !SubSystems.TryGet(out EntitySubSystem entities))
            {
                return;
            }

            foreach (Entity entity in entities.SpawnedPlayers)
            {
                if (entity == null || !entity.HasMind || !roles.TryGetCrewJob(entity.Mind.player.Value, out string job)
                    || !entity.TryGetComponent(out HumanHealthController health) || health.Snapshot.State == HealthState.Dead)
                {
                    continue;
                }

                _crew.Add(health);
                _jobs[job] = _jobs.GetValueOrDefault(job) + 1;
            }
        }

        /// <summary>A crew body that was alive a step ago and is dead or gone now. One whose mind only left it isn't.</summary>
        private void NoteDeaths(float now)
        {
            foreach (HumanHealthController body in _before)
            {
                if (body == null || !body.IsSpawned || body.Snapshot.State == HealthState.Dead)
                {
                    _deaths.Add(now);
                }
            }

            _deaths.RemoveAll(at => now - at >= DirectorTuning.DeathFade);
            _deathAges.Clear();
            foreach (float at in _deaths)
            {
                _deathAges.Add(now - at);
            }
        }

        private void ReadHealth(ref StationReading reading)
        {
            AtmosSimulation air = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Simulation : null;
            foreach (HumanHealthController body in _crew)
            {
                switch (body.Snapshot.State)
                {
                    case HealthState.Critical:
                    case HealthState.CardiacArrest:
                        reading.Critical++;
                        break;
                    case HealthState.Downed:
                        reading.Downed++;
                        break;
                }

                if (AirHazard.TileIsDangerous(air, TileMaps.TileUnder(body.transform.position), withMargin: false))
                {
                    reading.InDangerousAir++;
                }
            }
        }

        private int CountHostiles()
        {
            int near = 0;
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (npc != null && !npc.IsDead && npc.Profile != null && npc.Profile.Temperament == NpcTemperament.Hostile
                    && IsNearCrew(npc.transform.position))
                {
                    near++;
                }
            }

            return near;
        }

        private bool IsNearCrew(Vector3 position)
        {
            foreach (HumanHealthController body in _crew)
            {
                Vector3 apart = body.transform.position - position;
                apart.y = 0f;
                if (apart.sqrMagnitude <= DirectorTuning.HostileRange * DirectorTuning.HostileRange)
                {
                    return true;
                }
            }

            return false;
        }

        private int CountUnpowered()
        {
            _unpowered.Clear();
            if (!SubSystems.TryGet(out AreaSubSystem areas))
            {
                return 0;
            }

            foreach (AreaRecord room in areas.GetAllAreas())
            {
                if (room.Apc != null && !room.NeedsNoPower && !string.IsNullOrEmpty(room.ParentTag) && !areas.IsAreaEquipmentPowered(room.Id))
                {
                    _unpowered.Add(room.ParentTag);
                }
            }

            return _unpowered.Count;
        }

        private static bool AnyNukeArmed()
        {
            foreach (Nuke nuke in SceneRegistry<Nuke>.All)
            {
                if (nuke != null && nuke.State.Armed)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AnyEngineFailing()
        {
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
            {
                if (crystal != null && crystal.Status >= SupermatterStatus.Danger)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
