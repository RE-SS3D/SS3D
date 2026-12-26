using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The communications console: the evacuation's state, and call and recall behind a second press. The question asked
    /// between the two is this viewer's own; everything else comes from the server.
    /// </summary>
    public sealed class CommsConsoleBinder : IMachineInterfaceBinder
    {
        private const string HiddenClass = "comms--hidden";

        public event Action CloseRequested;

        // The page only sends actions.
        public event Action<byte, bool> BoolControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, float> NumericControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly Label _location;
        private readonly StatusBanner _status;
        private readonly VisualElement _choices;
        private readonly SteelButton _call;
        private readonly SteelButton _recall;
        private readonly Label _whyNot;
        private readonly VisualElement _question;
        private readonly Label _questionText;
        private readonly SteelButton _confirm;
        private readonly SteelButton _cancel;
        private readonly Label _refusal;

        private CommsConsoleViewModel _model;
        private byte? _asked;
        private bool _bound;
        private int _seenRefusal;

        public CommsConsoleBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell");
            _location = root.Q<Label>("location");
            _status = root.Q<StatusBanner>("status");
            _choices = root.Q<VisualElement>("choices");
            _call = root.Q<SteelButton>("call");
            _recall = root.Q<SteelButton>("recall");
            _whyNot = root.Q<Label>("why-not");
            _question = root.Q<VisualElement>("question");
            _questionText = root.Q<Label>("question-text");
            _confirm = root.Q<SteelButton>("confirm");
            _cancel = root.Q<SteelButton>("cancel");
            _refusal = root.Q<Label>("refusal");

            _shell.CloseClicked += HandleClose;
            _call.Clicked += AskCall;
            _recall.Clicked += AskRecall;
            _confirm.Clicked += Confirm;
            _cancel.Clicked += Cancel;
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not CommsConsoleViewModel model)
                return;

            _model = model;
            _shell.ModelLabel = model.ModelLabel;
            _shell.PowerOk = model.Powered;
            _location.text = model.LocationLabel;
            _status.SetContent(model.Headline, model.Badge, model.Explanation, model.Tone);
            _call.Disabled = !model.CanCall;
            _recall.Disabled = !model.CanRecall;
            _whyNot.text = model.WhyNot;
            _whyNot.EnableInClassList(HiddenClass, model.WhyNot.Length == 0);

            // A refusal from before this panel opened isn't about its viewer.
            if (!_bound)
                _seenRefusal = model.RefusalSequence;
            _bound = true;
            bool refused = model.RefusalText.Length > 0 && model.RefusalSequence != _seenRefusal;
            _refusal.text = refused ? model.RefusalText : string.Empty;
            _refusal.EnableInClassList(HiddenClass, !refused);

            ShowQuestion();
        }

        public void Disconnect()
        {
            _shell.CloseClicked -= HandleClose;
            _call.Clicked -= AskCall;
            _recall.Clicked -= AskRecall;
            _confirm.Clicked -= Confirm;
            _cancel.Clicked -= Cancel;
        }

        private void AskCall() => Ask(MachineInterfaceControlIds.Comms.Call);

        private void AskRecall() => Ask(MachineInterfaceControlIds.Comms.Recall);

        private void Ask(byte control)
        {
            _asked = control;
            _seenRefusal = _model?.RefusalSequence ?? 0;
            _refusal.AddToClassList(HiddenClass);
            ShowQuestion();
        }

        private void Confirm()
        {
            byte? asked = _asked;
            Cancel();
            if (asked != null)
                ActionControlChanged?.Invoke(asked.Value, 0);
        }

        private void Cancel()
        {
            _asked = null;
            ShowQuestion();
        }

        /// <summary>Takes the question back once it no longer makes sense, as when someone else called meanwhile.</summary>
        private void ShowQuestion()
        {
            bool calling = _asked == MachineInterfaceControlIds.Comms.Call;
            if (_model == null || !(calling ? _model.CanCall : _model.CanRecall))
                _asked = null;

            bool asking = _asked != null;
            _choices.EnableInClassList(HiddenClass, asking);
            _question.EnableInClassList(HiddenClass, !asking);
            if (!asking)
                return;

            _questionText.text = calling
                ? "Call the evacuation shuttle? The round ends when it reaches CentCom."
                : "Recall the shuttle? No other can be called until it is back.";
            _confirm.Text = calling ? "Confirm call" : "Confirm recall";
        }

        private void HandleClose() => CloseRequested?.Invoke();
    }
}
