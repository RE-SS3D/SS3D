using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// Feeds the vitals column (main-hud.md §5) from the local body every frame: health and body from the synced health
    /// the scanner reads (<see cref="HumanHealthController.Snapshot"/> and <see cref="HumanHealthController.DebugDetail"/>,
    /// worked out again only when either changes), internals from the switch the EVA chip reads
    /// (<see cref="EvaGearController"/>). The body icon's click examines yourself, as /tg/'s doll does (examine.md §2).
    /// The view owns it, so <c>MainHudSubSystem</c>, at its class-size ratchet, only passes the body in.
    /// </summary>
    public sealed class VitalsHud
    {
        private readonly VitalsPart[] _parts = new VitalsPart[HealthConstants.ZoneCount];
        private GameObject _player;
        private HumanHealthController _health;
        private EvaGearController _evaGear;
        private HealthSnapshot _vitals;
        private HealthDebugDetail _detail;
        private bool _read;

        public void Refresh(GameObject player, VitalsColumn column)
        {
            if (column == null)
            {
                return;
            }

            // Unity objects: a destroyed one compares equal to null.
            if (player != _player)
            {
                _player = player;
                _health = player != null ? player.GetComponentInChildren<HumanHealthController>() : null;
                _evaGear = player != null ? player.GetComponent<EvaGearController>() : null;
                _read = false;
            }

            if (_health == null)
            {
                column.SetShown(false);
                return;
            }

            column.SetShown(true);
            HealthSnapshot vitals = _health.Snapshot;
            HealthDebugDetail detail = _health.DebugDetail;
            if (!_read || !vitals.Equals(_vitals) || !detail.Equals(_detail))
            {
                _read = true;
                _vitals = vitals;
                _detail = detail;
                column.SetHealth(VitalsRules.Band(vitals.State, VitalsRules.HealthPercent(vitals, detail)));
                VitalsRules.Parts(vitals, detail, _parts);
                column.SetBody(_parts);
            }

            bool internalsOn = _evaGear != null && _evaGear.InternalsOn;
            column.SetInternals(VitalsRules.Internals(internalsOn, vitals.Environment));
        }

        /// <summary>Pins your own detailed examine, as holding examine over your model does, without aiming.</summary>
        public void ExamineSelf()
        {
            if (_player == null || !SubSystems.TryGet(out ExamineSubSystem examine))
            {
                return;
            }

            if (CharacterExamineTargetUtility.TryResolveFromTransform(_player.transform, out IExaminable self, out _))
            {
                examine.ShowDetailedExamine(self);
            }
        }
    }
}
