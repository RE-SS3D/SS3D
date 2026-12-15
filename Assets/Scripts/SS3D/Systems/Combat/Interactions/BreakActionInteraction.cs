using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>What a <see cref="BreakActionInteraction"/> does to the gun.</summary>
    public enum BreakActionVerb : byte
    {
        /// <summary>Break the held gun open (its spent shells fly out).</summary>
        Open = 0,
        /// <summary>Shut the held gun.</summary>
        Close = 1,
        /// <summary>Use on the held, open gun: the live shell held in the other hand goes into an empty barrel.</summary>
        LoadFromOtherHand = 2,
        /// <summary>A live shell (held, or in the hand the verb comes through) used on the open gun goes into an empty barrel.</summary>
        Load = 3,
    }

    /// <summary>
    /// The verbs of the debug double-barrel shotgun (<see cref="BreakActionShotgun"/>). Open, shut and loading from the other hand
    /// are for the gun's holder, under any intent (it works while aiming), and Use runs the first that fits: break it open, load
    /// the shell in the other hand while a barrel is empty, then shut it. A shell used on the open gun loads it too, wherever the
    /// gun is within reach.
    /// </summary>
    public sealed class BreakActionInteraction : IInteraction, IAnyIntentInteraction
    {
        private readonly BreakActionShotgun _gun;
        private readonly BreakActionVerb _verb;

        public BreakActionInteraction(BreakActionShotgun gun, BreakActionVerb verb)
        {
            _gun = gun;
            _verb = verb;
        }

        /// <summary>Inventory and world devices band; loading beats shutting, so Use loads a shell before it shuts the gun.</summary>
        public int Priority => _verb switch
        {
            BreakActionVerb.LoadFromOtherHand or BreakActionVerb.Load => 47,
            BreakActionVerb.Open => 46,
            _ => 45,
        };

        public string GetName(InteractionEvent interactionEvent) => _verb switch
        {
            BreakActionVerb.Open => "Break open",
            BreakActionVerb.Close => "Close",
            _ => "Load shell",
        };

        public string GetGenericName() => _verb switch
        {
            BreakActionVerb.Open => "BreakOpenShotgun",
            BreakActionVerb.Close => "CloseShotgun",
            BreakActionVerb.LoadFromOtherHand => "LoadShotgunFromOtherHand",
            _ => "LoadShotgunShell",
        };

        public Sprite GetIcon(InteractionEvent interactionEvent) => Assets.Get<Sprite>(AssetDatabases.InteractionIcons, _verb switch
        {
            BreakActionVerb.Open => InteractionIcons.Open,
            BreakActionVerb.Close => InteractionIcons.Close,
            _ => InteractionIcons.ContainerStore,
        });

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_gun == null || interactionEvent == null)
            {
                return false;
            }

            BreakActionChambers chambers = _gun.Chambers;
            return _verb switch
            {
                BreakActionVerb.Open => !chambers.IsOpen && TryGetHolder(interactionEvent, out _),
                BreakActionVerb.Close => chambers.IsOpen && TryGetHolder(interactionEvent, out _),
                BreakActionVerb.LoadFromOtherHand => chambers.CanLoad && TryGetShellInOtherHand(interactionEvent, out _),
                _ => chambers.CanLoad && TryGetShellUsed(interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent),
            };
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_verb == BreakActionVerb.Open)
            {
                _gun.ServerBreakOpen();
            }
            else if (_verb == BreakActionVerb.Close)
            {
                _gun.ServerClose();
            }
            else if (_verb == BreakActionVerb.LoadFromOtherHand
                ? TryGetShellInOtherHand(interactionEvent, out Item shell)
                : TryGetShellUsed(interactionEvent, out shell))
            {
                _gun.ServerTryLoad(shell);
            }

            return false;
        }

        /// <summary>
        /// The hand the event comes through, when its body holds this gun (in that hand, or in the other with this one resting on
        /// it or free) and the hand can act now.
        /// </summary>
        private bool TryGetHolder(InteractionEvent interactionEvent, out Hand gunHand)
        {
            gunHand = null;
            Hand hand = HandOf(interactionEvent.Source);
            Item gun = _gun.GunItem;
            if (hand == null || gun == null || !hand.CanActNow())
            {
                return false;
            }

            if (hand.ItemInHand == gun)
            {
                gunHand = hand;
                return true;
            }

            Hands hands = hand.HandsController != null ? hand.HandsController : hand.GetComponentInParent<Hands>();
            if (hands == null)
            {
                return false;
            }

            foreach (Hand other in hands.PlayerHands)
            {
                if (other != null && other.ItemInHand == gun)
                {
                    gunHand = other;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Use on the held gun: the live shell in a hand of the holder's other than the gun's, when the hand the event comes through
        /// is not itself holding a shell (that is <see cref="BreakActionVerb.Load"/>, so the menu never lists loading twice).
        /// </summary>
        private bool TryGetShellInOtherHand(InteractionEvent interactionEvent, out Item shell)
        {
            shell = null;
            if (!TryGetHolder(interactionEvent, out Hand gunHand) || BreakActionShotgun.IsLiveShell(HandOf(interactionEvent.Source).ItemInHand))
            {
                return false;
            }

            Hands hands = gunHand.HandsController != null ? gunHand.HandsController : gunHand.GetComponentInParent<Hands>();
            if (hands == null)
            {
                return false;
            }

            foreach (Hand other in hands.PlayerHands)
            {
                if (other != null && other != gunHand && BreakActionShotgun.IsLiveShell(other.ItemInHand))
                {
                    shell = other.ItemInHand;
                    return true;
                }
            }

            return false;
        }

        /// <summary>A live shell used on the gun: the event's source item, or the item in the hand it comes through.</summary>
        private bool TryGetShellUsed(InteractionEvent interactionEvent, out Item shell)
        {
            shell = interactionEvent.Source as Item;
            if (shell == null && interactionEvent.Source is Hand hand && hand.CanActNow())
            {
                shell = hand.ItemInHand;
            }

            if (shell == _gun.GunItem || !BreakActionShotgun.IsLiveShell(shell))
            {
                shell = null;
                return false;
            }

            Hand holding = HandOf(interactionEvent.Source);
            return holding == null || holding.CanActNow();
        }

        private static Hand HandOf(IInteractionSource source)
        {
            if (source == null)
            {
                return null;
            }

            return source.GetRootSource() is Hand rootHand ? rootHand : source.GetComponentInTree<Hand>();
        }
    }
}
