using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// An autoinjector (/tg/'s <c>hypospray.dm</c> <c>medipen</c>; chemistry §9): one dose in a <see cref="SubstanceContainer"/>
    /// nothing pours in or out of. Used in hand, or on yourself or anyone else, all of it goes into the blood at once, and the
    /// pen is spent and shows it; whoever it went into feels the rush (<see cref="InjectionRushView"/>).
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class Medipen : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, IExamineContentProvider, IHeldTip
    {
        public const string LoadedKey = "examine.medipen.loaded";
        public const string LoadedFallback = "It's loaded.";
        public const string SpentKey = "examine.medipen.spent";
        public const string SpentFallback = "It's spent.";

        [Tooltip("Shown once it is spent: the cap open and the needle out, the button in, the window red.")]
        [SerializeField] private Mesh _spent;

        private SubstanceContainer _dose;
        private MeshFilter _model;
        private Mesh _loaded;

        /// <summary>The needle's end: the split cap it comes out of, at the back of the model (-Z). The orange end is the button.</summary>
        public Vector3 TipLocal
        {
            get
            {
                Bounds pen = (_loaded != null ? _loaded : GetComponent<MeshFilter>().sharedMesh).bounds;
                return new Vector3(pen.center.x, pen.center.y, pen.min.z);
            }
        }

        public SubstanceContainer Dose => _dose != null ? _dose : _dose = GetComponent<SubstanceContainer>();

        protected override void OnAwake()
        {
            base.OnAwake();
            _model = GetComponent<MeshFilter>();
            _loaded = _model.sharedMesh;
            Dose.ContentsChanged += HandleDoseChanged;
        }

        protected override void OnDestroyed()
        {
            Dose.ContentsChanged -= HandleDoseChanged;
            base.OnDestroyed();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            HandleDoseChanged(Dose);
        }

        /// <summary>The use key on the pen in your hand: into yourself.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            interactionEvent.TryGetHeldTarget(out Medipen _)
                ? new IInteraction[] { new UseMedipenInteraction(null) }
                : System.Array.Empty<IInteraction>();

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent onTarget = context.WithTarget(target);
                if (!InjectInteraction.TryGetBody(onTarget, out _, out bool self))
                {
                    continue;
                }

                UseMedipenInteraction use = new(!self && context.HasPoint ? context.Point : null);
                if (use.CanInteract(onTarget))
                {
                    interactions.Add(new InteractionEntry(target, use));
                }
            }
        }

        /// <summary>Server: all of the dose into <paramref name="body"/>'s blood; false, and nothing moves, with no room for any of it.</summary>
        public bool ServerInject(IInjectable body)
        {
            if (this.RefuseOnClient() || body.ServerInjectFrom(Dose, Dose.CurrentVolumeMl) <= SubstanceConstants.VolumeEpsilonMl)
            {
                return false;
            }

            if (body is Component someone && someone.TryGetComponent(out NetworkObject networked) && networked.Owner.IsValid)
            {
                TargetRush(networked.Owner);
            }

            return true;
        }

        /// <summary>Every peer: a pen with nothing left in it looks used, in the hand and in the slot that shows it.</summary>
        private void HandleDoseChanged(SubstanceContainer dose)
        {
            bool spent = dose.Entries.Count == 0;
            Mesh look = spent ? _spent : _loaded;
            if (look != null && _model.sharedMesh != look)
            {
                _model.sharedMesh = look;
                ItemStateIcons.Show(GetComponent<Item>(), spent ? 1 : 0);
            }
        }

        [TargetRpc]
        private void TargetRush(NetworkConnection connection) => InjectionRushView.Play();

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            string line = Dose.IsEmpty ? ExamineText.Get(SpentKey, SpentFallback) : ExamineText.Get(LoadedKey, LoadedFallback);
            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }
    }
}
