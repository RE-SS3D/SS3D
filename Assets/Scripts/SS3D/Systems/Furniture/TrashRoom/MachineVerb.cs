using System;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// One thing a click does to a trash room machine. Its <c>variant</c> tells it from the machine's other verbs on the wire,
    /// so it stays the same while the name shown changes.
    /// </summary>
    internal class MachineVerb : IInteraction
    {
        private readonly string _variant;
        private readonly int _priority;
        private readonly Sprite _icon;
        private readonly Func<string> _name;
        private readonly Func<InteractionEvent, bool> _offered;
        private readonly Action<InteractionEvent> _serverDo;

        public MachineVerb(string variant, int priority, Sprite icon, Func<string> name, Action<InteractionEvent> serverDo,
            Func<InteractionEvent, bool> offered = null)
        {
            _variant = variant;
            _priority = priority;
            _icon = icon;
            _name = name;
            _serverDo = serverDo;
            _offered = offered;
        }

        public InteractionId Id => InteractionId.Of(GetType(), _variant);

        public int Priority => _priority;

        public string GetName(InteractionEvent interactionEvent) => _name();

        public Sprite GetIcon(InteractionEvent interactionEvent) => _icon;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            (_offered == null || _offered(interactionEvent)) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _serverDo(interactionEvent);
            }

            return false;
        }
    }

    /// <summary>What a plain click with a bare hand does: pull the lever, press the button, open the console.</summary>
    internal sealed class MachineUseVerb : MachineVerb, IUseInteraction
    {
        public MachineUseVerb(string variant, int priority, Sprite icon, Func<string> name, Action<InteractionEvent> serverDo,
            Func<InteractionEvent, bool> offered = null)
            : base(variant, priority, icon, name, serverDo, offered)
        {
        }
    }

    /// <summary>Work with the tool in hand.</summary>
    internal sealed class MachineToolVerb : MachineVerb, IToolInteraction
    {
        public MachineToolVerb(string variant, int priority, Sprite icon, Func<string> name, Action<InteractionEvent> serverDo,
            Func<InteractionEvent, bool> offered)
            : base(variant, priority, icon, name, serverDo, offered)
        {
        }
    }

    /// <summary>Offered in the radial menu only (/tg/'s alternate click).</summary>
    internal sealed class MachineMenuVerb : MachineVerb, IMenuOnlyInteraction
    {
        public MachineMenuVerb(string variant, int priority, Sprite icon, Func<string> name, Action<InteractionEvent> serverDo,
            Func<InteractionEvent, bool> offered = null)
            : base(variant, priority, icon, name, serverDo, offered)
        {
        }
    }
}
