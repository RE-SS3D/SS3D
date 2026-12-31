using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The button on the wall (/tg/ <c>button/door</c> and <c>button/massdriver</c>): works the blast doors with its link
    /// number, or, when a mass driver has it too, runs a whole launch.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class DoorButton : InteractionTargetNetworkBehaviour, IUseTarget, IExamineContentProvider
    {
        /// <summary>/tg/ <c>button/massdriver</c>: a second to open, five more to clear, then shut.</summary>
        private const float FireSeconds = 1f;
        private const float ShutSeconds = 6f;

        /// <summary>/tg/ <c>button/massdriver</c> cooldown past the shutting, and a door button's own.</summary>
        private const float CooldownSeconds = 1f;

        [SerializeField] private BasicPowerConsumer _power;

        private float _readyAt;
        private IInteraction[] _interactions;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineUseVerb("press", 30, InteractionIconLookup.Power, () => "Press button", _ => ServerPress()),
            };

        /// <summary>One built in a round works nothing yet (design disposal.md "The trash room").</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (GetComponent<MachineLink>().Id == 0)
            {
                sections.Add(new ExamineSection("It isn't linked to anything."));
            }
        }

        /// <summary>Server: what a press does.</summary>
        public void ServerPress()
        {
            if (this.RefuseOnClient()) return;
            if (Time.time < _readyAt || _power.PowerStatus != PowerStatus.Powered)
            {
                return;
            }

            LaunchSequence launch = SubSystems.Get<DisposalSubSystem>().Launches.Of(GetComponent<MachineLink>());
            if (launch.IsRunning)
            {
                return;
            }

            DisposalEffects.Play(MachineSounds.Click, transform.position);
            launch.Find();
            if (launch.HasDriver)
            {
                launch.Begin(1f, FireSeconds, ShutSeconds);
                _readyAt = Time.time + ShutSeconds + CooldownSeconds;
            }
            else
            {
                launch.ToggleDoors();
                _readyAt = Time.time + CooldownSeconds;
            }
        }
    }
}
