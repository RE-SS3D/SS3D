using UnityEngine;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using FishNet.Object;
using SS3D.Systems.Tile;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Stamina;
using SS3D.Systems.Health;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using System.Collections.Generic;

namespace SS3D.Systems.Inventory.Containers
{
    public enum HandSide : byte
    {
        Right = 0,
        Left = 1,
    }

    /// <summary>
    /// A hand is what an entity uses to grab and hold items, to interact with things in range.
    /// </summary>
    public class Hand : InteractionSource, IInteractionRangeLimit, IInteractionOriginProvider, IInteractionReachLead
    {
        /// <summary>
        /// Container linked to this hand, necessary to hold stuff.
        /// </summary>
        public AttachedContainer Container;

        /// <summary>
        /// Horizontal and vertical max distance to interact with stuff, from the shoulder: 1.5 m out, 2 m up or down. This is
        /// the one reach of every hand interaction (owner, 2026-12-05, who wanted them uniform; 1 m was tried and read too
        /// short): <c>RangeCheck</c>, <see cref="CanInteract(GameObject)"/>, melee, the construction cells and the wire panel
        /// all read it through <see cref="GetInteractionRange"/>, so nothing carries a reach of its own. Picking up
        /// reached half as far until 2026-12-10, when the owner unified it with the rest.
        /// </summary>
        [SerializeField] private RangeLimit _range = new(1.5f, 2);

        // pickup icon that this hand uses when there's a pickup interaction
        // TODO: When AssetData is on, we should update this to not use this
        [SerializeField] private Sprite _pickupIcon;

        /// <summary>Left vs right — drives upper-body animation Mirror for Mixamo holds/swings.</summary>
        [SerializeField] private HandSide _side = HandSide.Right;

        /// <summary>
        /// Point from where distances for interaction is computed.
        /// </summary>
        [SerializeField] private Transform _interactionOrigin;

        /// <summary>The body's cuffs, found on first use; a creature has none.</summary>
        private BodyRestraint _restraint;

        /// <summary>This arm's shoulder joint, found on first use from the humanoid rig (see <see cref="ReachOrigin"/>).</summary>
        private Transform _shoulder;

        /// <summary>The empty hand's Place, built once: the click's discovery asks for it on every hover probe.</summary>
        private DragPlaceInteraction _placeDragged;
        private SlamOnTableInteraction _slamHeld;

        /// <summary>
        /// the hands script controlling this hand.
        /// </summary>
        public Hands HandsController;

        public HandSide Side => _side;

        public bool CanUseHand
        {
            get
            {
                if (_restraint == null)
                {
                    _restraint = GetComponentInParent<BodyRestraint>();
                }

                if (_restraint != null && BodyGrab.HandsBound(_restraint))
                {
                    return false;
                }

                HumanHealthController health = GetComponentInParent<HumanHealthController>();
                Ragdoll ragdoll = GetComponentInParent<Ragdoll>();
                if (ragdoll != null && StowRegistry.IsUnderCover(ragdoll.gameObject))
                {
                    return false;
                }

                return CanUse(
                    health == null || health.Snapshot.CanUseArm(_side == HandSide.Left ? BodyZone.LeftArm : BodyZone.RightArm),
                    ragdoll != null && ragdoll.IsKnockedDown,
                    ragdoll != null && (ragdoll.IsGettingUp || ragdoll.IsFallingDowned));
            }
        }

        /// <summary>
        /// The hand rule: working arms, not knocked down, and not in the stand-up after a knockdown, which is the victim's
        /// vulnerable window (combat §5; tech-debt P2.8). P4.1 replaces the several "can act" rules with one.
        /// </summary>
        public static bool CanUse(bool armsWork, bool knockedDown, bool gettingUp) => armsWork && !knockedDown && !gettingUp;

        /// <summary>
        /// The item held in this hand, if it exists
        /// </summary>
        public Item ItemInHand
        {
            get
            {
                // A foreach over the view's struct enumerator: LINQ boxes it, and every body reads this each frame.
                foreach (Item item in Container.Items)
                {
                    return item;
                }

                return null;
            }
        }

        public Vector3 InteractionOrigin => _interactionOrigin.position;

        /// <inheritdoc/>
        public Vector3 ReachLead => Entities.Humanoid.ReachLead.ServerLeadFor(this);

        /// <summary>
        /// Where the hand's reach is measured from: this arm's shoulder joint (owner request 2026-12-05: grabs, then doors and
        /// containers too). It stays with the body while the hand swings, so a reach is as long whatever the arm is doing, and
        /// the server's copy of the body agrees with the client's. A body with no humanoid rig reaches from
        /// <see cref="InteractionOrigin"/>. Swings and aim rays still start at the hand (<see cref="InteractionOrigin"/>).
        /// </summary>
        public Vector3 ReachOrigin
        {
            get
            {
                Transform shoulder = Shoulder;
                return shoulder != null ? shoulder.position : InteractionOrigin;
            }
        }

        private Transform Shoulder
        {
            get
            {
                if (_shoulder != null)
                {
                    return _shoulder;
                }

                Hands hands = HandsController != null ? HandsController : GetComponentInParent<Hands>();
                Animator animator = hands != null ? hands.GetComponent<Animator>() : null;
                if (animator == null)
                {
                    animator = GetComponentInParent<Animator>();
                }

                if (animator != null && animator.isHuman)
                {
                    _shoulder = animator.GetBoneTransform(_side == HandSide.Left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                }

                return _shoulder;
            }
        }

        public delegate void HandEventHandler(Hand hand);
        public event HandEventHandler OnHandDisabled;

        private void Update() => UpdateInteractions();

        protected override void OnDisabled()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            OnHandDisabled?.Invoke(this);
        }

		public bool IsEmpty()
		{
			return Container.Empty;
		}

        /// <summary>
        /// Get the interaction source from stuff in hand if there's any.
        /// Also sets the source of the IInteraction source to be this hand.
        /// </summary>
        /// <returns></returns>
        public IInteractionSource GetActiveTool()
        {
            Item itemInHand = ItemInHand;
            if (itemInHand == null)
            {
                return null;
            }

            IInteractionSource interactionSource = itemInHand.GetComponent<IInteractionSource>();
            if (interactionSource != null)
            {
                interactionSource.Source = this;
            }
            return interactionSource;
        }

        public RangeLimit GetInteractionRange()
        {
            return _range;
        }

        /// <summary>
        /// The empty hand's own verb, on whatever is clicked: while the body drags something, Place it on the clicked tile
        /// (<see cref="DragPlaceInteraction"/>), or puts down the machine it carries (<see cref="CarryHands"/>). A held item is the source instead, with its own Drop.
        /// </summary>
        public override void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
        {
            base.CreateSourceInteractions(targets, entries, context);
            if (DragPlaceInteraction.IsOfferedBy(this))
            {
                entries.Add(InteractionEntry.SourceOnly(_placeDragged ??= new DragPlaceInteraction()));
            }

            if (SlamOnTableInteraction.IsOfferedBy(this))
            {
                entries.Add(InteractionEntry.SourceOnly(_slamHeld ??= new SlamOnTableInteraction()));
            }

            if (CarryHands.TryGet(this, out ICarriedLoad load))
            {
                entries.Add(InteractionEntry.SourceOnly(load.PutDown));
            }
        }

        public override bool CanExecuteInteraction(IInteraction interaction)
        {
            // Getting yourself free takes no hand (/tg/ resisting).
            if (interaction is IHandsFreeInteraction)
            {
                return base.CanExecuteInteraction(interaction);
            }

            StaminaController stamina = GetComponentInParent<StaminaController>();

            if (stamina != null && !stamina.CanCommenceInteraction)
            {
                return false;
            }

            if (!CanUseHand || !CarryHands.Allows(this, interaction))
            {
                return false;
            }

            return base.CanExecuteInteraction(interaction);
        }

        public override bool CanContinueInteraction()
        {
            StaminaController stamina = GetComponentInParent<StaminaController>();

            return CanUseHand && (stamina == null || stamina.CanContinueInteraction);
        }

        public void Pickup(Item item)
        {
            if (this.RefuseOnClient()) return;
            if (!CanUseHand)
                return;

            Hands hands = HandsController;
            if (hands == null)
            {
                hands = GetComponentInParent<Hands>();
            }

            // A hand resting on a gun held with both hands takes nothing.
            if (!TwoHandedWeaponRules.TryResolveHandForItem(hands, item, this, out Hand target) || target == null)
            {
                return;
            }

            if (target.Container == null || !target.Container.CanContainItem(item))
            {
                return;
            }

            // A stack joins the one the other hand already carries rather than fill this one too.
            if ((item.Container == null || item.Container.CanRemoveItem(item)) && hands != null && hands.ServerGather(item))
            {
                return;
            }

            item.GiveOwnership(target.Owner);

			if (item.Container != null && item.Container != target.Container)
			{
				if (!item.Container.CanRemoveItem(item))
				{
					return;
				}

				item.Container.RemoveItem(item);
			}

			target.Container.AddItem(item);
		}

        /// <summary>Whether <paramref name="item"/> would merge whole into the stack this hand holds.</summary>
        public bool CanStackOnto(Item item)
        {
            Item held = ItemInHand;
            return CanUseHand && held != null && item != null && held != item && held.CanMergeWith(item)
                && ItemStackRules.CanMerge(held.StackCount, item.StackCount, held.MaxStackSize)
                && Container != null && Container.CanContainItem(item);
        }

        /// <summary>Adds a loose stack to the matching stack in this hand; the container merge despawns it.</summary>
        public void StackOnto(Item item)
        {
            if (this.RefuseOnClient()) return;
            if (!CanStackOnto(item))
            {
                return;
            }

            item.GiveOwnership(Owner);
            if (item.Container != null && item.Container != Container)
            {
                item.Container.RemoveItem(item);
            }

            Container.AddItem(item);
        }

        /// <summary>
        /// Whether this hand can let its item go: a working hand on a body that can act. Knocked down, getting up or
        /// staggered, the item stays, as it does for a put-down and a throw (combat §2).
        /// </summary>
        public bool CanDropHeldItem() => !IsEmpty() && CanActNow();

        /// <summary>
        /// The server will let this hand do something: it is usable and the body can act (not knocked down or stunned).
        /// Check it before predicting anything.
        /// </summary>
        public bool CanActNow()
        {
            HumanoidBodyStateMachine body = GetComponentInParent<HumanoidBodyStateMachine>();
            return CanUseHand && (body == null || body.CanPerformAction());
        }

        /// <summary>
        /// The drop hotkey: the item leaves the hand where it is, tossed out to the hand's side (no put-down reach).
        /// </summary>
        [ServerRpc]
        public void CmdDropHeldItem()
        {
            if (!CanDropHeldItem())
            {
                return;
            }

            Item item = ItemInHand;
            DumpHeldItem();
            TossDropped(item);
		}

        /// <summary>
        /// An aimed drop (<see cref="DropRules"/>): the item leaves the hand held as it is, from <paramref name="from"/> where
        /// the owner sees it, and lobs gently toward <paramref name="aim"/>, onto the floor or the surface there, up in an arc
        /// when the aim is above the hand. Floating in space it is only let go.
        /// </summary>
        public void DropToward(Vector3 aim, Vector3 from)
        {
            if (this.RefuseOnClient()) return;
            Item item = ItemInHand;
            if (item == null)
            {
                return;
            }

            Transform body = HandsController != null ? HandsController.transform : transform.root;
            Vector3 feet = body.position;
            Vector3 aimed = DropRules.Target(feet, aim, body.forward);
            Vector3 target = DropRules.OnSurface(feet, aimed, body);
            if (DropRules.IsOnWall(target, feet.y))
            {
                // Aimed onto a wall: it lands at the wall's foot, on this side.
                aimed = DropRules.ClearOfWalls(feet, new Vector3(aimed.x, feet.y + 1f, aimed.z), body);
                target = DropRules.OnSurface(feet, aimed, body);
            }

            DumpHeldItem();
            if (!item.TryGetComponent(out Rigidbody physical) || physical.isKinematic || !physical.useGravity)
            {
                return;
            }

            Vector3 origin = RpcInput.IsFinite(from) && DropRules.IsWithinReach(feet, from) ? from : item.transform.position;
            origin = DropRules.ClearOfWalls(feet, origin, body);
            ItemUtility.SetWorldPose(item.transform, origin, item.transform.rotation);
            item.ServerLaunch(DropRules.LaunchVelocity(origin, target, aimed.y, Physics.gravity),
                UnityEngine.Random.insideUnitSphere * 4f);
        }

        /// <summary>
        /// Lets a dropped item fall just out from the hand's side, a little differently each time so it does not always land in
        /// the same spot (the owner, 2026-11-29, then nearly straight down, a fifth of the first toss's angle, 2026-11-30):
        /// 40–100° out from the way the body faces, 0.14–0.28 m/s and barely up, tumbling. Leaving the hand made it physical
        /// already. Where it does not fall (floating in space) it is only let go, or it would drift away.
        /// </summary>
        private void TossDropped(Item item)
        {
            Rigidbody body = item != null ? item.GetComponent<Rigidbody>() : null;
            if (body == null || body.isKinematic || !body.useGravity)
            {
                return;
            }

            Transform root = HandsController != null ? HandsController.transform : transform.root;
            float side = _side == HandSide.Left ? -1f : 1f;
            float yaw = root.eulerAngles.y + (side * UnityEngine.Random.Range(40f, 100f));
            Vector3 toss = (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * UnityEngine.Random.Range(0.14f, 0.28f))
                + (Vector3.up * UnityEngine.Random.Range(0.06f, 0.16f));
            item.ServerLaunch(body.linearVelocity + toss, body.angularVelocity + (UnityEngine.Random.insideUnitSphere * 4f));
        }

        /// <summary>Server: lets the held item go where it is, on the map.</summary>
        private void DumpHeldItem()
        {
            if (this.RefuseOnClient()) return;
            Item item = ItemInHand;
            if (item != null && ItemLifecycle.ServerReleaseInPlace(item))
            {
                item.GiveOwnership(null);
            }
        }


        /// <summary>
        /// Place item on the floor, or on any other surface, place it out of its container.
        /// </summary>
        /// <param name="position">Where it goes.</param>
        /// <param name="rotation">How it lies there.</param>
        /// <param name="thrower">The body throwing it, kept as <see cref="Item.ThrownBy"/>; null when it is only put down.</param>
        public void PlaceHeldItemOutOfHand(Vector3 position, Quaternion rotation, NetworkObject thrower = null)
        {
            if (this.RefuseOnClient()) return;
            if (IsEmpty())
                return;

            if (thrower != null)
                ItemInHand.ThrownBy = thrower;

            ItemInHand.GiveOwnership(null);
            ItemLifecycle.ServerReleaseToWorld(ItemInHand, position, rotation, onSurface: true);
        }

        /// <summary>
        /// Checks if the creature can interact with an object: within the hand's reach of the shoulder
        /// (<see cref="ReachOrigin"/>), as the range check of every other hand verb is, measured to the object's nearest point
        /// (<see cref="InteractionExtensions.NearestReachPoint"/>, the point <c>RangeCheck</c> measures to as well), so
        /// something a tile wide is reached at its near face, whichever verb is asking.
        /// </summary>
        /// <param name="otherObject">The game object to interact with</param>
        public bool CanInteract(GameObject otherObject)
        {
            if (IsShutAwayFromMe(otherObject))
            {
                return false;
            }

            return Entities.Humanoid.ReachLead.InReach(this, ReachOrigin, from => GetInteractionRange().IsInRange(from, InteractionExtensions.NearestReachPoint(otherObject, from)));
        }

        /// <summary>
        /// Whether <paramref name="other"/> is another body shut where no hand gets to it (<see cref="IOutOfReach"/>), or
        /// something it wears or carries: a worn bag isn't the body's child, so its containers are followed back to it.
        /// </summary>
        private bool IsShutAwayFromMe(GameObject other)
        {
            Transform at = other.transform;
            Item item = at.GetComponentInParent<Item>();
            while (item != null && item.Container != null)
            {
                at = item.Container.transform;
                item = at.GetComponentInParent<Item>();
            }

            return !at.IsChildOf(transform.root) && at.GetComponentInParent<IOutOfReach>() is { OutOfReach: true };
        }

    }
}
