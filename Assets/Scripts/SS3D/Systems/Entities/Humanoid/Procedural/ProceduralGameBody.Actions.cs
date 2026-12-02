using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The game's actions (melee swings, throws, interactions, shots and the reload, flinches, staggers and the injured
    /// wave) are not ported to the procedural body yet. While the Animator plays one, or a shot kicks the arms, its pose
    /// shows instead, faded in over <see cref="ActionFadeSeconds"/>.
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        /// <summary>Quicker than <see cref="CoverFadeSeconds"/>, so an action's start shows.</summary>
        private const float ActionFadeSeconds = 0.1f;

        /// <summary>The Animator's action states, per layer: Base, Upper Body, Additive, Full Body Override.</summary>
        private static readonly int[][] ActionStates =
        {
            Hashes("Attack Swing", "Fire Rifle", "Reload Rifle", "Flinch GettingHit", "Flinch Melee", "Flinch Ranged", "Injured Wave",
                "Interact Floor Pickup", "Interact Floor Put Down", "Interact Kneel", "Interact Wall Work"),
            Hashes("Attack Swing", "Attack Swing Backhand", "Attack Swing Downward", "Attack Stab", "Attack Downward", "Attack Kick",
                "Throw", "Throw Grenade", "Fire Rifle", "Reload Rifle", "Interact Reach", "Interact Reach Return", "Interact Door Reach",
                "Interact Door Reach Return", "Interact Locker Open", "Interact Locker Close", "Interact Locker Tap",
                "Interact Locker Tap Return", "Interact Light Switch", "Interact Light Switch Return"),
            Hashes("Flinch"),
            Hashes(),
        };

        /// <summary>The last shot's kick shows until then (<see cref="Time.time"/>): a pistol's is no Animator state.</summary>
        private float _shotUntil;

        private void SubscribeActions()
        {
            if (_ik != null)
            {
                _ik.OnShotKick += OnShot;
            }
        }

        private void UnsubscribeActions()
        {
            if (_ik != null)
            {
                _ik.OnShotKick -= OnShot;
            }
        }

        private void OnShot() => _shotUntil = Time.time + PistolStanceAnimation.ShotKickTotalSeconds;

        private bool PlaysAction() => Time.time < _shotUntil || (_gameAnimator.enabled && AnimatorPlays(ActionStates));
    }
}
