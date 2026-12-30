using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>What the resist key gets a body out of.</summary>
    public enum ResistWay
    {
        Nothing,
        Cuffs,
        Hold,
        Fire,
        Seat,

        /// <summary>Shut in a locker (<see cref="IResistStow"/>).</summary>
        ShutIn,
    }

    /// <summary>
    /// The resist key (<see cref="InputSubSystem.Resist"/>) of the player's own body: it rolls out a fire, works at the cuffs, gets
    /// out of someone's hold or breaks out of a locker, by the request the menu's own verb sends, so the Cancel key and the
    /// server's checks treat both alike; and it gets up from a seat. <see cref="BodyRestraint"/> has one while a player owns the body.
    /// </summary>
    internal sealed class ResistInput
    {
        private const float ChestHeight = 1.2f;

        /// <summary>How long a struggle asked for keeps the key quiet when the server refuses it, which nothing here is told, seconds.</summary>
        private const float RequestSeconds = 2f;

        private readonly BodyRestraint _body;
        private BodyDraggable _draggable;
        private InputAction _key;
        private float _requestedUntil;

        public ResistInput(BodyRestraint body) => _body = body;

        /// <summary>
        /// A fire comes first, which <paramref name="canRoll"/> says can be rolled out now: cuffs wait, it doesn't (/tg/
        /// <c>execute_resist</c>). Then cuffs, as nobody cuffed can get out of a hold, or open the locker they are shut in. A seat is
        /// last: the run key leaves it too.
        /// </summary>
        public static ResistWay WayOut(bool cuffed, bool held, bool canRoll = false, bool seated = false, bool shutIn = false) =>
            canRoll ? ResistWay.Fire : cuffed ? ResistWay.Cuffs : held ? ResistWay.Hold : shutIn ? ResistWay.ShutIn
            : seated ? ResistWay.Seat : ResistWay.Nothing;

        public void Listen()
        {
            if (_key != null || !SubSystems.TryGet(out InputSubSystem input) || input == null)
            {
                return;
            }

            _key = input.Resist;
            _key.performed += HandleKey;
            if (_body.TryGetComponent(out _draggable))
            {
                _draggable.GripChanged += Answered;
            }
        }

        public void StopListening()
        {
            if (_key != null)
            {
                _key.performed -= HandleKey;
                _key = null;
            }

            if (_draggable != null)
            {
                _draggable.GripChanged -= Answered;
                _draggable = null;
            }
        }

        /// <summary>The server answered: from here the struggle itself refuses a second go.</summary>
        public void Answered() => _requestedUntil = 0f;

        public bool Request() => WayOut(_body.IsCuffed, BodyGrab.IsHeld(_body), FireRoll.MayRoll(_body.GetComponent<HumanHealthController>()), BodySeating.MayGetUp(_body), ShutIn != null) switch
        {
            ResistWay.Fire => Request<FireRollInteraction>(isStruggle: false),
            ResistWay.Cuffs => Request<StruggleInteraction>(),
            ResistWay.Hold => Request<ResistGrabInteraction>(),
            ResistWay.Seat => GetUp(),
            ResistWay.ShutIn => GetOut(ShutIn),
            _ => false,
        };

        /// <summary>What the body is shut in, or null.</summary>
        private IResistStow ShutIn => StowRegistry.TryGet(_body.gameObject, out IBodyStow stow) ? stow as IResistStow : null;

        /// <summary>
        /// Starts the <typeparamref name="T"/> the body offers itself. False when there is none, or while the last request is
        /// unanswered: the server would refuse the second, and that refusal clears the first one's ring and what Cancel stops.
        /// </summary>
        /// <param name="isStruggle">It takes time and has a ring, so the key stays quiet until it is answered.</param>
        public bool Request<T>(bool isStruggle = true)
            where T : IInteraction
        {
            if (Time.unscaledTime < _requestedUntil || !_body.TryGetComponent(out InteractionController interactions))
            {
                return false;
            }

            // Off the root, not a bone: the progress ring hangs here, and would sway with the struggling arms and chest.
            Vector3 at = _body.transform.position + (Vector3.up * ChestHeight);
            foreach (InteractionEntry entry in interactions.GetViableInteractionsFromTarget(_body.gameObject, true, at, Vector3.up, out InteractionEvent own))
            {
                if (entry.Interaction is T)
                {
                    own.Target = entry.Target;
                    if (!interactions.BeginOwnerInteraction(entry.Interaction, own))
                    {
                        return false;
                    }

                    if (isStruggle)
                    {
                        _requestedUntil = Time.unscaledTime + RequestSeconds;
                    }

                    interactions.SendRunInteraction(_body.NetworkObject, at, entry);
                    return true;
                }
            }

            return false;
        }

        /// <summary>A door nothing bars opens at a push; a barred one takes forcing.</summary>
        private bool GetOut(IResistStow shutIn)
        {
            if (shutIn.IsBarred)
            {
                return Request<IBreakOutInteraction>();
            }

            shutIn.AskOut();
            return true;
        }

        private bool GetUp()
        {
            _body.GetComponent<HumanoidBodyStateMachine>().RequestStand();
            return true;
        }

        private void HandleKey(InputAction.CallbackContext context)
        {
            if (_body.IsOwner && !InputInterface.IsCapturingText)
            {
                Request();
            }
        }
    }
}
