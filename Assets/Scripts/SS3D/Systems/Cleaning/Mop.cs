using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A mop (cleaning.md §3, /tg/ <c>/obj/item/mop</c>): wetted in a bucket or at a sink, it takes the mess off a floor tile at
    /// a time and leaves some of what it was wetted with. That is in its <see cref="SubstanceContainer"/>, so a mop dipped in
    /// blood paints with it. While it works, everyone sees the body push it over the tile (<see cref="MopStroke"/>).
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class Mop : NetworkBehaviour, IInteractionSourceExtension, INotStoredByClick, IExamineContentProvider, IStrokedTool, ICustodialTool
    {
        /// <summary>Tiles a dip in a bucket or at a sink wets it for: /tg/'s 5 units, at one a tile.</summary>
        public const int TilesPerDip = 5;

        /// <summary>Tiles it holds enough for: /tg/'s <c>max_reagent_volume</c>, three dips.</summary>
        public const int TilesSoaked = 15;

        [Tooltip("Millilitres it leaves on each tile: a full bucket does about 70 tiles, as /tg/'s does.")]
        [SerializeField] private float _tileMl = 70f;

        [Tooltip("Seconds a tile takes.")]
        [SerializeField] private float _seconds = 1.5f;

        [Tooltip("The mop's mesh, which leaves the hand's hold to follow the stroke.")]
        [SerializeField] private Transform _visual;

        [Tooltip("Where its head meets the floor and where its shaft ends, in the mesh's own space.")]
        [SerializeField] private Vector3 _head = new(0f, -0.7f, 0f);
        [SerializeField] private Vector3 _top = new(0f, 0.7f, 0f);

        private SubstanceContainer _container;

        public SubstanceContainer Container => _container != null ? _container : _container = GetComponent<SubstanceContainer>();

        public float TileMl => _tileMl;

        public string LocatorName => IsDry ? "Mop, dry" : "Mop, wet";

        public Vector3 LocatorPosition => transform.position;

        public float Seconds => _seconds;

        /// <summary>Millilitres the next dip adds: no more than it has room for.</summary>
        public float DipMl => Mathf.Min(TilesPerDip * _tileMl, Container.RemainingVolumeMl);

        /// <summary>Too dry to do a tile.</summary>
        public bool IsDry => Container.CurrentVolumeMl < _tileMl * 0.5f;

        /// <summary>Wet enough that dipping it adds nothing to speak of.</summary>
        public bool IsSoaked => Container.RemainingVolumeMl < _tileMl * 0.5f;

        Transform IStrokedTool.Visual => _visual;

        Vector3 IStrokedTool.Head => _head;

        Vector3 IStrokedTool.Top => _top;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            FloorClick.Add(new MopFloorInteraction(this), targets, interactions, context);
            foreach (IInteractionTarget target in targets)
            {
                if (WetMopInteraction.IsWater(target))
                {
                    interactions.Add(new InteractionEntry(target, new WetMopInteraction(this)));
                    break;
                }
            }
        }

        /// <summary>Whether it's wet, and with what if not with water.</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsDry)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineLiquidKeys.Dry, ExamineLiquidKeys.DryFallback)));
                return;
            }

            bool isWater = Container.GetVolume(CoreReagents.Water) > Container.CurrentVolumeMl * 0.5f;
            (string key, string fallback) = SubstanceContainerExaminable.DescribeColor(Container.GetBlendColor());
            sections.Add(new ExamineSection(isWater
                ? ExamineText.Get(ExamineLiquidKeys.Wet, ExamineLiquidKeys.WetFallback)
                : ExamineText.Get(ExamineLiquidKeys.Soaked, ExamineLiquidKeys.SoakedFallback, ExamineText.Get(key, fallback))));
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<ICustodialTool>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<ICustodialTool>.Unregister(this);
            base.OnStopServer();
        }

        /// <summary>Server: everyone sees <paramref name="body"/> start on the tile at <paramref name="point"/>.</summary>
        internal void ServerBeginStroke(NetworkObject body, bool isLeft, Vector3 point)
        {
            CleaningSounds.ServerPlay(CleaningSounds.Slosh, point, NetworkObject, 0.3f, 1.25f);
            ObserversBeginStroke(body, isLeft, point);
        }

        /// <summary>Server: they stopped, or were stopped.</summary>
        internal void ServerEndStroke(NetworkObject body) => ObserversEndStroke(body);

        [ObserversRpc]
        private void ObserversBeginStroke(NetworkObject body, bool isLeft, Vector3 point)
        {
            if (body != null && _visual != null)
            {
                MopStroke.Begin(body.gameObject, this, isLeft, point);
            }
        }

        [ObserversRpc]
        private void ObserversEndStroke(NetworkObject body)
        {
            if (body != null && body.TryGetComponent(out MopStroke stroke))
            {
                stroke.End();
            }
        }
    }
}
