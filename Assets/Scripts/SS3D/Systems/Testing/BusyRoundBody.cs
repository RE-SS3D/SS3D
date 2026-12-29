using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Plays this client's own body in the busy round with a keyboard and mouse of its own: key presses go through the game's
    /// input as a player's do, and none reach the desktop.
    /// </summary>
    public sealed class BusyRoundBody
    {
        /// <summary>A walker this close to a tile's middle heads for the next (metres).</summary>
        private const float ArriveMetres = 0.45f;
        /// <summary>No nearer the next tile for this long: something is in the way, and the server puts it past that (seconds).</summary>
        private const float StuckSeconds = 3f;
        /// <summary>A trigger held this long, then let go for the pause: an empty gun reloads on the next pull (seconds).</summary>
        private const float BurstSeconds = 1.2f;
        private const float PauseSeconds = 0.3f;
        private const float AimHeight = 1.1f;

        private readonly BusyRoundMail _mail;
        private readonly Action<string> _note;
        private readonly float _timeout;

        /// <param name="note">Takes the marks and what happened on the way.</param>
        public BusyRoundBody(BusyRoundMail mail, Action<string> note, float timeoutSeconds)
        {
            _mail = mail;
            _note = note;
            _timeout = timeoutSeconds;
        }

        public static bool TryGetOwn(out Entity own)
        {
            own = null;
            return InstanceFinder.ClientManager != null && SubSystems.TryGet(out EntitySubSystem bodies)
                && bodies.TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out own) && own != null;
        }

        /// <summary>
        /// Runs <paramref name="request"/>'s route ("route" to the station's farthest tile, "wander" somewhere nearer) until there,
        /// for <paramref name="seconds"/>, or until <paramref name="stop"/>. Notes <paramref name="label"/> as it sets off.
        /// </summary>
        public IEnumerator Walk(string request, string label, float seconds, Func<bool> stop)
        {
            string reply = null;
            yield return _mail.Request(request, _timeout, text => reply = text);
            if (reply.Length == 0)
            {
                _note("#no way to walk");
                yield return new WaitForSecondsRealtime(1f);
                yield break;
            }

            List<Vector3> route = reply.Split(' ').Select(cell => cell.Split(',')).Select(xz => new Vector3(Number(xz[0]), 0f, Number(xz[1]))).ToList();
            if (!TryGetOwn(out Entity own))
                yield break;

            using Devices devices = new();
            if (!own.GetComponent<HumanoidController>().IsRunning)
            {
                devices.Press(Key.CapsLock);
                yield return null;
                yield return null;
            }

            _note(label);
            int next = 0;
            int stuck = 0;
            float walked = 0f;
            float until = Time.realtimeSinceStartup + seconds;
            float nearest = float.MaxValue;
            float nearerAt = Time.realtimeSinceStartup;
            Vector3 before = own.transform.position;
            while (own != null && next < route.Count && Time.realtimeSinceStartup < until && !stop())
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
                    _note(FormattableString.Invariant($"#stuck before {route[next].x},{route[next].z}"));
                    next = Mathf.Min(next + 1, route.Count - 1);
                    yield return _mail.Request(FormattableString.Invariant($"place {route[next].x} {route[next].z}"), _timeout);
                    next++;
                    (nearest, nearerAt) = (float.MaxValue, Time.realtimeSinceStartup);
                }

                devices.Press(KeysFor(to));
                yield return null;
            }

            _note(FormattableString.Invariant($"#walked {walked:F0} m, {next} of {route.Count} tiles, stuck {stuck} times"));
        }

        /// <summary>Fires the held rifle in bursts at whatever stands at <paramref name="target"/>, reloading as it runs dry.</summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0018:Hang UI on the world through ScreenProjector", Justification = "Aims a test mouse; places no UI.")]
        public IEnumerator Shoot(Vector3 target, float seconds, Func<bool> stop)
        {
            if (!TryGetOwn(out Entity own))
                yield break;

            InteractionController controller = own.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
                controller.RequestToggleIntent();

            using Devices devices = new();
            float start = Time.realtimeSinceStartup;
            bool aimed = false;
            while (own != null && Time.realtimeSinceStartup - start < seconds && !stop())
            {
                float turn = (Time.realtimeSinceStartup - start) % (BurstSeconds + PauseSeconds);
                Vector2 at = Camera.main != null
                    ? Camera.main.WorldToScreenPoint(new Vector3(target.x, own.transform.position.y + AimHeight, target.z))
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.6f);
                aimed |= controller.IsAimingGun;
                devices.Point(at, right: true, left: controller.IsAimingGun && turn < BurstSeconds);
                yield return null;
            }

            _note(aimed ? "#shot" : "#never got to aim");
        }

        public IEnumerator Press(Key key)
        {
            using Devices devices = new();
            devices.Press(key);
            yield return null;
            yield return null;
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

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

        /// <summary>A keyboard and a mouse the game listens to without focus, let go and gone when disposed.</summary>
        private sealed class Devices : IDisposable
        {
            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly Keyboard _keyboard;
            private readonly Mouse _mouse;

            public Devices()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                _keyboard = InputSystem.AddDevice<Keyboard>();
                _mouse = InputSystem.AddDevice<Mouse>();
            }

            public void Press(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

            public void Point(Vector2 at, bool right, bool left) =>
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = at }.WithButton(MouseButton.Right, right).WithButton(MouseButton.Left, left));

            public void Dispose()
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                InputSystem.RemoveDevice(_keyboard);
                InputSystem.RemoveDevice(_mouse);
                InputSystem.settings.backgroundBehavior = _background;
            }
        }
    }
}
