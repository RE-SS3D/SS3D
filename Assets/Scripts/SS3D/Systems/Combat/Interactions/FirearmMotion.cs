using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// A pistol's slide as a share of its travel (0 forward at rest, 1 all the way back). A shot kicks it back and it returns; the
    /// last round of a magazine leaves it locked back until it is released. Pure state with no scene in it, so a test can step it.
    /// </summary>
    public struct SlideMotion
    {
        /// <summary>Shares per second the slide goes back at: the whole way in a thirtieth of a second.</summary>
        public const float BackSpeed = 30f;

        /// <summary>Shares per second it comes forward at after a shot.</summary>
        public const float ForwardSpeed = 8f;

        /// <summary>Shares per second it snaps forward at when released.</summary>
        public const float ReleaseSpeed = 20f;

        private float _target;
        private float _speed;
        private bool _returnWhenBack;

        /// <summary>How far back the slide is now, 0 to 1.</summary>
        public float Share { get; private set; }

        /// <summary>Held back, waiting for a <see cref="Release"/>: the magazine ran dry.</summary>
        public bool Locked => _target >= 1f && !_returnWhenBack;

        /// <summary>A round was fired: the slide goes back and returns, or (<paramref name="lastRound"/>) stays back.</summary>
        public void Kick(bool lastRound, float kickShare)
        {
            _target = lastRound ? 1f : Mathf.Clamp(Mathf.Max(kickShare, Share), 0f, 1f);
            _speed = BackSpeed;
            _returnWhenBack = !lastRound;
        }

        /// <summary>Holds the slide back at once, as a gun that is empty when first seen.</summary>
        public void Lock()
        {
            Share = 1f;
            _target = 1f;
            _speed = 0f;
            _returnWhenBack = false;
        }

        /// <summary>Lets a locked slide go forward.</summary>
        public void Release()
        {
            _target = 0f;
            _speed = ReleaseSpeed;
            _returnWhenBack = false;
        }

        /// <summary>
        /// A hand holds the slide back at <paramref name="share"/> (never forward of where it is: a locked slide stays locked) until it is
        /// released.
        /// </summary>
        public void Pull(float share)
        {
            Share = Mathf.Max(Share, Mathf.Clamp01(share));
            _target = Share;
            _speed = 0f;
            _returnWhenBack = false;
        }

        public void Advance(float deltaSeconds)
        {
            Share = Mathf.MoveTowards(Share, _target, _speed * Mathf.Max(0f, deltaSeconds));
            if (_returnWhenBack && Mathf.Approximately(Share, _target))
            {
                _target = 0f;
                _speed = ForwardSpeed;
                _returnWhenBack = false;
            }
        }
    }

    /// <summary>
    /// What a pistol's magazine and slide do during a reload, by how far into the reload it is (0 to 1): the magazine slides out of the
    /// grip once a hand is on it, is away while the new one is brought, then slides in and seats at the share the mag-in sound plays;
    /// the slide is then pulled back by the hand and let go at the share the cock sound plays.
    /// </summary>
    public static class ReloadMotion
    {
        /// <summary>The hand is on the magazine and starts taking it out.</summary>
        public const float OutStartShare = 0.1f;

        /// <summary>The magazine is all the way out of the grip by now.</summary>
        public const float OutShare = 0.25f;

        /// <summary>The new magazine starts coming up into the grip.</summary>
        public const float InStartShare = 0.4f;

        /// <summary>The new magazine is seated (<see cref="RangedWeaponItemExtension.PistolMagazineInShare"/>: the mag-in sound).</summary>
        public const float SeatedShare = RangedWeaponItemExtension.PistolMagazineInShare;

        /// <summary>The hand is on the slide and starts pulling it back.</summary>
        public const float PullStartShare = 0.75f;

        /// <summary>The slide is let go (<see cref="RangedWeaponItemExtension.PistolCockShare"/>: the cock sound).</summary>
        public const float RackShare = RangedWeaponItemExtension.PistolCockShare;

        /// <summary>How far back the hand pulls the slide, as a share of its travel (all the way is a locked slide).</summary>
        public const float PullShare = 0.9f;

        /// <summary>How long the short version for a gun nobody sees reload takes: only the magazine going in and the slide.</summary>
        public const float SeatSeconds = 0.5f;

        /// <summary>How far out of the grip the magazine is at <paramref name="progress"/>: 0 seated, 1 clear of the gun.</summary>
        public static float MagazineOut(float progress)
        {
            if (progress <= 0f)
            {
                return 0f;
            }

            if (progress <= OutStartShare)
            {
                return 0f;
            }

            if (progress < OutShare)
            {
                return ProceduralMathSmooth((progress - OutStartShare) / (OutShare - OutStartShare));
            }

            if (progress < InStartShare)
            {
                return 1f;
            }

            if (progress < SeatedShare)
            {
                return 1f - ProceduralMathSmooth((progress - InStartShare) / (SeatedShare - InStartShare));
            }

            return 0f;
        }

        /// <summary>How far back the hand has pulled the slide at <paramref name="progress"/>, as a share of its travel (0 before it starts).</summary>
        public static float SlidePull(float progress)
        {
            return PullShare * ProceduralMathSmooth((progress - PullStartShare) / (RackShare - PullStartShare));
        }

        /// <summary>The magazine is out of sight: the old one gone, the new one not yet at the grip.</summary>
        public static bool MagazineAway(float progress) => progress >= OutShare && progress < InStartShare;

        private static float ProceduralMathSmooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
    }
}
