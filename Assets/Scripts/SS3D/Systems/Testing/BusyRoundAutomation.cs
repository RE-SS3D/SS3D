using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The busy round's steps (Testing/performance/busy_round.py): a client plays a round's worth of things one at a time, a
    /// mark before each, while it and the server keep every frame (<see cref="BusyRoundRecorder"/>). A label and how long to
    /// wait after it come first in every step that has them.
    /// <list type="bullet">
    /// <item><c>busy_record folder name</c>, both: from here on every frame is kept; the name is the client's ckey.</item>
    /// <item><c>busy_mark label</c>: what the frames from here on belong to.</item>
    /// <item><c>busy_console label seconds line</c>: runs the console line.</item>
    /// <item><c>busy_walk label seconds</c>: runs with real key presses to the station's farthest tile, there or for that long
    /// at most. The server finds the way before the mark.</item>
    /// <item><c>busy_ask label seconds request</c>: the server does it (<see cref="BusyRoundServer"/>): lockers, walls, a
    /// machine's panel, a gun in hand.</item>
    /// <item><c>busy_shoot label seconds</c>: fires the rifle in hand, in bursts, at the spot where the fight is.</item>
    /// <item><c>busy_key label seconds key</c>: one key press.</item>
    /// <item><c>busy_storage label seconds open|close</c>: every bag the body wears.</item>
    /// <item><c>busy_order what</c>: what the crowd does from here on, <c>stand</c>, <c>wander</c> or <c>fight</c>.</item>
    /// <item><c>busy_capture name|off</c>: a Profiler capture from here on, <c>name.raw</c> in the run's folder (a development
    /// player; the frames meanwhile include its cost).</item>
    /// <item><c>busy_save</c>: writes the frames and lets everyone else stop.</item>
    /// <item><c>busy_serve</c>, the server: answers requests until the client has saved, then saves too.</item>
    /// <item><c>busy_crowd folder name fps</c>, the other clients: follow the orders until the end.</item>
    /// </list>
    /// </summary>
    public sealed class BusyRoundAutomation : IRemoteProofSteps
    {
        private const string Quiet = "-";

        private BusyRoundRecorder _recorder;
        private BusyRoundMail _mail;
        private CommandsController _console;

        public bool Handles(string opcode) =>
            opcode is "busy_record" or "busy_mark" or "busy_console" or "busy_walk" or "busy_ask" or "busy_shoot" or "busy_key"
                or "busy_storage" or "busy_order" or "busy_capture" or "busy_save" or "busy_serve" or "busy_crowd";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (opcode == "busy_crowd")
            {
                yield return Crowd(new BusyRoundMail(args[0], args[1]), int.Parse(args[2], CultureInfo.InvariantCulture), timeoutSeconds);
                yield break;
            }

            if (opcode == "busy_record")
            {
                _recorder = new BusyRoundRecorder(args[0], args[1] == "server" ? "server" : "client");
                _mail = new BusyRoundMail(args[0], args[1]);
                // Automation asks for whole stack traces of warnings, ~7 ms a line; players don't have them.
                UnityEngine.Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.ScriptOnly);
                yield break;
            }

            if (_recorder == null)
                throw new InvalidOperationException($"{opcode} before busy_record");

            switch (opcode)
            {
                case "busy_mark":
                    _recorder.Mark(string.Join(" ", args));
                    break;
                case "busy_capture":
                    if (args[0] == "off")
                        PerfWindows.EndCapture();
                    else if (!PerfWindows.BeginCapture(_recorder.Folder + "/", args[0] + ".raw"))
                        throw new InvalidOperationException("busy_capture needs a development player");
                    break;
                case "busy_order":
                    _mail.Order(args[0]);
                    break;
                case "busy_serve":
                    yield return new BusyRoundServer(_mail).Serve();
                    _recorder.Save();
                    break;
                case "busy_save":
                    _recorder.Save();
                    _mail.Finish();
                    break;
                default:
                    yield return Act(opcode, args[0], Seconds(args[1]), args.Skip(2).ToArray(), timeoutSeconds);
                    break;
            }
        }

        private static float Seconds(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private IEnumerator Act(string opcode, string label, float seconds, string[] rest, float timeoutSeconds)
        {
            BusyRoundBody body = new(_mail, _recorder.Mark, timeoutSeconds);
            if (opcode == "busy_walk")
            {
                _recorder.Mark(Quiet);
                yield return body.Walk("route", label, seconds, () => false);
                yield break;
            }

            _recorder.Mark(label);
            switch (opcode)
            {
                case "busy_console":
                    RunConsole(string.Join(" ", rest));
                    break;
                case "busy_ask":
                    yield return _mail.Request(string.Join(" ", rest), timeoutSeconds, KeepAnswer);
                    break;
                case "busy_key":
                    yield return body.Press((Key)Enum.Parse(typeof(Key), rest[0]));
                    break;
                case "busy_storage":
                    SetBags(rest[0] == "open");
                    break;
                case "busy_shoot":
                    yield return body.Shoot(OwnAhead(), seconds, () => false);
                    yield break;
                default:
                    throw new InvalidOperationException($"BusyRoundAutomation has no step {opcode}");
            }

            yield return new WaitForSecondsRealtime(seconds);
        }

        /// <summary>In the report, so a refused command isn't read as an action that cost nothing.</summary>
        private void KeepAnswer(string answer)
        {
            if (answer.Length > 0)
                _recorder.Mark("#answer " + answer.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));
        }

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

        private static Vector3 OwnAhead() =>
            BusyRoundBody.TryGetOwn(out Entity own)
                ? own.transform.position + (own.transform.forward * 2f)
                : throw new InvalidOperationException("busy_shoot: no body");

        private void SetBags(bool open)
        {
            if (!BusyRoundBody.TryGetOwn(out Entity own))
                throw new InvalidOperationException("busy_storage: no body");

            HumanInventory inventory = own.GetComponent<HumanInventory>();
            List<string> bags = new();
            foreach (Item item in inventory.Containers.SelectMany(container => container.Items).ToList())
            {
                if (!ItemStorage.TryGetStorageOn(item, out AttachedContainer storage))
                    continue;

                // What the HUD's open button and a panel's close button send.
                if (open)
                    inventory.containerViewer.CmdShowContainerUI(storage);
                else
                    inventory.containerViewer.CmdContainerClose(storage);
                bags.Add(item.Name);
            }

            KeepAnswer("bags: " + string.Join(", ", bags));
        }

        // --- The crowd ---

        private static IEnumerator Crowd(BusyRoundMail mail, int fps, float timeoutSeconds)
        {
            // All on one machine: at the full rate they would take the cores the watched client and the server need.
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = fps;
            BusyRoundBody body = new(mail, _ => { }, timeoutSeconds);
            yield return mail.Request("unhurt", timeoutSeconds);
            while (!mail.Finished)
            {
                string order = mail.CurrentOrder();
                bool Stop() => mail.Finished || mail.CurrentOrder() != order;
                if (!BusyRoundBody.TryGetOwn(out Entity _) || order is not ("wander" or "fight"))
                {
                    yield return new WaitForSecondsRealtime(0.2f);
                    continue;
                }

                if (order == "wander")
                {
                    yield return body.Walk("wander", Quiet, float.MaxValue, Stop);
                    continue;
                }

                yield return mail.Request("arm", timeoutSeconds);
                string[] middle = null;
                yield return mail.Request("fight", timeoutSeconds, spot => middle = spot.Split(','));
                yield return new WaitForSecondsRealtime(1f);
                if (middle.Length < 2)
                    continue;
                yield return body.Shoot(new Vector3(Seconds(middle[0]), 0f, Seconds(middle[1])), float.MaxValue, Stop);
                if (BusyRoundBody.TryGetOwn(out Entity _))
                    yield return mail.Request("disarm", timeoutSeconds);
            }
        }
    }
}
