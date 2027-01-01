using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// Makes an item food (hunger.md §3): eaten in bites from the hand, each taking <see cref="NutritionPerBite"/> points of
    /// hunger away. The last bite uses the item up and puts what it leaves behind, if anything, in the same hand.
    /// </summary>
    public sealed class EdibleItemExtension : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, IExamineContentProvider
    {
        [SerializeField, Range(1, HungerState.Max)]
        [Tooltip("Points of hunger a bite takes away: one is a minute's worth.")]
        private int _nutritionPerBite = 5;

        [SerializeField, Range(1, 20)]
        private int _bites = 2;

        [SerializeField]
        [Tooltip("What is left in the hand once it is eaten (a banana's peel). None for most food.")]
        private Item _leftover;

        [SerializeField]
        [Tooltip("The colours its crumbs come in. None takes them from its icon; set them for food in a wrapper, whose icon shows that.")]
        private Color32[] _foodColours = System.Array.Empty<Color32>();

        [SerializeField]
        [Tooltip("What it looks like after each bite but the last, in order. Empty for food that looks the same to the end.")]
        private Mesh[] _bittenLooks = System.Array.Empty<Mesh>();

        private readonly SyncVar<byte> _bitesTaken = new();

        private Color32[] _crumbColours;

        public int NutritionPerBite => _nutritionPerBite;

        public int Bites => _bites;

        public Item Leftover => _leftover;

        public IReadOnlyList<Mesh> BittenLooks => _bittenLooks;

        /// <summary>The colours of its crumbs, never empty: those set on it, else its icon's, read the first time it is eaten.</summary>
        public Color32[] CrumbColours => _crumbColours ??= _foodColours.Length > 0 ? _foodColours : Hunger.CrumbColours.Of(GetComponent<Item>().ItemSprite);

        public int BitesLeft => Mathf.Max(0, _bites - _bitesTaken.Value);

        protected override void OnAwake()
        {
            base.OnAwake();
            _bitesTaken.OnChange += (_, _, _) => ShowBites();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[] { new EatInteraction() };

        /// <summary>Held, on somebody else: a bite for them.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            FeedInteraction feed = new();
            foreach (IInteractionTarget target in targets)
            {
                if (feed.IsFor(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, feed));
                    return;
                }
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_bitesTaken.Value > 0)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineFoodKeys.Bitten, ExamineFoodKeys.BittenFallback), ExamineBand.Close));
            }
        }

        /// <summary>
        /// Server: <paramref name="eater"/> takes a bite from <paramref name="hand"/>, their own or someone else's, with their share of
        /// what is in it (<see cref="IBiteListener"/>). False when they are too full; <paramref name="last"/> when that was the last one.
        /// </summary>
        internal bool ServerTryBite(HungerController eater, AttachedContainer hand, out bool last)
        {
            last = false;
            if (this.RefuseOnClient() || BitesLeft == 0 || !eater.ServerTryEat(_nutritionPerBite)) return false;
            if (TryGetComponent(out IBiteListener contents))
            {
                contents.ServerBitten(eater.gameObject, BitesLeft);
            }

            last = ServerTakeBite(hand);
            return true;
        }

        /// <summary>Server: one bite is gone; after the last, so is the item. True when that was the last.</summary>
        private bool ServerTakeBite(AttachedContainer hand)
        {
            if (this.RefuseOnClient() || BitesLeft == 0) return false;
            _bitesTaken.Value++;
            ShowBites();
            if (BitesLeft > 0)
            {
                return false;
            }

            // The hand must be empty before it takes the leftover.
            Item leftover = _leftover;
            GetComponent<Item>().Delete();
            if (leftover != null && hand != null && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItemInContainer(leftover.gameObject, hand);
            }

            return true;
        }

        private void ShowBites()
        {
            int bite = _bitesTaken.Value - 1;
            if (bite >= 0 && bite < _bittenLooks.Length)
            {
                GetComponent<MeshFilter>().sharedMesh = _bittenLooks[bite];
            }
        }
    }
}
