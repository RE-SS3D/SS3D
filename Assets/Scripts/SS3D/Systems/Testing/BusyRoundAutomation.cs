using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The busy round's steps (Testing/performance/busy_round.py): a client plays a round's worth of things one at a time, a
    /// mark before each, while it and the server keep every frame (<see cref="BusyRoundRecorder"/>).
    /// <list type="bullet">
    /// <item><c>busy_record folder name</c>, both: from here on every frame is kept.</item>
    /// <item><c>busy_mark label</c>, the client: what the frames from here on belong to.</item>
    /// <item><c>busy_console label seconds line</c>, the client: marks, runs the console line, and waits.</item>
    /// <item><c>busy_walk label seconds</c>, the client: runs with real key presses to the station's farthest tile, there or
    /// for that long at most. The server finds the way before the mark.</item>
    /// <item><c>busy_away</c>, the client: the server moves it at least <see cref="AwayMetres"/> along the last walk, off
    /// whatever was just blown up.</item>
    /// <item><c>busy_lockers label seconds open|close</c>, the client: the server opens or shuts every locker near it.</item>
    /// <item><c>busy_serve</c>, the server: answers the client's requests until the client has saved, then saves too.</item>
    /// <item><c>busy_save</c>, the client.</item>
    /// </list>
    /// Requests are files in the run's folder: both processes are on one machine, and the game's network stays as it is.
    /// </summary>
    public sealed class BusyRoundAutomation : IRemoteProofSteps
    {
        private const string FinishedFile = "client.finished";
        private const float LockerMetres = 12f;
        private const float AwayMetres = 25f;
        /// <summary>A walker this close to a tile's middle heads for the next (metres).</summary>
        private const float ArriveMetres = 0.45f;
        /// <summary>No nearer the next tile for this long: something is in the way, and the server puts it past that (seconds).</summary>
        private const float StuckSeconds = 3f;

        private BusyRoundRecorder _recorder;
        private int _requests;
        private readonly List<Vector2Int> _lastRoute = new();
        private CommandsController _console;

        public bool Handles(string opcode) =>
            opcode is "busy_record" or "busy_mark" or "busy_console" or "busy_walk" or "busy_away" or "busy_lockers" or "busy_serve" or "busy_save";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (opcode == "busy_record")
            {
                _recorder = new BusyRoundRecorder(args[0], args[1]);
                yield break;
            }

            if (_recorder == null)
                throw new InvalidOperationException($"{opcode} before busy_record");

            switch (opcode)
            {
                case "busy_mark":
                    _recorder.Mark(string.Join(" ", args));
                    break;
                case "busy_console":
                    _recorder.Mark(args[0]);
                    RunConsole(string.Join(" ", args.Skip(2)));
                    yield return new WaitForSecondsRealtime(Seconds(args[1]));
                    break;
                case "busy_lockers":
                    _recorder.Mark(args[0]);
                    yield return Ask("lockers " + args[2], timeoutSeconds, _ => { });
                    yield return new WaitForSecondsRealtime(Seconds(args[1]));
                    break;
                case "busy_away":
                    _recorder.Mark("-");
                    yield return Ask("away", timeoutSeconds, _ => { });
                    break;
                case "busy_walk":
                    yield return Walk(args[0], Seconds(args[1]), timeoutSeconds);
                    break;
                case "busy_serve":
                    yield return Serve();
                    break;
                case "busy_save":
                    _recorder.Save();
                    File.WriteAllText(Path.Combine(_recorder.Folder, FinishedFile), string.Empty);
                    break;
                default:
                    throw new InvalidOperationException($"BusyRoundAutomation has no step {opcode}");
            }
        }

        private static float Seconds(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        /// <summary>In the report, so a refused command isn't read as an action that cost nothing.</summary>
        private void KeepAnswer(string answer) => _recorder.Mark("#answer " + answer.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));

        private void RunConsole(string line)
        {
            // The console goes with the game scene, and comes back with the next session.
            if (_console == null)
            {
                _console = SceneRegistry<CommandsController>.All.FirstOrDefault();
                if (_console == null)
                    throw new InvalidOperationException("No console to run a line on");
                _console.AnswerShown += KeepAnswer;
            }

            _console.ClientProcessCommand(line);
        }

        // --- Requests: "7.ask" holds one, "7.reply" its answer. ---

        private IEnumerator Ask(string request, float timeoutSeconds, Action<string> onReply)
        {
            string path = Path.Combine(_recorder.Folder, (++_requests).ToString(CultureInfo.InvariantCulture));
            Write(path + ".ask", request);
            float start = Time.realtimeSinceStartup;
            while (!File.Exists(path + ".reply"))
            {
                if (Time.realtimeSinceStartup - start > timeoutSeconds)
                    throw new TimeoutException($"The server never answered '{request}'");
                yield return null;
            }

            onReply(File.ReadAllText(path + ".reply"));
        }

        /// <summary>Whole or not there at all, for the process waiting on it.</summary>
        private static void Write(string path, string text)
        {
            File.WriteAllText(path + ".part", text);
            File.Move(path + ".part", path);
        }

        private IEnumerator Serve()
        {
            string finished = Path.Combine(_recorder.Folder, FinishedFile);
            while (!File.Exists(finished))
            {
                string path = Path.Combine(_recorder.Folder, (_requests + 1).ToString(CultureInfo.InvariantCulture));
                if (!File.Exists(path + ".ask"))
                {
                    yield return null;
                    continue;
                }

                _requests++;
                string[] request = File.ReadAllText(path + ".ask").Split(' ');
                string reply = string.Empty;
                Entity body = RemoteBody();
                switch (request[0])
                {
                    case "route":
                        yield return BusyRoundRoute.FindFarthest(body.transform.position, _lastRoute);
                        reply = string.Join(" ", _lastRoute.Select(cell => $"{cell.x},{cell.y}"));
                        break;
                    case "place":
                        Vector3 spot = new(Seconds(request[1]), body.transform.position.y, Seconds(request[2]));
                        BodyMover.ServerTeleport(body.gameObject, spot, body.transform.rotation);
                        break;
                    case "away":
                        Vector3 here = body.transform.position;
                        Vector2Int away = _lastRoute.First(cell => new Vector2(cell.x - here.x, cell.y - here.z).magnitude > AwayMetres);
                        BodyMover.ServerTeleport(body.gameObject, new Vector3(away.x, 0f, away.y), body.transform.rotation);
                        break;
                    case "lockers":
                        reply = SetLockers(body.transform.position, request[1] == "open").ToString(CultureInfo.InvariantCulture);
                        break;
                    default:
                        throw new InvalidOperationException($"busy_serve: unknown request {request[0]}");
                }

                Write(path + ".reply", reply);
            }

            _recorder.Save();
        }

        /// <summary>The body of the client that asks: the one whose name the runner gave admin rights to, the first in.</summary>
        private static Entity RemoteBody()
        {
            foreach (Entity entity in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (entity != null && entity.Owner.IsValid)
                    return entity;
            }

            throw new InvalidOperationException("busy_serve: no player's body");
        }

        private static int SetLockers(Vector3 around, bool open)
        {
            int changed = 0;
            IEnumerable<NetworkedOpenable> near = Physics.OverlapSphere(around, LockerMetres)
                .Select(part => part.GetComponentInParent<NetworkedOpenable>())
                .Where(found => found != null)
                .Distinct();
            foreach (NetworkedOpenable locker in near)
            {
                if (locker.IsOpen() == open)
                    continue;
                locker.SetOpenState(open);
                changed++;
            }

            return changed;
        }

        // --- The walk ---

        private IEnumerator Walk(string label, float seconds, float timeoutSeconds)
        {
            _recorder.Mark("-");
            string reply = null;
            yield return Ask("route", timeoutSeconds, text => reply = text);
            List<Vector3> route = reply.Split(' ').Select(cell => cell.Split(',')).Select(xz => new Vector3(Seconds(xz[0]), 0f, Seconds(xz[1]))).ToList();
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
                throw new InvalidOperationException("busy_walk: no body");

            HumanoidController controller = own.GetComponent<HumanoidController>();
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            int next = 0;
            int stuck = 0;
            float walked = 0f;
            try
            {
                if (!controller.IsRunning)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.CapsLock));
                    yield return null;
                    yield return null;
                }

                _recorder.Mark(label);
                float until = Time.realtimeSinceStartup + seconds;
                float nearest = float.MaxValue;
                float nearerAt = Time.realtimeSinceStartup;
                Vector3 before = own.transform.position;
                while (next < route.Count && Time.realtimeSinceStartup < until)
                {
                    walked += Flat(own.transform.position - before).magnitude;
                    before = own.transform.position;
                    Vector3 to = Flat(route[next] - own.transform.position);
                    if (to.magnitude < ArriveMetres)
                    {
                        next++;
                        (nearest, nearerAt) = (float.MaxValue, Time.realtimeSinceStartup);
                        continue;
                    }

                    if (to.magnitude < nearest - 0.05f)
                    {
                        (nearest, nearerAt) = (to.magnitude, Time.realtimeSinceStartup);
                    }
                    else if (Time.realtimeSinceStartup - nearerAt > StuckSeconds)
                    {
                        // The tile itself may be what blocks (a crate, a shut door): on to the one after it.
                        stuck++;
                        _recorder.Mark(FormattableString.Invariant($"#stuck before {route[next].x},{route[next].z}"));
                        next = Mathf.Min(next + 1, route.Count - 1);
                        string spot = FormattableString.Invariant($"place {route[next].x} {route[next].z}");
                        yield return Ask(spot, timeoutSeconds, _ => { });
                        next++;
                        (nearest, nearerAt) = (float.MaxValue, Time.realtimeSinceStartup);
                    }

                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(KeysFor(to)));
                    yield return null;
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
            }

            _recorder.Mark(FormattableString.Invariant($"#walked {walked:F0} m, {next} of {route.Count} tiles, stuck {stuck} times"));
        }

        /// <summary>The one or two movement keys whose way is nearest <paramref name="to"/>, as the camera stands now.</summary>
        private static Key[] KeysFor(Vector3 to)
        {
            float angle = Mathf.DeltaAngle(WalkLineFinder.KeyYaw(), Quaternion.LookRotation(to).eulerAngles.y);
            return ((Mathf.RoundToInt(angle / 45f) + 8) % 8) switch
            {
                0 => new[] { Key.W },
                1 => new[] { Key.W, Key.D },
                2 => new[] { Key.D },
                3 => new[] { Key.S, Key.D },
                4 => new[] { Key.S },
                5 => new[] { Key.S, Key.A },
                6 => new[] { Key.A },
                _ => new[] { Key.W, Key.A },
            };
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
