using SS3D.Systems.Inputs;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// Keeps the keyboard to a text field of a machine window while it is typed in (<see cref="InputTextEntryScope"/>), and
    /// a moment longer, so the Escape that left it opens no menu. Gives it back when the field goes with its window.
    /// </summary>
    public sealed class PanelTextEntry
    {
        private const long ReleaseMs = 50;

        private readonly InputTextEntryScope _scope = new();
        private readonly TextField _field;

        public PanelTextEntry(TextField field)
        {
            _field = field;
            _field.RegisterCallback<FocusInEvent>(_ => _scope.Enter());
            _field.RegisterCallback<FocusOutEvent>(_ => _field.schedule.Execute(ReleaseIfLeft).ExecuteLater(ReleaseMs));
            _field.RegisterCallback<DetachFromPanelEvent>(_ => _scope.Exit());
        }

        public void Release() => _scope.Exit();

        private void ReleaseIfLeft()
        {
            VisualElement focused = _field.focusController?.focusedElement as VisualElement;
            if (focused == null || (focused != _field && !_field.Contains(focused)))
            {
                _scope.Exit();
            }
        }
    }
}
