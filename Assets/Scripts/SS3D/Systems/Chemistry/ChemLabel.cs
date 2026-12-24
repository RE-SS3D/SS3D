using System.Collections.Generic;
using System.Globalization;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// The label a ChemMaster sticks on what it makes (chemistry §7): the main reagent and the size, in the item's name and on
    /// examine. It says what the chemist packed, not what is in there now: something slipped in later doesn't show. An emptied
    /// bottle loses it.
    /// </summary>
    public sealed class ChemLabel : NetworkActor, IExamineContentProvider
    {
        [SerializeField]
        [Tooltip("What the labelled thing is called after the reagent: pill, bottle, pills.")]
        private string _noun = "bottle";

        private readonly SyncVar<ushort> _reagent = new(ReagentRegistry.None);
        private readonly SyncVar<float> _ml = new();

        private Item _item;
        private string _plainName;
        private SubstanceContainer _liquid;
        private AttachedContainer _things;

        public ushort Reagent => _reagent.Value;

        public float Ml => _ml.Value;

        /// <summary>"Libital pill, 10 mL".</summary>
        public static string NameFor(string reagent, string noun, float ml) =>
            $"{reagent} {noun}, {ml.ToString("0.#", CultureInfo.InvariantCulture)} mL";

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
            _plainName = _item != null ? _item.Name : name;
            _reagent.OnChange += HandleReagentChanged;
            _ml.OnChange += HandleMlChanged;
        }

        protected override void OnDestroyed()
        {
            _reagent.OnChange -= HandleReagentChanged;
            _ml.OnChange -= HandleMlChanged;
            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (TryGetComponent(out _liquid))
            {
                _liquid.ContentsChanged += HandleLiquidChanged;
            }

            _things = GetComponentInChildren<AttachedContainer>();
            if (_things != null)
            {
                _things.OnContentsChanged += HandleThingsChanged;
            }
        }

        public override void OnStopServer()
        {
            if (_liquid != null)
            {
                _liquid.ContentsChanged -= HandleLiquidChanged;
            }

            if (_things != null)
            {
                _things.OnContentsChanged -= HandleThingsChanged;
            }

            base.OnStopServer();
        }

        public void ServerSet(ushort reagent, float ml)
        {
            if (this.RefuseOnClient()) return;
            _reagent.Value = reagent;
            _ml.Value = ml;
            Rename();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (TryGetName(out string label))
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSubstanceKeys.Labelled, ExamineSubstanceKeys.LabelledFallback, label),
                    ExamineBand.Close));
            }
        }

        private bool TryGetName(out string label)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(_reagent.Value);
            label = definition != null ? NameFor(definition.DisplayName, _noun, _ml.Value) : null;
            return label != null;
        }

        private void Rename()
        {
            if (_item != null)
            {
                _item.Rename(TryGetName(out string label) ? label : _plainName);
            }
        }

        private void HandleReagentChanged(ushort old, ushort now, bool asServer) => Rename();

        private void HandleMlChanged(float old, float now, bool asServer) => Rename();

        private void HandleLiquidChanged(SubstanceContainer container)
        {
            if (container.IsEmpty)
            {
                ServerSet(ReagentRegistry.None, 0f);
            }
        }

        private void HandleThingsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (container.ItemCount == 0)
            {
                ServerSet(ReagentRegistry.None, 0f);
            }
        }
    }
}
