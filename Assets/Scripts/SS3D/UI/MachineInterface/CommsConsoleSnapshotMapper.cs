using SS3D.Systems.Evacuation;

namespace SS3D.UI.MachineInterface
{
    public static class CommsConsoleSnapshotMapper
    {
        public static CommsConsoleViewModel ToViewModel(CommsConsoleSnapshot snapshot)
        {
            EvacPhase phase = (EvacPhase)snapshot.Phase;
            EvacRefusal call = (EvacRefusal)snapshot.CallRefusal;
            EvacRefusal recall = (EvacRefusal)snapshot.RecallRefusal;
            CommsConsoleViewModel model = new()
            {
                ModelLabel = snapshot.ModelLabel ?? string.Empty,
                LocationLabel = snapshot.LocationLabel ?? string.Empty,
                Powered = snapshot.Powered,
                CanCall = snapshot.Powered && call == EvacRefusal.None,
                CanRecall = snapshot.Powered && recall == EvacRefusal.None,
                RefusalSequence = snapshot.RefusalSequence,
                RefusalText = snapshot.RefusalText ?? string.Empty,
            };

            string dock = string.IsNullOrEmpty(snapshot.DockName) ? "the station" : snapshot.DockName;
            model.Badge = EvacText.Clock(snapshot.SecondsLeft);
            switch (phase)
            {
                case EvacPhase.Called:
                    model.Headline = "Shuttle on its way";
                    model.Explanation = $"It docks at {dock}. " + (snapshot.RecallLocked
                        ? "The call was automatic: it can't be recalled."
                        : "It can be recalled until it docks.");
                    model.Tone = StatusTone.Warning;
                    break;
                case EvacPhase.Docked:
                    model.Headline = "Shuttle docked";
                    model.Explanation = $"Board at {dock}. It leaves when the countdown ends and waits for nobody.";
                    model.Tone = StatusTone.Danger;
                    break;
                case EvacPhase.InTransit:
                    model.Headline = "Shuttle in transit";
                    model.Explanation = "It has left for CentCom.";
                    model.Tone = StatusTone.Info;
                    break;
                case EvacPhase.Arrived:
                    model.Headline = "Shuttle at CentCom";
                    model.Badge = "Arrived";
                    model.Explanation = "The evacuation is over.";
                    model.Tone = StatusTone.Success;
                    break;
                case EvacPhase.Returning:
                    model.Headline = "Shuttle recalled";
                    model.Explanation = "It is flying back to CentCom, and can be called again once it is there.";
                    model.Tone = StatusTone.Info;
                    break;
                default:
                    model.Headline = "Shuttle at CentCom";
                    model.Badge = "Standby";
                    model.Explanation = "Calling it starts the evacuation, and the whole station hears of it.";
                    model.Tone = StatusTone.Neutral;
                    break;
            }

            if (call != EvacRefusal.None && recall != EvacRefusal.None && phase == EvacPhase.Idle)
            {
                model.WhyNot = EvacText.Refusal(call);
            }

            return model;
        }
    }
}
