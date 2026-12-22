using System;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Screens;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The owner's side of a <see cref="CreatureBody"/>: while it exists the gameplay keys are live, and it sends the server
    /// which way they point and where the player clicks. The server moves the creature, so it answers a round trip later.
    /// </summary>
    internal sealed class CreatureInput : IDisposable
    {
        private readonly CreatureBody _body;
        private readonly InputSubSystem _input;
        private readonly IInputHandle _gameplay;
        private readonly Controls.MovementActions _movement;
        private readonly Controls.InteractionsActions _interactions;
        private Actor _camera;
        private bool _runs;
        private Vector2 _sentWay;
        private bool _sentHurries;

        public CreatureInput(CreatureBody body)
        {
            _body = body;
            _input = SubSystems.Get<InputSubSystem>();
            _movement = _input.Inputs.Movement;
            _interactions = _input.Inputs.Interactions;
            _gameplay = _input.PushContext(InputContext.Gameplay);
            _movement.ToggleRun.performed += HandleToggleRun;
            _interactions.RunPrimary.performed += HandlePrimary;
            _body.TimeManager.OnTick += HandleTick;
        }

        public void Dispose()
        {
            _movement.ToggleRun.performed -= HandleToggleRun;
            _interactions.RunPrimary.performed -= HandlePrimary;
            _gameplay.Dispose();
            if (_body.TimeManager != null)
            {
                _body.TimeManager.OnTick -= HandleTick;
            }
        }

        private void HandleTick()
        {
            if (_camera == null)
            {
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            }

            Vector3 world = HumanoidController.InputToWorld(_camera, _movement.Movement.ReadValue<Vector2>());
            Vector2 way = CreatureSteering.Bound(new Vector2(world.x, world.z));
            bool hurries = _runs || _input.Run.IsPressed();
            if (!CreatureSteering.Differs(way, _sentWay) && hurries == _sentHurries)
            {
                return;
            }

            _sentWay = way;
            _sentHurries = hurries;
            _body.CmdDrive(way, hurries);
        }

        private void HandleToggleRun(InputAction.CallbackContext context) => _runs = !_runs;

        private void HandlePrimary(InputAction.CallbackContext context)
        {
            Camera view = Camera.main;
            if (view == null || InputInterface.IsPointerOverInterface())
            {
                return;
            }

            // Where the cursor is, level with the creature.
            Ray ray = view.ScreenPointToRay(Mouse.current.position.ReadValue());
            Vector3 here = _body.transform.position;
            if (new Plane(Vector3.up, here).Raycast(ray, out float distance))
            {
                Vector3 toward = ray.GetPoint(distance) - here;
                _body.CmdBite(new Vector2(toward.x, toward.z));
            }
        }
    }
}
