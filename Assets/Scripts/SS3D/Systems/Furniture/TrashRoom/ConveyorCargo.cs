using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The server's half of a running belt: what lies on it goes along at the belt's speed. It looks for
    /// things a few times a second. An item rides by itself from then on (<see cref="BeltRide"/>); it steers lying bodies every physics step, each by the belt under its own middle, so one that
    /// reaches across two belts isn't pushed twice.
    /// </summary>
    internal sealed class ConveyorCargo
    {
        private const float LookSeconds = 0.1f;

        /// <summary>How hard the belt takes hold of a thing, m/s².</summary>
        private const float Grip = 30f;

        /// <summary>
        /// How high over the belt it takes what comes down on it, metres: above a crate with things on it. Left until they are
        /// down, things dropped in a heap bounce off each other and past the belt's edge.
        /// </summary>
        private const float CatchHeight = 2.2f;

        /// <summary>What is no higher than this lies on the belt itself.</summary>
        private const float OnBeltHeight = 0.38f;

        /// <summary>Something slower than this sideways is coming down on the belt, not flying over it, m/s.</summary>
        private const float CaughtSpeed = 3f;

        /// <summary>How far furniture keeps going past its last look: off the end of a belt, to the middle of the next tile.</summary>
        private const float RunOnMetres = 0.5f;

        /// <summary>A stopped belt still holds what was moving on it, for this long.</summary>
        private const float BrakeSeconds = 0.3f;

        private Collider[] _found = new Collider[256];
        private readonly List<Rigidbody> _bodies = new();
        private readonly List<Component> _things = new();
        private float _nextLook;
        private float _brakeLeft;
        private readonly CarrierEdge _edge = new();

        public void ServerStep(ConveyorBelt belt, float seconds)
        {
            float run = belt.Drive;
            if (run == 0f && _brakeLeft == BrakeSeconds)
            {
                Halt(belt);
            }

            _brakeLeft = run != 0f ? BrakeSeconds : _brakeLeft - seconds;
            if (_brakeLeft <= 0f)
            {
                if (_bodies.Count > 0)
                {
                    _bodies.Clear();
                }

                return;
            }

            if (run != 0f && Time.time >= _nextLook)
            {
                _nextLook = Time.time + LookSeconds;
                Look(belt, run);
            }

            if (run != 0f)
            {
                _edge.ServerTick(belt.transform, belt.transform.position.y + ConveyorBelt.Top);
            }

            for (int i = 0; i < _bodies.Count; i++)
            {
                Rigidbody body = _bodies[i];
                if (body == null || body.isKinematic || !belt.IsOver(body.worldCenterOfMass))
                {
                    continue;
                }

                Vector3 velocity = body.linearVelocity;
                Vector3 wanted = belt.FlowAt(body.worldCenterOfMass, run, centred: true);
                Vector3 along = Vector3.MoveTowards(new Vector3(velocity.x, 0f, velocity.z), wanted, Grip * seconds);
                body.linearVelocity = new Vector3(along.x, velocity.y, along.z);
            }
        }

        /// <summary>
        /// The belt stopped or was pried up: furniture on it stops too, or on a slow one it would go on for its whole run-on.
        /// Looked for again, as one may have come over from the next belt since the last look.
        /// </summary>
        public void Halt(ConveyorBelt belt)
        {
            int count = Find(belt);
            for (int i = 0; i < count; i++)
            {
                if (IsFurniture(_found[i], out Draggable furniture) && belt.IsOver(furniture.FootprintPosition))
                {
                    furniture.ServerCarryAlong(Vector3.zero, BrakeSeconds, Grip);
                }
            }
        }

        /// <summary>Crates and the like. A bomb that is an item and can be dragged as well rides as an item.</summary>
        private static bool IsFurniture(Collider collider, out Draggable furniture)
        {
            furniture = collider.GetComponentInParent<Draggable>();
            return furniture != null && !furniture.TryGetComponent(out Item _);
        }

        /// <summary>Fills <see cref="_found"/> with what is on the belt or coming down on it, and says how many.</summary>
        private int Find(ConveyorBelt belt)
        {
            // From the floor: a small thing may have been pressed into the belt.
            float height = ConveyorBelt.Top + CatchHeight;
            Vector3 centre = belt.transform.position + (Vector3.up * (height * 0.5f));
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(centre, new Vector3(0.5f, height * 0.5f, 0.5f), _found, belt.transform.rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore)) == _found.Length)
            {
                // Full: there may be more, and none may be missed.
                _found = new Collider[_found.Length * 2];
            }

            return count;
        }

        private void Look(ConveyorBelt belt, float run)
        {
            _bodies.Clear();
            _things.Clear();
            float top = belt.transform.position.y + ConveyorBelt.Top;
            int count = Find(belt);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _found[i];
                if (collider.transform.IsChildOf(belt.transform))
                {
                    continue;
                }

                // Furniture first: a crate has a rigidbody too, but it is moved by its own slide.
                if (IsFurniture(collider, out Draggable furniture))
                {
                    if (!_things.Contains(furniture) && belt.IsOver(furniture.FootprintPosition))
                    {
                        _things.Add(furniture);
                        furniture.ServerCarryAlong(belt.FlowAt(furniture.FootprintPosition, run, centred: true),
                            RunOnMetres / (ConveyorRules.Speed * Mathf.Abs(run)), Grip,
                            belt.IsWayClear());
                    }
                }
                else if (collider.attachedRigidbody is Rigidbody body && body != null && !_bodies.Contains(body))
                {
                    Take(belt, body, collider.bounds.min.y < top + OnBeltHeight);
                }
            }
        }

        private void Take(ConveyorBelt belt, Rigidbody body, bool isLow)
        {
            Component thing = body;
            Vector3 speed = body.isKinematic ? Vector3.zero : body.linearVelocity;
            bool isComingDown = speed.y < CaughtSpeed && new Vector2(speed.x, speed.z).sqrMagnitude < CaughtSpeed * CaughtSpeed;
            if (body.GetComponentInParent<Item>() is Item item && item != null)
            {
                // Not one thrown across: that lands first.
                if (_things.Contains(item) || !isComingDown)
                {
                    return;
                }

                if (belt.IsOver(body.worldCenterOfMass))
                {
                    if (BeltRide.ServerBegin(item))
                    {
                        _things.Add(item);
                    }
                }
                else if (isLow)
                {
                    // Half over the edge, or leaning on it.
                    CarrierEdge.ServerDrawItem(item, body, belt.transform.position, belt.transform.position.y + ConveyorBelt.Top);
                }

                return;
            }

            if (!isLow && !isComingDown)
            {
                return;
            }

            if (body.GetComponentInParent<Ragdoll>() is Ragdoll ragdoll && ragdoll != null)
            {
                if (!ragdoll.IsRagdollPhase)
                {
                    return; // One on its feet is carried by its own step.
                }

                thing = ragdoll;
                if (!_things.Contains(ragdoll))
                {
                    ragdoll.ServerWakeRagdoll();
                }
            }
            else if (body.isKinematic)
            {
                return;
            }

            _bodies.Add(body);
            if (!_things.Contains(thing))
            {
                _things.Add(thing);
            }
        }
    }
}
