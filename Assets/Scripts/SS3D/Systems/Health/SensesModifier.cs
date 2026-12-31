using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: what has flashed and deafened this body (<see cref="Senses"/>). Put on it the first time something does, as
    /// <see cref="ChokeModifier"/> is; after that it stays, and lets go of a sense by itself when its time is up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SensesModifier : MonoBehaviour, IHealthEffectModifier
    {
        public SenseLoss Flash { get; private set; }

        public SenseLoss Deafness { get; private set; }

        /// <summary>
        /// Server: <paramref name="body"/> loses this much of its sight and hearing (0 to 1) for this many seconds from now. It
        /// keeps the longer and the worse of this and what it already has.
        /// </summary>
        public static void ServerAdd(HumanHealthController body, float flash, float flashSeconds, float deafness, float deafnessSeconds)
        {
            if (body.RefuseOnClient()) return;
            if (!body.TryGetComponent(out SensesModifier senses))
            {
                senses = body.gameObject.AddComponent<SensesModifier>();
                body.RegisterModifier(senses);
            }

            uint now = Senses.Now;
            senses.Flash = Senses.Merge(senses.Flash, From(now, flash, flashSeconds), now);
            senses.Deafness = Senses.Merge(senses.Deafness, From(now, deafness, deafnessSeconds), now);
            // The health tick comes once a second: too late for a bang.
            body.PublishSnapshot();
        }

        /// <summary>Server: the body sees and hears again at once, as a full heal has it.</summary>
        public void ServerClear()
        {
            Flash = default;
            Deafness = default;
            GetComponent<HumanHealthController>().PublishSnapshot();
        }

        /// <summary>It does the body no harm.</summary>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
        }

        private static SenseLoss From(uint now, float strength, float seconds) =>
            strength <= 0f || seconds <= 0f ? default : new SenseLoss(now + (uint)Mathf.CeilToInt(seconds / Senses.TickSeconds), strength);
    }
}
