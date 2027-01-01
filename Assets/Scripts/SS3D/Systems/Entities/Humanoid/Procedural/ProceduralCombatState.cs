using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A one-shot the body plays, as the snapshot's <see cref="AnimationTriggerId"/>.</summary>
    public enum ProceduralAction
    {
        None = 0,
        /// <summary>A melee swing; <see cref="ProceduralCombatState.ActionVariant"/> picks it (<see cref="MeleeSwingAnimation.Variants"/>).</summary>
        Swing = 1,
        /// <summary>A throw; <see cref="ProceduralCombatState.ActionVariant"/> picks it (<see cref="ThrowAnimation.Variants"/>).</summary>
        Throw = 2,
        /// <summary>
        /// An interaction one-shot; <see cref="ProceduralCombatState.ActionVariant"/> picks its clip (<see cref="InteractionAnimation.All"/>,
        /// after the moving fallback of <see cref="InteractionAnimation.ResolvePlayback"/>). The held loops (kneel, wall work) are
        /// state instead: <see cref="ProceduralCombatState.Kneeling"/> and <see cref="ProceduralCombatState.WorkingAtWall"/>.
        /// </summary>
        Interact = 3,
        /// <summary>
        /// The rifle reload (<c>RifleReloadClipTiming</c>). Plays only in <see cref="HumanoidCombatMode.Ranged"/> with a rifle, as the
        /// controller's transition requires (the pistol has no reload clip).
        /// </summary>
        Reload = 4,
        /// <summary>The injured wave (<see cref="ProceduralBodyState.WaveSequence"/>, not this state): a whole-body one-shot while limping.</summary>
        Wave = 5,
    }

    /// <summary>
    /// What the body is doing with its hands and eyes, the procedural counterpart of the combat fields of
    /// <see cref="BodyAnimationSnapshot"/>: the stance, the pistol hold, which hand holds the gun, where to aim, and the
    /// action it plays.
    /// </summary>
    public struct ProceduralCombatState
    {
        /// <summary>The last action started. A new one starts each time <see cref="ActionSequence"/> changes.</summary>
        public ProceduralAction Action;
        public byte ActionVariant;
        /// <summary>Changes for every new action, as the snapshot's trigger sequence does (a repeat restarts the action).</summary>
        public int ActionSequence;
        /// <summary>
        /// Changes for every shot fired, as the game's muzzle flash reaches every peer: each change kicks the body's recoil once
        /// (in <see cref="HumanoidCombatMode.Ranged"/> with a gun).
        /// </summary>
        public int ShotSequence;
        /// <summary>
        /// How hard each shot kicks, as a multiple of the stance's own recoil: the held gun's <c>ShotEffects.BodyKick</c>. 0 (unset)
        /// reads as 1.
        /// </summary>
        public float ShotKickScale;
        /// <summary>
        /// Changes for every hit reaction, as the game's Flinch trigger does (a stagger sends one too): each change jolts the
        /// body once, by <see cref="FlinchStrength"/>, or as a stagger when <see cref="Staggered"/> is set with it.
        /// </summary>
        public int FlinchSequence;
        /// <summary>Goes up with each hug, pat or shake the body gets (<see cref="TouchReaction"/>); it comes from <see cref="HitDirection"/>.</summary>
        public int TouchSequence;
        public HelpTouch Touch;
        /// <summary>Whoever touches it does so with their left hand.</summary>
        public bool TouchLeftHanded;
        /// <summary>The body's own hands hold nothing, so they can hold a hugger back.</summary>
        public bool TouchLeftFree;
        public bool TouchRightFree;
        /// <summary>The hit's flinch strength, 0 to 3 (the game's <c>HitReaction.FlinchStrength</c>; a stagger sends 3).</summary>
        public byte FlinchStrength;
        /// <summary>
        /// The body is staggered (the game's <c>BodyState.Staggered</c>, for the server's stagger time): it stumbles one step
        /// when this starts, the action playing is cut off, and no action or held loop starts until it ends.
        /// </summary>
        public bool Staggered;
        /// <summary>The hit was a melee blow: the body holds a moment as it gives way (<see cref="ProceduralBodySettings.HitPauseSeconds"/>).</summary>
        public bool FlinchHolds;
        /// <summary>The hit has a direction; without it a hit comes from the front.</summary>
        public bool HasHitDirection;
        /// <summary>Which way the hit travels, world space: it pushes the body this way.</summary>
        public Vector3 HitDirection;
        /// <summary>A swing's windup, seconds (the weapon's, scaled by exertion; 0 plays at natural speed).</summary>
        public float ActionWindup;
        /// <summary>
        /// The action has a point to reach: a swing pulls the weapon's striking end toward it, a throw turns the torso
        /// toward it, an interaction turns the torso toward it and puts the hand on it at contact.
        /// </summary>
        public bool HasActionTarget;
        /// <summary>
        /// What the swing would meet now; the frame it comes to its contact in decides. Anything but the floor or the air holds it there
        /// and kicks back up its arm (<see cref="StrikeKickback"/>), and the air lets the body carry on past (<see cref="SwingWeight"/>).
        /// </summary>
        public SwingContact Contact;
        /// <summary>How hard what the body swings kicks back, as a multiple (<see cref="StrikeKickback.HeftOf"/>). 0 (unset) reads as 1.</summary>
        public float StrikeHeft;
        /// <summary>
        /// World point the action reaches for: the aimed zone of a swing, where a throw lands, the item or surface an
        /// interaction touches. The game's bridge fills what it knows (<c>ProceduralGameBody.Actions</c>).
        /// </summary>
        public Vector3 ActionTarget;
        /// <summary>How far short of <see cref="ActionTarget"/> an interaction's hand stops, metres: what it holds gets there, not the hand.</summary>
        public float Standoff;
        /// <summary>The interaction is done to someone at arm's length with what the hand holds: the body steps in to them (<see cref="TouchStep"/>).</summary>
        public bool StepsIn;
        /// <summary>The interaction's hand stays on the target once it is there, until this ends (food at someone's mouth).</summary>
        public bool HoldsReach;
        /// <summary>
        /// The body bends down (<see cref="HumanoidReachIk"/>'s reach, not an action here) to someone on the floor at
        /// <see cref="BendPoint"/>, so it steps in to them, by at most <see cref="BendRoom"/> metres.
        /// </summary>
        public bool BendsTo;
        public Vector3 BendPoint;
        public float BendRoom;
        /// <summary>
        /// The body readies a throw (throw mode) until it throws: toward <see cref="ThrowAimYaw"/> and
        /// <see cref="ThrowAimPitch"/>, as the throw <see cref="ThrowReadyVariant"/>, wound back by <see cref="ThrowReach"/>.
        /// </summary>
        public bool ThrowReady;
        public byte ThrowReadyVariant;
        /// <summary>How far the target is, as a share of the item's range.</summary>
        public float ThrowReach;
        public float ThrowAimYaw;
        public float ThrowAimPitch;
        /// <summary>Down on one knee, working (the game's <c>InteractKneel</c>): the kneel loop holds the whole body.</summary>
        public bool Kneeling;
        /// <summary>Both hands working at a wall (the game's <c>InteractWork</c>): the wall-work loop holds the whole body.</summary>
        public bool WorkingAtWall;
        /// <summary>The held weapon's striking end (its far end), if any; fists strike with the knuckles.</summary>
        public Transform StrikePoint;
        public HumanoidCombatMode Mode;
        /// <summary>
        /// A swing in Harm without an aimed gun: the body stands in the Peaceful pose (<see cref="HumanoidCombatModeExtensions.ShownStance"/>)
        /// but its torso and head turn to the aim until the swing is over (all through Harm until the owner, 2026-12-25), more heavily than a combat stance's (<see cref="ProceduralBodySettings.HarmPitchShare"/>,
        /// <see cref="ProceduralBodySettings.HarmHeadLookWeight"/>), and do not lead into the walk.
        /// </summary>
        public bool FollowsAim;
        /// <summary>A gun is wielded, aimed or not: its swing plays the Punch for now (the owner, 2026-12-08).</summary>
        public bool WieldsGun;
        /// <summary>What the active hand holds (the game's <c>ArmHold</c>): a melee <see cref="ArmHoldPose.Weapon"/> is raised ready.</summary>
        public ArmHoldPose ArmHold;
        /// <summary>
        /// The action clip an interaction plays in place of its own: the held item's (the drink's). Null for the interaction's own.
        /// </summary>
        public string ActionClip;
        /// <summary>With <see cref="HumanoidCombatMode.Ranged"/>: the gun is held as a pistol (arms out to a grip on the aim line).</summary>
        public bool PistolHold;
        /// <summary>
        /// With <see cref="HumanoidCombatMode.Ranged"/>: the gun is aimed with one hand from the hip, whatever it is (the hip
        /// hold of a gun that is not a pistol: the gun hand reaches out by arm IK to a point at the hip on the aim line, the gun
        /// hangs from it by its one-handed grip, and the other hand takes no part in it and swings free). A pistol aimed with one
        /// hand keeps the pistol's own hold (<see cref="PistolHold"/> and <see cref="OffHandBusy"/>).
        /// </summary>
        public bool OneHanded;
        /// <summary>The gun is held as a pistol (arms out to a grip on the aim line), not from the hip.</summary>
        public readonly bool PistolStance => Mode == HumanoidCombatMode.Ranged && PistolHold && !OneHanded;
        /// <summary>
        /// A pistol aimed with one hand, the other holding something else or off it (<see cref="OffHandBusy"/>): held out on the aim
        /// line by that arm alone, in the standing stance, not in the two-handed pistol stance's captured pose.
        /// </summary>
        public readonly bool PistolOneHanded => PistolStance && OffHandBusy;
        /// <summary>The gun is held from the hip with one hand (<see cref="OneHanded"/>).</summary>
        public readonly bool HipHold => Mode == HumanoidCombatMode.Ranged && OneHanded;
        /// <summary>
        /// The gun is held in one hand, from the hip (<see cref="HipHold"/>) or as a pistol held out with the other hand busy
        /// (<see cref="PistolOneHanded"/>): the hold it hangs from the hand by, and the hand pose it takes, are its own one-handed ones
        /// (<see cref="HeldItemSituation.AimOneHanded"/>), not the two-handed aim's.
        /// </summary>
        public readonly bool GunInOneHand => HipHold || PistolOneHanded;
        /// <summary>
        /// The gun hand turns at the wrist to bring the muzzle back onto the aim after the hold's arm turns (<see cref="AimLayer.ReaimGunHand"/>).
        /// A gun from the hip only where the body can't turn to the aim: its arm turns are made for one straight ahead.
        /// </summary>
        public readonly bool ReaimsGunHand => DualWield || PistolOneHanded || (HipHold && AimLimit.Limits);
        /// <summary>The held weapon is in the left hand (the game's <c>MirrorUpperBody</c>).</summary>
        public bool WeaponInLeftHand;
        /// <summary>With a pistol: the other hand holds something, so it leaves the grip and swings free.</summary>
        public bool OffHandBusy;
        public bool HasAimPoint;
        /// <summary>World point the body aims at.</summary>
        public Vector3 AimPoint;
        /// <summary>How far round the body may aim, when what it sits on doesn't turn with it; the default limits nothing.</summary>
        public AimLimit AimLimit;
        /// <summary>
        /// The body looks at a spot out of combat (its owner holds the look button, in Help intent): the head turns toward
        /// <see cref="LookPoint"/>. In a combat stance the aim's own head look wins.
        /// </summary>
        public bool HasLookPoint;
        /// <summary>World point the head looks at.</summary>
        public Vector3 LookPoint;
        /// <summary>The held gun's muzzle, if any: the rifle aim turns the torso until it points at <see cref="AimPoint"/>.</summary>
        public Transform Muzzle;
        /// <summary>
        /// A second gun in the other hand, aimed alongside the held one (two pistols held out together, or two guns from the hip):
        /// its muzzle, null when one gun is held. That arm takes the gun hand's pose on its own side and the held gun has no
        /// support hand.
        /// </summary>
        public Transform OffHandMuzzle;
        /// <summary>Two guns are aimed at once, one in each hand (<see cref="OffHandMuzzle"/>), each as a pistol held out or from the hip.</summary>
        public readonly bool DualWield => OffHandMuzzle != null && (PistolStance || HipHold);
        /// <summary>
        /// While <see cref="DualWield"/>: each hand moves by this from where it reaches the body's dual wield grip, metres: x out from the
        /// centre line, y further below the aim line, z further out along it (<see cref="HeldItemDualWield.Offset"/>, the held item's own).
        /// </summary>
        public Vector3 DualOffset;
        /// <summary>
        /// Where the holding hand grips the item when the item is placed by the body (a transform on the item): that hand
        /// reaches it by IK and takes its rotation. Null when the item hangs from the hand.
        /// </summary>
        public Transform PrimaryGrip;
        /// <summary>
        /// Where the other hand holds the held item (its hand bone pose, a transform on the item); null when one hand
        /// holds it. That hand reaches it by IK and takes its rotation.
        /// </summary>
        public Transform SecondaryGrip;
        /// <summary>The holding hand's finger shape on the item (null: the stance's own fingers).</summary>
        public HandShape PrimaryFingers;
        /// <summary>The other hand's finger shape at <see cref="SecondaryGrip"/>.</summary>
        public HandShape SecondaryFingers;
        /// <summary>
        /// Gripping finger local rotations per hand (<see cref="HeldItemPoseLibrary.GripBase"/>) the shapes start from;
        /// null keeps the pose's fingers as the base.
        /// </summary>
        public Quaternion[] GripBaseLeft;
        public Quaternion[] GripBaseRight;
    }
}
