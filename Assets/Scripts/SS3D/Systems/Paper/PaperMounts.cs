using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The places on an object a sheet of paper can be stuck (<see cref="PaperMount"/>: both faces of a door, the side
    /// of a crate). Click it with a flat sheet in hand to stick the sheet on the face you're standing at; that beats
    /// the object's own click (opening a door or a crate). Taking a sheet off is in the radial menu; on a crate
    /// (<see cref="_clickTakesOff"/>) an empty-hand click does it too, so the packing slip comes off first, locked or
    /// not, while a door's click still opens and closes it with a note on. "Read" in the radial menu opens that face's
    /// sheet to read where it hangs.
    /// </summary>
    public sealed class PaperMounts : InteractionTargetBehaviour, IExamineContentProvider
    {
        [SerializeField]
        private PaperMount[] _mounts = System.Array.Empty<PaperMount>();

        [Tooltip("What examine calls a stuck-on sheet here (\"a note\", \"a packing slip\").")]
        [SerializeField]
        private string _noun = "a note";

        [Tooltip("An empty-hand click takes the sheet off, ahead of the object's own click (a crate's slip), and sticking one back on is radial-menu only, so a click with the slip in hand opens the crate. Off, taking it off is radial-menu only and a click with a sheet sticks it on (a door's note).")]
        [SerializeField]
        private bool _clickTakesOff;

        public IReadOnlyList<PaperMount> Mounts => _mounts;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(PaperMount[] mounts, string noun, bool clickTakesOff)
        {
            _mounts = mounts;
            _noun = noun;
            _clickTakesOff = clickTakesOff;
        }
#endif

        /// <summary>The mount on the face looking most toward <paramref name="from"/>.</summary>
        public PaperMount Facing(Vector3 from)
        {
            PaperMount best = null;
            float bestDot = float.NegativeInfinity;
            foreach (PaperMount mount in _mounts)
            {
                if (mount == null)
                {
                    continue;
                }

                float dot = Vector3.Dot(mount.Outward, from - mount.transform.position);
                if (dot > bestDot)
                {
                    best = mount;
                    bestDot = dot;
                }
            }

            return best;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            // Where a click takes the sheet off (a crate), a click with it in hand must not put it straight back:
            // sticking it on is radial-menu only there, and the click opens the crate.
            _clickTakesOff ? new MenuStickInteraction(this) : new StickInteraction(this),
            _clickTakesOff ? new TakeOffInteraction(this) : new MenuTakeOffInteraction(this),
            new ReadInteraction(this),
        };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            int count = 0;
            foreach (PaperMount mount in _mounts)
            {
                count += mount != null && !mount.IsEmpty ? 1 : 0;
            }

            if (count > 0)
            {
                sections.Add(new ExamineSection(count == 1 ? $"There's {_noun} stuck to it." : $"There's {_noun} stuck to each side."));
            }
        }

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent.Source?.GetRootSource() as Hand;

        private class StickInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly PaperMounts _mounts;

            public StickInteraction(PaperMounts mounts) => _mounts = mounts;

            /// <summary>Above opening a door or a crate: with a sheet in hand, the click sticks it on.</summary>
            public int Priority => 65;

            public string GetGenericName() => "PaperMountStick";

            public string GetName(InteractionEvent interactionEvent) => "Stick paper on";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.ContainerStore);

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                PaperMount mount = hand != null ? _mounts.Facing(hand.InteractionOrigin) : null;
                return mount != null && interactionEvent.Source is Item held && held == hand.ItemInHand && mount.CanStick(held)
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _mounts.Mounts.Count > 0 && _mounts.Mounts[0].Container.IsServerInitialized)
                {
                    Hand hand = HandOf(interactionEvent);
                    _mounts.Facing(hand.InteractionOrigin).ServerStick(hand, interactionEvent.Source as Item);
                }

                return false;
            }
        }

        /// <summary>Reads the sheet on the face you're at without taking it off. Radial menu only: a click still takes it off.</summary>
        private sealed class MenuStickInteraction : StickInteraction, IMenuOnlyInteraction
        {
            public MenuStickInteraction(PaperMounts mounts)
                : base(mounts)
            {
            }
        }

        private sealed class ReadInteraction : IUseInteraction, IMenuOnlyInteraction
        {
            private readonly PaperMounts _mounts;

            public ReadInteraction(PaperMounts mounts) => _mounts = mounts;

            public int Priority => 64;

            public string GetGenericName() => "PaperMountRead";

            public string GetName(InteractionEvent interactionEvent) => "Read " + (_mounts._noun.StartsWith("a ") ? _mounts._noun.Substring(2) : _mounts._noun);

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Look);

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                PaperMount mount = hand != null ? _mounts.Facing(hand.InteractionOrigin) : null;
                return mount != null && !mount.IsEmpty && mount.Held.TryGetComponent(out Paper _)
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _mounts.Mounts[0].Container.IsServerInitialized)
                {
                    Hand hand = HandOf(interactionEvent);
                    _mounts.Facing(hand.InteractionOrigin).Held.GetComponent<Paper>().Canvas.ServerOpenEditor(hand, null);
                }

                return false;
            }
        }

        private class TakeOffInteraction : IInteraction
        {
            private readonly PaperMounts _mounts;

            public TakeOffInteraction(PaperMounts mounts) => _mounts = mounts;

            /// <summary>Above opening a crate: its slip comes off first. A door's is menu-only (<see cref="MenuTakeOffInteraction"/>).</summary>
            public int Priority => 65;

            public string GetGenericName() => "PaperMountTakeOff";

            public string GetName(InteractionEvent interactionEvent) => "Take paper off";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                PaperMount mount = hand != null ? _mounts.Facing(hand.InteractionOrigin) : null;
                return mount != null && !mount.IsEmpty && hand.IsEmpty() && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _mounts.Mounts[0].Container.IsServerInitialized)
                {
                    Hand hand = HandOf(interactionEvent);
                    _mounts.Facing(hand.InteractionOrigin).ServerTakeOff(hand);
                }

                return false;
            }
        }

        /// <summary>Taking a door's note off: radial menu only, so a click still opens and closes the door.</summary>
        private sealed class MenuTakeOffInteraction : TakeOffInteraction, IMenuOnlyInteraction
        {
            public MenuTakeOffInteraction(PaperMounts mounts)
                : base(mounts)
            {
            }
        }
    }
}
