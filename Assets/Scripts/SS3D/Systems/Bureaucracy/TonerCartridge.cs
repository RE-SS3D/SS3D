using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy
{
    /// <summary>A photocopier's ink (/tg/ <c>obj/item/toner</c>): 5 charges, of which a sheet takes an eighth of one.</summary>
    public sealed class TonerCartridge : NetworkBehaviour, IExamineContentProvider
    {
        /// <summary>/tg/ <c>charges</c> and <c>max_charges</c>.</summary>
        public const float FullCharges = 5f;

        /// <summary>At this many or fewer, it prints pale.</summary>
        public const float LowCharges = 2f;

        private readonly SyncVar<float> _charges = new(FullCharges);

        public float Charges => _charges.Value;

        public int Percent => Mathf.RoundToInt(Charges / FullCharges * 100f);

        public bool IsLow => Charges <= LowCharges;

        public void ServerUse(float charges)
        {
            if (this.RefuseOnClient()) return;
            _charges.Value = Mathf.Max(0f, Charges - charges);
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections?.Add(new ExamineSection(ExamineText.GetAmount(ExamineCargoKeys.TonerLevel, ExamineCargoKeys.TonerLevelFallback,
                ExamineText.IsLow(Percent, 100f), Percent), ExamineBand.Close));
    }
}
