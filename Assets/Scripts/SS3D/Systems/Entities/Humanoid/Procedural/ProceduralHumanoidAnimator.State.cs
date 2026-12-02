using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the body is doing, read from its layers, and the root moves it asks for: for the game's bridge, the viewer and
    /// the tests.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>The key pose the stance is in or blending toward.</summary>
        public string StanceName => _stances.Target != null ? _stances.Target.Name : null;

        /// <summary>
        /// Degrees between where the held gun's muzzle points and the aim point after this frame's aim (the rifle
        /// correction and the pistol grip); negative when there is no gun or no aim to measure.
        /// </summary>
        public float AimErrorDegrees => _aim.Error;

        /// <summary>How much the body limps now, 0 to 1 (eased toward <see cref="LimpModel.LimpAmount"/>).</summary>
        public float Limp => _limp.Amount;

        /// <summary>How far the Injured stance holds the base now, 0 to 1.</summary>
        public float InjuredBlend => _limp.InjuredBlend;

        /// <summary>The hurting overlay's weight now.</summary>
        public float HurtingOverlayWeight => _hurting.Weight;

        /// <summary>Where the body is between standing and lying.</summary>
        public ProceduralFloorPhase FloorPhase => _floor.Timeline.Phase;

        /// <summary>How much of the body the floor pose holds (1 from the fall until the get-up hands back).</summary>
        public float FloorWeight => _floor.Timeline.Weight;

        /// <summary>Lying (or last lay) face up.</summary>
        public bool FloorFaceUp => _floor.Timeline.FaceUp;

        /// <summary>The playing fall or get-up and its clock, seconds (null outside them).</summary>
        public string FloorOneShotName => _floor.Timeline.OneShot?.Source.Name;

        public float FloorClock => _floor.Timeline.Clock;

        /// <summary>How far the prone aim has come in (0 to 1), and how far off the aim the muzzle points, degrees (-1: not aiming).</summary>
        public float ProneAim => _floor.ProneAim.Amount;

        public float ProneAimError => _floor.ProneAim.Error;

        /// <summary>How much of the crawl the lying pose shows (0 still, 1 crawling at full speed).</summary>
        public float CrawlWeight => _floor.Timeline.CrawlWeight;

        /// <summary>
        /// The game would let the body move now (its controller is on): standing, lying or crawling, and from a get-up's control
        /// return; not while it falls, blends, rolls or gets up. For the viewer's driver.
        /// </summary>
        public bool BodyCanMove => _floor.Timeline.BodyCanMove;

        /// <summary>The root travel the body asks for since the last call (a fall's), world space: whatever moves the root applies it.</summary>
        public Vector3 TakeRootTravel() => _floor.TakeRootTravel();

        /// <summary>
        /// The body moved its root itself since the last call, lining a lying or get-up pose up with where the body lies, as the
        /// game's bone blend does: by <paramref name="shift"/> (world) and <paramref name="turn"/> degrees about up.
        /// </summary>
        public bool TakeRootShift(out Vector3 shift, out float turn) => _floor.TakeRootShift(out shift, out turn);

        /// <summary>Stands the body straight up with no get-up (a restart).</summary>
        public void ResetFloor() => _floor.Reset();
    }
}
