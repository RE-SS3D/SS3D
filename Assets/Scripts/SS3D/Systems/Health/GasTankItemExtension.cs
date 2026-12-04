using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A finite gas supply for internals and oxygen treatment (Documents/design/armor.md §3).
    /// The server owns the moles; clients see only how full the tank is.
    /// </summary>
    public class GasTankItemExtension : NetworkBehaviour, IExamineContentProvider
    {
        [SerializeField] private GasTankMix _contents;

        private readonly SyncVar<float> _fill = new(1f);

        private float _capacity;

        public float Fill => _fill.Value;

        public bool IsEmpty => _fill.Value <= 0f;

        /// <summary>Current mix. Server only: clients keep the prefab's starting values.</summary>
        public GasTankMix Contents => _contents;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _capacity = _contents.TotalMoles;
        }

        [Server]
        public void ServerDraw(float moles)
        {
            _contents = _contents.Without(moles);
            _fill.Value = _capacity > 0f ? _contents.TotalMoles / _capacity : 0f;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // Level is fine print (examine.md §2/§7); below a quarter it reads as low.
            bool low = _fill.Value < ExamineTankKeys.LowFraction;
            int percent = Mathf.CeilToInt(_fill.Value * 100f);
            sections.Add(new ExamineSection(
                ExamineText.Get(
                    low ? ExamineTankKeys.FillLow : ExamineTankKeys.Fill,
                    low ? ExamineTankKeys.FillLowFallback : ExamineTankKeys.FillFallback,
                    percent),
                ExamineBand.Close));
        }
    }
}
