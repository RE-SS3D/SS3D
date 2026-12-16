using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>A sound the crystal plays with a warning, one per status (/tg/ <c>delam_progress</c>).</summary>
    public enum SupermatterAlarm : byte
    {
        None = 0,
        Warning = 1,
        Danger = 2,
        Emergency = 3,
        Delaminating = 4,
    }

    /// <summary>One line the crystal says on the radio.</summary>
    public readonly struct SupermatterRadioLine
    {
        public SupermatterRadioLine(string channelId, string text)
        {
            ChannelId = channelId;
            Text = text;
        }

        public string ChannelId { get; }

        public string Text { get; }
    }

    /// <summary>
    /// What the crystal says, and when, as it fails (electricity.md §2, /tg/ <c>_sm_delam.dm</c> <c>delam_progress</c>
    /// and <c>supermatter.dm</c> <c>count_down</c>). From damage 5 it warns Engineering at most once a minute; from
    /// damage 75 it warns Public every 30 s; healing fast from an emergency is announced once, on Public at most every
    /// six minutes. The final countdown is read out on Public every 5 s, then every second. Times are the crystal's
    /// own clock, so a paused atmos holds them.
    /// </summary>
    public sealed class SupermatterWarnings
    {
        public const string Sender = "Supermatter Monitor";
        public const string EngineeringChannelId = "Engineering";
        public const string PublicChannelId = "Public";

        /// <summary>/tg/ <c>SUPERMATTER_WARNING_DELAY</c>.</summary>
        public const float WarningDelaySeconds = 60f;

        /// <summary>/tg/ <c>SUPERMATTER_COMMON_RADIO_DELAY</c>: the healing message goes to Public at most this often.</summary>
        public const float CommonRadioDelaySeconds = 360f;

        /// <summary>/tg/ <c>SUPERMATTER_FAST_HEALING_RATE</c>: damage healed in one step that counts as fast.</summary>
        public const float FastHealingRate = 0.025f;

        public const string ImminentText = "CRYSTAL DELAMINATION IMMINENT! Integrity: {0}%";
        public const string FalteringText = "Danger! Crystal hyperstructure integrity faltering! Integrity: {0}%";
        public const string HealingText = "Crystalline hyperstructure returning to safe operating parameters. Integrity: {0}%";

        public const string CountdownStartText =
            "CRYSTAL DELAMINATION IMMINENT. The supermatter has reached critical integrity failure. Emergency causality destabilization field has been activated.";

        public const string CountdownAbortText =
            "Crystalline hyperstructure returning to safe operating parameters. Failsafe has been disengaged.";

        public const string CountdownRemainText = "{0} seconds remain before causality stabilization.";

        /// <summary>Below this many seconds the countdown reads out every second.</summary>
        public const int CountdownEverySecondBelow = 5;

        private float _lastWarning = float.NegativeInfinity;
        private float _commonReadyAt = float.NegativeInfinity;
        private int _lastCountdownSecond = -1;

        /// <summary>
        /// /tg/ <c>delam_progress</c>, after one model step. <paramref name="damageBefore"/> is the damage before that step
        /// (/tg/ <c>damage_archived</c>). Adds what to say to <paramref name="lines"/> and returns the alarm to play.
        /// </summary>
        public SupermatterAlarm AfterStep(float now, float damageBefore, float damage, SupermatterStatus status,
            List<SupermatterRadioLine> lines)
        {
            if (damage <= SupermatterConstants.WarningPoint)
                return SupermatterAlarm.None;

            if (now - _lastWarning < WarningDelaySeconds)
                return SupermatterAlarm.None;

            _lastWarning = now;
            string integrity = FormatIntegrity(damage);

            if (damageBefore - damage > FastHealingRate && damageBefore >= SupermatterConstants.EmergencyPoint)
            {
                lines.Add(new SupermatterRadioLine(TryTakeCommon(now) ? PublicChannelId : EngineeringChannelId,
                    string.Format(CultureInfo.InvariantCulture, HealingText, integrity)));
                return SupermatterAlarm.Warning;
            }

            SupermatterAlarm alarm = AlarmFor(status);
            if (damage >= SupermatterConstants.EmergencyPoint)
            {
                lines.Add(new SupermatterRadioLine(PublicChannelId,
                    string.Format(CultureInfo.InvariantCulture, ImminentText, integrity)));
                _lastWarning = now - WarningDelaySeconds / 2f;
            }
            else if (damageBefore > damage)
            {
                lines.Add(new SupermatterRadioLine(EngineeringChannelId,
                    string.Format(CultureInfo.InvariantCulture, HealingText, integrity)));
            }
            else
            {
                lines.Add(new SupermatterRadioLine(EngineeringChannelId,
                    string.Format(CultureInfo.InvariantCulture, FalteringText, integrity)));
            }

            return alarm;
        }

        /// <summary>
        /// /tg/ <c>count_down</c>'s readout, after the countdown's own step: the start and abort lines, then "15 seconds
        /// remain", "10 seconds remain", and 5 down to 0 one a second. All on Public.
        /// </summary>
        public void AfterCountdown(bool started, bool aborted, SupermatterCountdown countdown, List<SupermatterRadioLine> lines)
        {
            if (aborted)
            {
                _lastCountdownSecond = -1;
                lines.Add(new SupermatterRadioLine(PublicChannelId, CountdownAbortText));
                return;
            }

            if (started)
            {
                lines.Add(new SupermatterRadioLine(PublicChannelId, CountdownStartText));
                _lastCountdownSecond = Mathf.RoundToInt(SupermatterCountdown.DurationSeconds) + 1;
            }

            if (!countdown.Running && !countdown.Expired)
                return;

            int second = Mathf.CeilToInt(countdown.RemainingSeconds);
            for (int s = _lastCountdownSecond - 1; s >= second; s--)
            {
                if (s <= CountdownEverySecondBelow)
                    lines.Add(new SupermatterRadioLine(PublicChannelId, s.ToString(CultureInfo.InvariantCulture) + "..."));
                else if (s % 5 == 0)
                    lines.Add(new SupermatterRadioLine(PublicChannelId,
                        string.Format(CultureInfo.InvariantCulture, CountdownRemainText, s)));
            }

            _lastCountdownSecond = Mathf.Min(_lastCountdownSecond, second);
        }

        public static SupermatterAlarm AlarmFor(SupermatterStatus status) => status switch
        {
            SupermatterStatus.Delaminating => SupermatterAlarm.Delaminating,
            SupermatterStatus.Emergency => SupermatterAlarm.Emergency,
            SupermatterStatus.Danger => SupermatterAlarm.Danger,
            SupermatterStatus.Warning => SupermatterAlarm.Warning,
            _ => SupermatterAlarm.None,
        };

        /// <summary>/tg/ <c>round(get_integrity_percent(), 0.01)</c>.</summary>
        public static string FormatIntegrity(float damage) =>
            Mathf.Clamp(100f - damage, 0f, 100f).ToString("0.##", CultureInfo.InvariantCulture);

        private bool TryTakeCommon(float now)
        {
            if (now < _commonReadyAt)
                return false;

            _commonReadyAt = now + CommonRadioDelaySeconds;
            return true;
        }
    }
}
