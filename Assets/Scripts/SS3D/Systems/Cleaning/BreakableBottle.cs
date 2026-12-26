using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A bottle that stays as its broken self when it breaks (chemistry.md §3), as /tg/'s <c>smash</c> leaves a
    /// <c>broken_bottle</c>: <see cref="Spillable"/> decides when, by <see cref="ShatterRules"/>, and spills what was in it; this
    /// swaps the whole bottle for the broken one, each a child with its own mesh and collider, on every peer. Broken, it is no
    /// longer a vessel and never mends.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer), typeof(Spillable))]
    public sealed class BreakableBottle : NetworkActor, IExamineNameProvider, IExamineDescriptionProvider
    {
        [SerializeField] private GameObject _whole;
        [SerializeField] private GameObject _broken;

        private readonly SyncVar<bool> _isBroken = new();

        private Item _item;
        private string _wholeName;

        public bool IsBroken => _isBroken.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
            _wholeName = _item.Name;
            _isBroken.OnChange += HandleBrokenChanged;
        }

        protected override void OnDestroyed()
        {
            _isBroken.OnChange -= HandleBrokenChanged;
            base.OnDestroyed();
        }

        /// <summary>Server: it is broken from now on. Whatever is still in it is lost.</summary>
        public void ServerBreak()
        {
            if (this.RefuseOnClient()) return;
            GetComponent<SubstanceContainer>().ServerRuin();
            _isBroken.Value = true;
        }

        public string ExamineName(string name) =>
            IsBroken ? ExamineText.Get(ExamineSubstanceKeys.BrokenName, ExamineSubstanceKeys.BrokenNameFallback, name) : name;

        public string Describe(string staticDescription) => IsBroken
            ? ExamineText.Get(ExamineSubstanceKeys.BrokenDescription, ExamineSubstanceKeys.BrokenDescriptionFallback)
            : staticDescription;

        private void HandleBrokenChanged(bool was, bool broken, bool asServer)
        {
            _whole.SetActive(!broken);
            _broken.SetActive(broken);
            _item.Rename(ExamineName(_wholeName));
            // Its icon is drawn again, from the broken bottle, when next asked for.
            _item.ItemSprite = null;
        }
    }
}
