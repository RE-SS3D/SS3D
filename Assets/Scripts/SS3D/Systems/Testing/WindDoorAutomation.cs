#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Screens;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:wind-door: a remote client stands in a vacuum room, runs at a shut airlock, and the server
    /// opens it on a pressurised room, so the draught blows straight at the running owner (playtest 2026-12-14: the owner
    /// snapped about instead of being pushed back smoothly).
    /// <list type="bullet">
    /// <item><c>run_wind_door label</c>, the client: asks to be placed, waits for the host's go, then runs at the door
    /// while it records its root each frame and how far each reconcile moved it.</item>
    /// <item><c>check_wind_door label calm|breach</c>, the host: places the walker on the far side of the testroom's
    /// airlock, closes it, and for <c>breach</c> holes that room to space and waits for vacuum; then says go, holds the door
    /// open and judges the client's file. A reconcile that moves the owner more than <see cref="MaxCorrection"/> is the
    /// teleport the player sees.</item>
    /// </list>
    /// </summary>
    public static class WindDoorAutomation
    {
        /// <summary>The walker's aim pitch, all through: how the server knows which body runs (degrees).</summary>
        private const float WalkerPitch = -29f;

        /// <summary>The walker asks to be placed with this aim yaw (degrees).</summary>
        private const float PlaceMeYaw = -1000f;

        /// <summary>How far from the door's plane the walker starts, on the vacuum side (metres).</summary>
        private const float StartMetres = 2.2f;

        /// <summary>How long the client holds W with the run on (seconds).</summary>
        private const float RunSeconds = 5f;

        /// <summary>How long after the go the server opens the door: the client is already running into it (seconds).</summary>
        private const float OpenDelaySeconds = 0.6f;

        /// <summary>How long after the pry the airlock opens in the firelock run (seconds).</summary>
        private const float FirelockToAirlockSeconds = 0.4f;

        /// <summary>The heat refilled air is put in at (kelvin).</summary>
        private const float RoomKelvin = 293.15f;

        /// <summary>The vacuum side counts as drained under this (kPa).</summary>
        private const float VacuumKpa = 5f;

        /// <summary>The pressurised side must hold at least this when the door opens (kPa).</summary>
        private const float PressurisedKpa = 60f;

        /// <summary>A correction under this is noise, not one a player could see (metres).</summary>
        private const float VisibleCorrection = 0.01f;

        /// <summary>The most the drawn body may move in one frame: a run is 15 cm at 30 fps (metres).</summary>
        private const float MaxFrameStep = 0.25f;

        /// <summary>The most one reconcile may move the owner: more is a visible teleport (metres).</summary>
        private const float MaxCorrection = 0.25f;

        private static readonly List<(float Time, float Metres)> Corrections = new();

        /// <summary>Host: the side of the door the walker runs from, the one holed to space.</summary>
        private static Vector3? VacuumSide;
        private static Transform Measured;
        private static Vector3 BeforeReconcile;
        private static bool Subscribed;

        /// <summary>Host: each run's failure, kept so every run is measured before <c>assert_wind_door</c> fails on them.</summary>
        private static readonly List<string> Failures = new();

        public static bool Handles(string opcode) => opcode is "run_wind_door" or "check_wind_door" or "assert_wind_door";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "run_wind_door" => RunAt(args[0], timeoutSeconds),
            "check_wind_door" => Check(args[0], args[1], timeoutSeconds),
            "assert_wind_door" => AssertClean(),
            _ => throw new InvalidOperationException($"WindDoorAutomation has no step {opcode}"),
        };

        private static IEnumerator AssertClean()
        {
            string failures = string.Join(" | ", Failures);
            Failures.Clear();
            if (failures.Length > 0)
            {
                throw new InvalidOperationException(failures);
            }

            yield break;
        }

        private static string ResultFile(string label) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"wind-door-{label}.csv");

        private static string GoFile(string label) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"wind-door-{label}.go");

        /// <summary>Client: asks to be placed, waits for the go, and runs at the door ahead.</summary>
        private static IEnumerator RunAt(string label, float timeoutSeconds)
        {
            Entity own = OwnBody();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            HumanoidController controller = own.GetComponent<HumanoidController>();
            Ragdoll ragdoll = own.GetComponentInChildren<Ragdoll>();
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            CameraFollow follow = camera != null ? camera.GetComponent<CameraFollow>() : null;
            bool wasFollowing = follow != null && follow.enabled;
            if (follow != null)
            {
                follow.enabled = false;
            }

            Keyboard keyboard = null;
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            try
            {
                // The first reconcile after the spawn can still move the body: start from where it rests.
                float start = Time.time;
                Vector3 before = own.transform.position;
                float stillSince = Time.time;
                while (Time.time - stillSince < 0.5f)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_wind_door {label}: the walker never stood still");
                    }

                    yield return null;
                    if (Flat(own.transform.position - before).magnitude > 0.01f)
                    {
                        (before, stillSince) = (own.transform.position, Time.time);
                    }
                }

                body.SubmitAim(PlaceMeYaw, WalkerPitch);
                while (Flat(own.transform.position - before).magnitude < 0.5f)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_wind_door {label}: the server never placed the walker");
                    }

                    yield return new WaitForEndOfFrame();
                }

                body.SubmitAim(0f, WalkerPitch);
                while (!File.Exists(GoFile(label)))
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_wind_door {label}: the host never said go");
                    }

                    yield return null;
                }

                string[] placed = File.ReadAllText(GoFile(label)).Split(',');
                Vector3 spot = new(
                    float.Parse(placed[0], System.Globalization.CultureInfo.InvariantCulture), 0f,
                    float.Parse(placed[1], System.Globalization.CultureInfo.InvariantCulture));
                while (Flat(own.transform.position - spot).sqrMagnitude > 0.3f * 0.3f)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_wind_door {label}: the walker never reached {spot}");
                    }

                    yield return null;
                }

                AirLockOpener door = NearestDoor(own.transform.position);
                Vector3 normal = Flat(door.transform.forward).normalized;
                Vector3 dir = Vector3.Dot(door.transform.position - own.transform.position, normal) >= 0f ? normal : -normal;
                Vector3 euler = camera.Rotation.eulerAngles;
                camera.Rotation = Quaternion.Euler(euler.x, Quaternion.LookRotation(dir).eulerAngles.y, 0f);
                yield return null;
                Debug.Log(FormattableString.Invariant(
                    $"[wind-door] {label}: running at {door.name} {door.transform.position} along {dir} from {own.transform.position}"));

                WatchReconciles(own.transform);
                List<string> frames = new();
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                if (!controller.IsRunning)
                {
                    // Caps Lock toggles the run: a press, then a release.
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.CapsLock));
                    yield return null;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                float t0 = Time.time;
                while (Time.time - t0 < RunSeconds)
                {
                    yield return new WaitForEndOfFrame();
                    Vector3 p = own.transform.position;
                    // Steers as a player does: at the gap until in it, then on past, so a draught's sideways part doesn't
                    // carry it into the frame.
                    bool outside = Vector3.Dot(p - door.transform.position, dir) < -0.4f;
                    Vector3 toAim = Flat(door.transform.position + dir * (outside ? 0.2f : 1.5f) - p);
                    if (toAim.sqrMagnitude > 0.04f && Vector3.Dot(toAim, dir) > 0f)
                    {
                        camera.Rotation = Quaternion.Euler(euler.x, Quaternion.LookRotation(toAim).eulerAngles.y, 0f);
                    }

                    float along = Vector3.Dot(p - door.transform.position, dir);
                    bool down = ragdoll != null && ragdoll.IsKnockedDown;
                    bool floating = body.Snapshot.IsFloating;
                    frames.Add(FormattableString.Invariant(
                        $"{Time.time - t0:F4},{p.x:F4},{p.y:F4},{p.z:F4},{along:F4},{(door.IsOpen ? 1 : 0)},{(down ? 1 : 0)},{(floating ? 1 : 0)}"));
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.CapsLock));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Measured = null;

                StringBuilder csv = new();
                csv.Append("# corrections=");
                csv.Append(string.Join(";", Corrections.Select(c => FormattableString.Invariant($"{c.Time - t0:F3}:{c.Metres:F4}"))));
                csv.Append('\n');
                foreach (string f in frames)
                {
                    csv.Append(f).Append('\n');
                }

                string path = ResultFile(label);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Written whole, then moved in: the host waits for the file and must never read half of one.
                File.WriteAllText(path + ".part", csv.ToString());
                File.Move(path + ".part", path);
            }
            finally
            {
                Measured = null;
                if (keyboard != null)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.RemoveDevice(keyboard);
                }

                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                if (follow != null)
                {
                    follow.enabled = wasFollowing;
                }
            }
        }

        /// <summary>Owner: from now, counts how far each reconcile and replay moves <paramref name="root"/>.</summary>
        private static void WatchReconciles(Transform root)
        {
            Corrections.Clear();
            Measured = root;
            if (Subscribed || InstanceFinder.PredictionManager == null)
            {
                return;
            }

            Subscribed = true;
            InstanceFinder.PredictionManager.OnPreReconcile += (_, _) =>
            {
                if (Measured != null)
                {
                    BeforeReconcile = Measured.position;
                }
            };
            InstanceFinder.PredictionManager.OnPostReconcile += (_, _) =>
            {
                if (Measured != null)
                {
                    Corrections.Add((Time.time, Vector3.Distance(BeforeReconcile, Measured.position)));
                }
            };
        }

        /// <summary>Host: places the walker beyond the door, sets up the draught, opens the door and judges the run.</summary>
        private static IEnumerator Check(string label, string mode, float timeoutSeconds)
        {
            if (mode is not ("calm" or "breach" or "firelock"))
            {
                throw new ArgumentException($"check_wind_door: no mode {mode}");
            }

            if (mode == "calm")
            {
                VacuumSide = null;
            }

            foreach (string stale in new[] { ResultFile(label), GoFile(label) })
            {
                if (File.Exists(stale))
                {
                    File.Delete(stale);
                }
            }

            float start = Time.time;
            HumanoidBodyStateMachine walker = null;
            while (walker == null || walker.AimYaw > PlaceMeYaw + 1f)
            {
                walker = FindWalker();
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_wind_door {label}: no walker asked to be placed");
                }

                yield return null;
            }

            AirLockOpener door = NearestDoor(walker.transform.position);
            Vector3 normal = Flat(door.transform.forward).normalized;
            // The walker spawns in the big room: the vacuum side is the other one.
            // Kept from the first run: by the next one the walker may stand on either side.
            VacuumSide ??= Vector3.Dot(door.transform.position - walker.transform.position, normal) >= 0f ? normal : -normal;
            Vector3 away = VacuumSide.Value;
            Vector3 spot = door.transform.position + away * StartMetres;
            spot.y = walker.transform.position.y;
            BodyMover.ServerTeleport(walker.gameObject, spot, Quaternion.LookRotation(-away));
            yield return new WaitForSeconds(0.5f);

            Firelock firelock = mode == "firelock" ? PlaceFirelock(door) : null;
            door.ServerCloseFromInteraction();
            while (door.IsOpen || door.PanelsInMotion)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_wind_door {label}: {door.name} never closed");
                }

                yield return null;
            }

            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileCoord vacuumSide = tiles.QueryService.WorldToTile(door.transform.position + away, tiles.CurrentMap.MapId);
            TileCoord airSide = tiles.QueryService.WorldToTile(door.transform.position - away, tiles.CurrentMap.MapId);
            if (mode != "calm")
            {
                RefillAirSide(simulation, door.transform.position, away);
                // A floor hole in the vacuum room's corner, off the walker's line so it isn't sucked out.
                Vector3 side = Vector3.Cross(Vector3.up, away).normalized;
                Vector3 hole = tiles.QueryService.TileToWorld(tiles.QueryService.WorldToTile(door.transform.position + away * 3f + side * 2f, tiles.CurrentMap.MapId));
                tiles.Construction.TryClearTile(hole, TileLayer.Turf, Direction.North);
                tiles.Construction.TryClearTile(hole, TileLayer.Plenum, Direction.North);
                Debug.Log($"[wind-door] {label}: holed {hole}");
                while (simulation.GetCellPressure(vacuumSide) > VacuumKpa)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"check_wind_door {label}: the vacuum side never drained ({simulation.GetCellPressure(vacuumSide):F1} kPa)");
                    }

                    yield return new WaitForSeconds(0.2f);
                }
            }

            // Draining the room blows the walker towards the hole: put it back in line with the door.
            BodyMover.ServerTeleport(walker.gameObject, spot, Quaternion.LookRotation(-away));
            yield return new WaitForSeconds(0.5f);
            float airKpa = simulation.GetCellPressure(airSide);
            float vacKpa = simulation.GetCellPressure(vacuumSide);
            Debug.Log(FormattableString.Invariant($"[wind-door] {label}: {mode}, air side {airKpa:F1} kPa, walker side {vacKpa:F1} kPa"));
            if (mode != "calm" && airKpa < PressurisedKpa)
            {
                throw new InvalidOperationException($"check_wind_door {label}: the air side holds only {airKpa:F1} kPa");
            }

            while (firelock != null && firelock.IsOpen)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_wind_door {label}: the firelock never rose on the vacuum");
                }

                yield return new WaitForSeconds(0.2f);
            }

            // Where the walker stands: a lagged client sees the go before the server's placement reaches it.
            Vector3 placed = walker.transform.position;
            File.WriteAllText(GoFile(label), FormattableString.Invariant($"{placed.x:R},{placed.z:R}"));
            yield return new WaitForSeconds(OpenDelaySeconds);
            // A crowbar on the shutter while the walker runs at it, then the airlock behind it opens.
            if (firelock != null && !firelock.ServerPry(walker.GetComponent<Entity>()))
            {
                throw new InvalidOperationException($"check_wind_door {label}: the firelock wouldn't pry");
            }

            if (firelock != null)
            {
                // The airlock only opens once the shutter is down: the walker presses on the airlock's leaves first.
                yield return new WaitForSeconds(FirelockToAirlockSeconds);
            }

            door.ServerDebugHoldOpen();
            float opened = Time.time;
            HumanoidLivingController living = walker.GetComponent<HumanoidLivingController>();
            Ragdoll ragdoll = walker.GetComponentInChildren<Ragdoll>();
            List<string> server = new();
            while (!File.Exists(ResultFile(label)))
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_wind_door {label}: the client's file never came");
                }

                if (living != null && Time.time - opened < RunSeconds + 1f)
                {
                    Vector3 root = living.ServerRoot;
                    Vector3 wind = ragdoll != null ? ragdoll.ServerWindTarget : Vector3.zero;
                    float kpa = simulation.GetCellPressure(tiles.QueryService.WorldToTile(root, tiles.CurrentMap.MapId));
                    string shutter = firelock == null ? "-" : firelock.IsOpen ? "down" : "up";
                    server.Add(FormattableString.Invariant($"{Time.time - opened:F3},{root.x:F3},{root.z:F3},{wind.x:F2},{wind.z:F2},{kpa:F1},{shutter}"));
                }

                yield return null;
            }

            File.WriteAllLines(Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"wind-door-{label}-server.csv"), server);
            Judge(label, mode, File.ReadAllLines(ResultFile(label)));
        }

        private static void Judge(string label, string mode, string[] lines)
        {
            List<(float Time, float Metres)> corrections = lines[0]["# corrections=".Length..]
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Split(':'))
                .Select(c => (float.Parse(c[0], CultureInfo.InvariantCulture), float.Parse(c[1], CultureInfo.InvariantCulture)))
                .ToList();
            List<float[]> frames = lines.Skip(1).Where(l => l.Length > 0)
                .Select(l => l.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()).ToList();
            float worstStep = 0f;
            float worstAt = 0f;
            for (int i = 1; i < frames.Count; i++)
            {
                float step = new Vector2(frames[i][1] - frames[i - 1][1], frames[i][3] - frames[i - 1][3]).magnitude;
                if (step > worstStep)
                {
                    (worstStep, worstAt) = (step, frames[i][0]);
                }
            }

            int visible = corrections.Count(c => c.Metres >= VisibleCorrection);
            (float Time, float Metres) worst = corrections.Count > 0 ? corrections.OrderByDescending(c => c.Metres).First() : (0f, 0f);
            bool knocked = frames.Any(f => f[6] > 0.5f);
            float end = frames.Count > 0 ? frames[^1][4] : float.NaN;
            string summary = FormattableString.Invariant(
                $"{corrections.Count} reconciles, {visible} moved it ≥1 cm, worst {worst.Metres * 100f:F0} cm at {worst.Time:F2} s, worst frame step {worstStep * 100f:F0} cm at {worstAt:F2} s, knocked down {knocked}, ended {end:F2} m from the door plane");
            Debug.Log($"[wind-door] {label}: {summary}");
            if (worst.Metres > MaxCorrection)
            {
                Failures.Add($"check_wind_door {label}: the owner was snapped: {summary}");
            }

            if (worstStep > MaxFrameStep)
            {
                Failures.Add($"check_wind_door {label}: the drawn body jumped: {summary}");
            }

            // Running in against the draught braces the body: it gets through, on its feet (AtmosWind.BracedPush).
            if (mode != "calm" && (knocked || end < 0.5f))
            {
                Failures.Add($"check_wind_door {label}: a runner braced into the draught didn't get in on its feet: {summary}");
            }
        }

        /// <summary>Host: tops every cell on the door's air side back up to station air at room heat, after an earlier run drained it.</summary>
        private static void RefillAirSide(AtmosSimulation simulation, Vector3 door, Vector3 away)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            AtmosLedgerSite cells = SubSystems.Get<AtmosSubSystem>().LedgerSite;
            simulation.ForEachCell((coord, _) =>
            {
                if (Vector3.Dot(tiles.QueryService.TileToWorld(coord) - door, away) > -0.5f)
                {
                    return;
                }

                float o2 = AtmosConstants.StationOxygenMoles - simulation.GetMoles(coord, AtmosConstants.Oxygen);
                float n2 = AtmosConstants.StationNitrogenMoles - simulation.GetMoles(coord, AtmosConstants.Nitrogen);
                if (o2 > 0.01f)
                {
                    cells.GiveGasNow(coord, AtmosConstants.Oxygen, o2, RoomKelvin, MatterAccount.Admin);
                }

                if (n2 > 0.01f)
                {
                    cells.GiveGasNow(coord, AtmosConstants.Nitrogen, n2, RoomKelvin, MatterAccount.Admin);
                }
            });
        }

        /// <summary>Host: a firelock on the airlock's tile, as stations put them, unless one is there already.</summary>
        private static Firelock PlaceFirelock(AirLockOpener door)
        {
            Firelock existing = SceneRegistry<Firelock>.All.FirstOrDefault(f => Flat(f.transform.position - door.transform.position).magnitude < 0.3f);
            if (existing != null)
            {
                return existing;
            }

            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Direction facing = door.GetComponent<PlacedTileObject>().Direction;
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Firelock"), door.transform.position, facing, false, true);
            Firelock firelock = SceneRegistry<Firelock>.All.FirstOrDefault(f => Flat(f.transform.position - door.transform.position).magnitude < 0.3f);
            if (!placed.Success || firelock == null)
            {
                throw new InvalidOperationException($"wind-door: no firelock placed on {door.name} ({placed})");
            }

            return firelock;
        }

        private static AirLockOpener NearestDoor(Vector3 from)
        {
            AirLockOpener door = Physics.OverlapSphere(from, 20f, Physics.AllLayers, QueryTriggerInteraction.Collide)
                .Select(c => c.GetComponentInParent<AirLockOpener>())
                .Where(d => d != null)
                .Distinct()
                .OrderBy(d => Flat(d.transform.position - from).sqrMagnitude)
                .FirstOrDefault();
            if (door == null)
            {
                throw new InvalidOperationException($"wind-door: no airlock near {from}");
            }

            return door;
        }

        private static HumanoidBodyStateMachine FindWalker()
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && player.TryGetComponent(out HumanoidBodyStateMachine body) && Mathf.Abs(body.AimPitch - WalkerPitch) < 0.5f)
                {
                    return body;
                }
            }

            return null;
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("No owned body");
            }

            return entity;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
