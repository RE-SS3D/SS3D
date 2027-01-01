using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>
    /// A testing menu, in the editor and development builds: hold the middle mouse button still over a body for a moment and a
    /// list of things to do to it opens at the cursor. Each entry runs a console command on that body, so the server checks the
    /// caller's role as for any admin command. Moving the mouse while holding turns the camera as before. A click elsewhere or
    /// Escape closes it. Creates itself when Play starts; nothing in a scene holds it.
    /// </summary>
    [ProcessScoped("debug UI host built once per process")]
    public sealed class EntityDebugMenu : MonoBehaviour
    {
        private const float HoldSeconds = 0.35f;
        /// <summary>The cursor may stray this far while held, pixels; further is a camera turn.</summary>
        private const float HoldSlop = 8f;
        private const float Width = 150f;
        private const float RowHeight = 26f;

        private readonly List<(string Label, string Command)> _entries = new();
        private Entity _pressed;
        private Vector2 _pressPosition;
        private float _pressedAt;
        private Entity _target;
        private Rect _area;
        private IInputHandle[] _suppressed = Array.Empty<IInputHandle>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (!UnityEngine.Debug.isDebugBuild || UnityEngine.Application.isBatchMode)
            {
                return;
            }

            GameObject menu = new(nameof(EntityDebugMenu));
            SessionScope.KeepAcrossScenes(menu, typeof(EntityDebugMenu));
            menu.AddComponent<EntityDebugMenu>();
        }

        private void OnDisable() => Close();

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            Vector2 cursor = mouse.position.ReadValue();
            if (_suppressed.Length > 0)
            {
                bool pressedElsewhere = (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame
                    || mouse.middleButton.wasPressedThisFrame) && !_area.Contains(ToGui(cursor));
                bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
                if (_target == null || pressedElsewhere || escape)
                {
                    Close();
                }

                return;
            }

            if (mouse.middleButton.wasPressedThisFrame)
            {
                _pressed = EntityUnder(cursor);
                _pressPosition = cursor;
                _pressedAt = Time.unscaledTime;
            }

            if (_pressed == null)
            {
                return;
            }

            if (!mouse.middleButton.isPressed || (cursor - _pressPosition).magnitude > HoldSlop)
            {
                _pressed = null;
                return;
            }

            if (Time.unscaledTime - _pressedAt >= HoldSeconds)
            {
                Open(_pressed, cursor);
                _pressed = null;
            }
        }

        private void OnGUI()
        {
            if (_target == null || _suppressed.Length == 0)
            {
                return;
            }

            // Twice: the skin's box alone shows too much of the station through it.
            GUI.Box(_area, GUIContent.none);
            GUI.Box(_area, GUIContent.none);
            GUILayout.BeginArea(_area);
            GUILayout.Label(_target.name.Replace("(Clone)", string.Empty), GUILayout.Height(RowHeight - 4f));
            string chosen = null;
            foreach ((string label, string command) in _entries)
            {
                if (GUILayout.Button(label, GUILayout.Height(RowHeight - 4f)))
                {
                    chosen = command;
                }
            }

            GUILayout.EndArea();
            if (chosen != null)
            {
                Run($"{chosen} {CommandResolver.ObjectIdPrefix}{_target.ObjectId}");
                Close();
            }
        }

        private void Open(Entity target, Vector2 cursor)
        {
            _entries.Clear();
            bool hasHealth = target.TryGetComponent(out HumanHealthController _);
            if (hasHealth)
            {
                _entries.Add(("Heal", "heal"));
                _entries.Add(("Downed", "down"));
            }

            if (target.TryGetComponent(out Ragdoll ragdoll))
            {
                _entries.Add((ragdoll.IsKnockedDown ? "Get up" : "Knock down", "ragdoll"));
            }

            _entries.Add(("Take control", "control"));
            if (!target.IsGhost)
            {
                // Any body, a person's, a creature's or a bot's (Entity.TryServerGib); a dead one can still be gibbed or dusted.
                _entries.Add(("Dead", "kill"));
                _entries.Add(("Gib", "gib"));
                _entries.Add(("Explode", "explode"));
                _entries.Add(("Dust", "dust"));
            }

            _target = target;

            float height = (_entries.Count + 1) * RowHeight;
            Vector2 at = ToGui(cursor);
            _area = new Rect(Mathf.Clamp(at.x, 0f, Screen.width - Width), Mathf.Clamp(at.y, 0f, Screen.height - height), Width, height);

            // While it is open, clicks belong to the menu: no interaction, camera turn or game menu under it.
            InputSubSystem inputs = SubSystems.Get<InputSubSystem>();
            _suppressed = new[]
            {
                inputs.SuppressMap(inputs.Inputs.Interactions.Get()),
                inputs.SuppressMap(inputs.Inputs.Camera.Get()),
                inputs.SuppressBinding("<Keyboard>/escape"),
            };
        }

        private void Close()
        {
            foreach (IInputHandle handle in _suppressed)
            {
                handle.Dispose();
            }

            _suppressed = Array.Empty<IInputHandle>();
            _target = null;
            _pressed = null;
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Debug menu: finds the local console once per command (TECH_DEBT 1.12).")]
        private static void Run(string line)
        {
            CommandsController console = FindFirstObjectByType<CommandsController>();
            if (console != null)
            {
                console.ClientProcessCommand(line);
            }
        }

        /// <summary>The body under the cursor: the highlighted one, else the nearest whose collider the cursor is on.</summary>
        private static Entity EntityUnder(Vector2 cursor)
        {
            if (SubSystems.TryGet(out SelectionSubSystem selection) && selection.TryGetCurrentSelectable(out Selectable hovered)
                && hovered != null)
            {
                Entity highlighted = hovered.GetComponentInParent<Entity>();
                if (highlighted != null)
                {
                    return highlighted;
                }
            }

            Camera view = Camera.main;
            if (view == null)
            {
                return null;
            }

            Entity nearest = null;
            float distance = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(view.ScreenPointToRay(cursor), 200f, Physics.AllLayers,
                QueryTriggerInteraction.Collide))
            {
                Entity entity = hit.collider.GetComponentInParent<Entity>();
                if (entity != null && hit.distance < distance)
                {
                    nearest = entity;
                    distance = hit.distance;
                }
            }

            return nearest;
        }

        /// <summary>The cursor as the GUI measures it, from the top.</summary>
        private static Vector2 ToGui(Vector2 screen) => new(screen.x, Screen.height - screen.y);
    }
}
