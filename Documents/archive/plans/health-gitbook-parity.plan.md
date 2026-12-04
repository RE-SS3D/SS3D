---
name: Health GitBook parity
overview: Four independently shippable health slices adapted from the original GitBook health design — blood bands and blood capacity, brute subtypes, a localized arm-wound drop, and lungs/posture — each deterministic and inside the current seven-zone model
todos:
  - id: lung-oxy-formula
    content: "[blind] Slice 4a: HealthSimulation.TickPools oxy delta = min(base(r) + 2·Base·(1 − A·Ls), +Base) + low-blood term, Ls = stored lung function; keep the A·Ls ≤ 0 vacuum branch. EditMode: equals today's formula at Ls=1, A=1 for r ∈ {1, 0.8, 0.6, 0.45}; the A × L table; existing bleed sequences in HealthSimulationTests unchanged"
    status: done
  - id: lung-compensation
    content: "[blind] Slice 4a: BreathOxygenMoles draws min(1, 2L); HealthSnapshot.LungFunction01; HealthPersonalAudioMapper breathing from 1 − LungFunction01 (max-merged); self-examine 'you're short of breath' at L ≤ 0.5; ProtocolVersion bump"
    status: done
  - id: lung-lateral
    content: "[blind] Slice 4a: HitSide {Center, Left, Right} on MeleeDamagePacket; ZoneTargetResolver.LateralSide (±0.05 m dead band); melee TryResolveConnectHit uses the TryResolveHoverZone hitPoint overload; ranged passes impactPoint; both ServerApplyLivingHit overloads take side = Center by default; chest/groin hits damage same-side lung 1.5×, other 0.5×. EditMode tests"
    status: done
  - id: subtype-data
    content: "[blind] Slice 2: enum BruteType {Blunt = 0, Slash, Piercing} on MeleeDamagePacket and both weapon profiles; CanSever becomes derived (BruteType == Slash); static profiles: Fists/Improvised/Crowbar/StunBaton Blunt, KitchenKnife/Hatchet Slash, ranged Piercing; blast and `hurt` Blunt (hurt gains optional subtype arg)"
    status: done
  - id: subtype-sim
    content: "[blind] Slice 2: ZoneDamageState.BleedBias (slash 1.5, piercing 1.0, blunt 0.5) and BluntShare as brute-weighted blends, reset at Brute 0; HealthSimulation.RefreshBleeding replaces the four BleedingRateForSeverity re-derivation sites; limb severity input = Brute × (1 + 0.15·BluntShare); ProtocolVersion bump. EditMode DamageSubtypeTests; ShockSimulationTests unchanged; M4 sequence raises HighShock before any oxy flag"
    status: done
  - id: subtype-asset-audit
    content: "[blind] Slice 2: EditMode asset audit — every prefab with a Melee/RangedWeaponProfile component (hand prefabs included) has the BruteType of its static profile"
    status: done
  - id: blood-capacity
    content: "[blind] Slice 1: SystemicPools.BloodCapacity (1.0 = healthy); ratio stays current/capacity; bleed drain and transfusion are fixed amounts ÷ capacity; sever removes arm 5% / leg 16% of capacity and the limb's blood with it (ratio unchanged); head excluded; HealthConstants comment updated; ProtocolVersion bump. EditMode BloodCapacityTests (ratio unchanged on every sever; severed leg 25±1 ticks, arm 29±1 to ≤ 0.40)"
    status: done
  - id: blood-bands
    content: "[blind] Slice 1: below 0.6 → CanSprint false and speed = limbFactor × min(stumble, 0.85); self-examine 'you feel light-headed' (< 0.8) / 'you feel faint and cold' (< 0.6); onlooker 'looks pale' (< 0.6, only without the shock line). No new alert or ScreenEffectType. EditMode BloodBandTests"
    status: done
  - id: blood-command
    content: "[blind] Slice 1: dev console `blood <target> <ratio>` at hurt/heal permission, no-op on invincible bodies; listed in ingame-console map"
    status: done
  - id: arm-drop
    content: "[blind] Slice 3: ApplyDamage computes the arms whose brute hit crossed into Severe and passes the mask to HealthBodyPresentation.DropHeldItems; skipped when Downed; environment and napalm burn never trigger it. EditMode mask tests"
    status: done
  - id: posture-regen
    content: "[blind] Slice 4b: StaminaController regen × posture: Downed 1.75 (crawling or still) > still 1.25 > moving 1.0; timed knockdown excluded; stillness from server-observed planar displacement (< 0.1 m/s), never client-reported velocity. First step: confirm the server transform is authoritative under HumanoidPredictedMovement. StaminaTests cases"
    status: done
  - id: docs-sync
    content: "[blind] update-system-docs: health, health-anatomy-map, stamina, combat, ingame-console maps; plan status in architecture INDEX"
    status: done
  - id: rig-prefabs
    content: "[rig] Re-run MeleePrefabSetup and RangedPrefabSetup so prefabs serialize BruteType; asset audit green"
    status: done
  - id: rig-scenarios
    content: "[rig] ArmWoundScenarios (Combat): stripped dummy with a Stechkin, 3 × 18 piercing to the right arm empties the right hand, left kept; Downed case keeps it. Re-run scenarios:Combat, scenarios:Medical, scenarios:Environment"
    status: done
  - id: rig-mppm
    content: "[rig] mppm 'bloodloss' host/client pair: host sets the remote's blood to 0.5 (`blood_client`, the `blood` command's call); remote snapshot reads CanSprint false and speed ≤ 0.85, sprint input stays at walk, and sprints again at 1. Hand check (owner, passed 2026-12-02): a remote client sees the arm drop; Downed keeps, burn never drops, real Stechkin fire drops"
    status: done
isProject: false
---

# Health GitBook parity

## Implements

- **Milestone:** after Playtest 1. Linked from [MVP2](../../milestones/mvp2-station-round.md) **S3** "Medical shift thin" and added to no gate's dependencies (owner question 5). No catalog row; nearest is U24 "Bleed, go critical, die" (done).
- **Source:** the original GitBook health design: [Health](https://ss3d.gitbook.io/design/entities/health), [Blood](https://ss3d.gitbook.io/design/entities/health/body-systems/blood), [Body parts volume](https://ss3d.gitbook.io/design/entities/health/body-systems/body-parts-volume), [Damage](https://ss3d.gitbook.io/design/entities/health/damage), [Pain](https://ss3d.gitbook.io/design/entities/health/body-systems/pain), [Lungs](https://ss3d.gitbook.io/design/entities/health/body-systems/organs/lungs), [Stamina](https://ss3d.gitbook.io/design/entities/health/stamina). Where it conflicts with an SS3D design doc, the SS3D doc wins. SS14 fills the remaining gaps.
- **Design sections:** [health.md](../../design/health.md) §2 (systemic tier, environment), §3 (lungs), §4 (Downed keeps held items; Critical), §5 (wound tiers, severing), §7 (self-examine sentences); [combat.md](../../design/combat.md) §1, §2/§3 (brute or burn), §5 (knockdown); [stamina.md](../../design/stamina.md) §2; [armor.md](../../design/armor.md) §2 (unchanged).
- **Conforms rather than adds:** `lung-oxy-formula` brings the code in line with health.md §3 ("failing lung function raises oxy debt even in breathable air") and §2 ("low pressure — oxy debt"). Today, partial lung damage or thin air *speeds up* oxy recovery: `TickPools` adds lung intake to the delta.
- **Additions** (no design doc section says them; owner questions 1–4): staged blood effects and blood capacity, brute subtypes, the arm drop at Severe, posture regen.
- **Deviations:** none. Every random GitBook effect (dizziness chances, random stuns, passing out) is dropped under health.md §1 and combat.md §1. The GitBook's lung → stamina-cap rule is dropped under stamina.md §2.
- **Not in scope:** organ death and permanence, transplants, more organs, natural blood regeneration (health.md §8 step 5), subtype-specific examine wording, seats (U23) and lie-down (U22).

## Starting state

- Health: a 1 Hz server simulation (`Assets/Scripts/SS3D/Systems/Health/`). It covers seven zones with brute/burn and wound tiers (`HealthSimulation`), systemic pools (`SystemicPools`: blood ratio, critical at 0.40; oxy; toxin), five organs (`OrganSimulation`; two lungs averaged), and shock/Downed (`ShockSimulation`). Blood loss shows only as `BloodLossTunnelVision`. There is no regeneration, and severing doesn't change blood capacity.
- Damage: `MeleeDamagePacket` carries brute, burn and `CanSever`. Only `KitchenKnife` and `Hatchet` sever. Ranged hits go through `CombatInteractionNetwork.ServerApplyLivingHit`, melee through `MeleeHitInteraction.ServerApplyLivingHit`, and both pass only the zone.
- Bleeding is re-derived from severity alone at four sites (`HealthSimulation.ApplyZoneHit` and `HumanHealthController` ~470, ~580, ~898).
- Held items drop only on Disabled or on losing arm control (`HealthBodyPresentation.DropHeldItems`).
- Stamina (`Systems/Stamina/StaminaController`): regen scales with heart, lungs, blood and weight; shock and weight scale the cap. Regen has no posture input.
- `ProtocolVersion.Current` = 76.

## Progress

- **Slice 4a (lungs) done** on `feature/health-lungs`, one protocol bump (the `Protocol-Bump: yes` trailer on the develop merge). `HealthSimulation.OxyDelta` holds the formula; `HealthSnapshot.LungFunction01` is the stored lung average (blood loss doesn't lower it); `ZoneTargetResolver.LateralSide` measures along the body root's right axis from the chest collider (Human.prefab: left arm at −x, checked in the editor). Napalm, blast, `hurt` and environment send `HitSide.Center`. The old "can't catch my breath" line no longer fires on a single lung below 50 %; one lung at average ≤ 0.5 now reads "I'm short of breath." EditMode `LungTests`; `compile,editmode,scenarios:Combat,scenarios:Environment` green 2026-12-02.

- **Slice 2 (subtypes) done** on the same branch, under the same protocol bump. Zones store `SlashShare` and `BluntShare`, and `BleedBias` is derived from them. `HealthSimulation.RefreshBleeding` replaces the four re-derivation sites. `SeverityBrute` adds the limb blunt bonus. The old `ApplyZoneHit(ref state, brute, burn)` is a piercing torso hit, so the M4 pins hold. `HealthSnapshot` packs bleed rates as 4 bits per zone in quarter steps. Tests: EditMode `DamageSubtypeTests`, the `WeaponBruteTypeAuditTests` asset audit, and `ShockSimulationTests.M4CenterMassRaisesHighShockBeforeAnyOxyFlag`. `compile,editmode` green 2026-12-02.
- **Slice 1 (blood) done** on the same branch; no protocol change. Blood capacity is derived from the severed zones (`HealthSimulation.BloodCapacity`) rather than stored in `SystemicPools` (decision 35). `TickPools` divides the bleed drain by it, and `ApplyBloodTransfusion` takes it as an argument. `IsFaintFromBloodLoss` and `WholeBodySpeedCap` drive the < 0.6 band in `BuildSnapshot`. Self-examine shows "I feel light-headed." (< 0.8) or "I feel faint and cold." (< 0.6), replacing "weak and lightheaded" at 0.85. Onlookers see "He looks pale." below 0.6 when the shock line isn't showing. The console command is `blood <target> <ratio>` (decision 36). Tests: EditMode `BloodCapacityTests` (leg 26 ticks, arm 29) and `BloodBandTests`. `compile,editmode` green 2026-12-02 (6683/6683).
- **Slice 3 (arm drop) done** on the same branch; no protocol change. `HealthSimulation.ArmDropMask` returns the arm bit when a hit takes that arm from below Severe to Severe or worse and brute decides the tier, so a burn-led crossing never drops. `ApplyDamage` passes the hit to `PublishSnapshot`, which checks Downed on the new snapshot (a hit that downs the body keeps the item) and ORs the mask into the newly-Disabled drop. Tests: EditMode `ArmDropTests` (third M4 round drops, blunt crosses sooner, burn, Downed, non-arm zones). `compile,editmode` green 2026-12-02 (6694/6694).
- **Slice 4b (posture) done** on the same branch; no protocol change. `StaminaPosture.RegenScale` gives Downed ×1.75, still ×1.25 and moving ×1.0, and a timed knockdown (`Ragdoll.IsKnockdownTimed`) gets ×1.0. `StillnessTracker` measures the planar path the server's transform travels per 0.5 s window, still below 0.1 m/s; a body counts as moving until its first full window. `StaminaController.RefreshModifiers` multiplies the posture scale into regen. `HumanoidPredictedMovement` no longer exists: humans move through a client-authoritative NetworkTransform (decision 37). Tests: EditMode `StaminaTests` posture and tracker cases. `compile,editmode` green 2026-12-02 (6704/6704); `scenarios:Combat` 34/34 with slices 3 and 4b in.
- **`rig-prefabs` done by hand-picked diffs, not a full recipe re-run.** Unity fills a missing `BruteType` from the component's field initializer (`RangedWeaponProfile.M4`, `MeleeWeaponProfile.Crowbar`), so only KitchenKnife and Hatchet read wrong. Running Melee/RangedPrefabSetup also clobbers hand-posed items: it rebuilds colliders and attach points on C20R, Stechkin, SecurityPistol, StunBaton, Flamethrower, LaserRifle and Taser, breaks NetworkBehaviour refs on the hand prefabs, and fails 8 content-registration tests. Only Hatchet, KitchenKnife, Crowbar, M4 and IonRifle were kept. Don't re-run the full recipes for a field change.

## Owner questions

**Answered by the owner on 2026-12-02: all five recommendations accepted.** Questions 1–4 adopt the additions as described; question 5 keeps the link from MVP2 S3, subject to the open milestones PR, which may move it. The text below is kept as the record. The proposed design rules stay plan assumptions until the owner promotes them into the design docs.

1. **Adopt deterministic blood bands and capacity loss on sever?** Below 0.8: tunnel vision (existing) and "you feel light-headed". Below 0.6: "faint and cold", a ×0.85 speed cap, no sprint, and onlookers see "looks pale". Losing an arm costs 5 % of blood capacity, a leg 16 %. An amputee then bleeds to Critical faster (severed leg about 25 s instead of 30 s), and a transfusion fills them further. *Recommend: yes.* Todos: `blood-capacity`, `blood-bands`.
2. **Adopt brute subtypes as a refinement of "brute or burn" (combat.md §2)?** Blunt, slash or piercing is a tag on a brute hit; each zone keeps one Brute number. Slash bleeds ×1.5, blunt ×0.5, piercing ×1.0. Blunt breaks limbs about 15 % sooner. Only slash severs. Armor, shock and treatment are unchanged. *Recommend: yes.* Todos: `subtype-data`, `subtype-sim`.
3. **When does a wounded arm drop what it holds?** At **Severe** (3rd unarmored M4 round on the same arm, recommended), or leave it at **Disabled** (5th round, as today). At Severe, a burst that walks onto an arm can strip the gun; disarm stays the no-injury way. Downed bodies keep what they hold either way (health.md §4). Todo: `arm-drop`.
4. **Add posture to stamina regen (stamina.md §2)?** Moving ×1.0, standing still ×1.25, Downed ×1.75. Timed knockdowns are excluded so the taser follow-up window holds. Seated waits for seats (U23). *Recommend: yes.* Todo: `posture-regen`.
5. **Where does this live on the milestones?** It's linked from MVP2 S3 (recommended). The alternative is a slice of its own, and either way it's in no gate's dependencies. Todo: none (doc link only).

## Proposed design rules

Promoted by the owner into health.md §2, §3, §5, §7, combat.md §2 and stamina.md §2 on 2026-12-02 (PR review follow-up, decision 42).

| Rule | Source | Would belong in |
|---|---|---|
| Blood bands: < 0.8 light-headed; < 0.6 faint, no sprint, ×0.85 speed cap; Critical stays 0.40 | GitBook Blood, made deterministic | health.md §2 |
| Severing removes the limb's share of blood capacity (arm 5 %, leg 16 %) and the blood in it, so the ratio is unchanged | GitBook Body parts volume | health.md §5 |
| Bleed and transfusion are fixed amounts, so a smaller body drains and fills faster | GitBook Blood | health.md §2, §6 |
| Brute hits carry a subtype (blunt/slash/piercing) that scales bleeding and limb fracture; only slash severs | GitBook Damage; SS14 `Prototypes/Damage/groups.yml`, `Weapons/Melee/knife.yml`, `Tools/crowbars.yml`, `Ammunition/Cartridges/rifle.yml` | combat.md §2, health.md §5 |
| A brute hit that takes an arm to Severe drops what that hand holds, unless the body is Downed | GitBook Pain | health.md §5 |
| One working lung holds oxy steady at rest; a chest hit damages the lung on its side more | GitBook Lungs | health.md §3 |
| Thin air below about 12 kPa O₂ builds oxy debt; above it, recovery slows | health.md §2 (quantified here) | health.md §2 |
| Stamina regen: Downed > standing still > moving | GitBook Stamina | stamina.md §2 |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Slice 1 and 3 and posture are additions; the lung formula conforms to health.md §3; subtypes refine combat §2 | SS3D | health.md §2, §3, §5; combat.md §2; stamina.md §2 |
| 2 | After-PT1 work, linked from MVP2 S3, not in any gate's dependencies | taste | mvp2-station-round.md S3 |
| 3 | Ship order 4a → 2 → 1 → 3 → 4b; each ships against today's code for the others | taste | — |
| 4 | M4 pins hold: piercing is byte-identical, no slice adds shock inputs; new test asserts HighShock precedes any oxy flag | SS3D | systems/health.md Tests |
| 5 | Protocol bump per slice that changes a synced struct: 1, 2, 4 (not 3) | code-led | Networking/ProtocolVersion.cs; shock-and-downed plan |
| 6 | Critical stays at 0.40; GitBook 0–40 % bands fold into Critical | SS3D / adaptation | health.md §4; GitBook Blood table |
| 7 | All random effects dropped; passing out = Critical | SS3D | health.md §1, §4; combat.md §1 |
| 8 | Band cues: tunnel vision + "light-headed" < 0.8; "faint and cold", ×0.85 cap, no sprint < 0.6; no sway, no new ScreenEffectType | SS3D / taste | health.md §7; ScreenEffects/ScreenEffectType.cs |
| 9 | Speed = limbFactor × min(stumble, bloodCap); shipped multiplication kept | taste | HealthSimulation.BuildSnapshot |
| 10 | No new alert; onlookers see "looks pale" < 0.6 only without the shock line | SS3D / taste | main-hud.md §9; health.md §7 |
| 11 | Capacity shares arm 5 %, leg 16 %, head excluded; limb blood leaves with it, ratio unchanged | GitBook / taste | GitBook Body parts volume; health.md §4 |
| 12 | BloodCapacity field; ratio stays current/capacity; bleed and transfusion ÷ capacity; severed leg ≈ 25 s, arm ≈ 29 s | GitBook / taste | GitBook Blood |
| 13 | No natural regeneration; capacity never rises this round; head severing untouched | SS3D | health.md §8, §9; REVIEW_2026-10 known deltas |
| 14 | Only TickPools, transfusion and sever read capacity | code-led | HealthSimulation.cs |
| 15 | `blood <ratio> [target]` dev command, hurt/heal permission, respects invincibility | code-led / taste | ingame-console map |
| 16 | Subtype is a tag; one Brute pool per zone | SS3D | combat.md §2; REVIEW Q6; GitBook Damage |
| 17 | Bleed ×: slash 1.5, piercing 1.0, blunt 0.5; tiers unchanged, bleeding still starts at Wound | taste | SS14 knife/crowbar/rifle prototypes; health.md §5 |
| 18 | Blunt counts ×1.15 toward severity on limbs only | SS3D / taste | health.md §5 ("breaks a limb") |
| 19 | Only Slash severs, on a Disabled zone; CanSever derived | SS3D | health.md §5 |
| 20 | Armor, shock, treatment, spray unchanged; subtype examine wording deferred | SS3D | armor.md §2; GitBook Damage |
| 21 | BruteType values and per-weapon assignment; energy weapons have no brute | SS14 / code-led | `Ammunition/Cartridges/rifle.yml`; RangedWeaponProfile.Energy |
| 22 | BleedBias and BluntShare brute-weighted blends; RefreshBleeding replaces four sites | code-led | HumanHealthController ~470/~580/~898 |
| 23 | Prefabs rewritten by the setup recipes; component-discovered asset audit incl. hand prefabs | code-led | Combat/Editor/MeleePrefabSetup.cs, RangedPrefabSetup.cs |
| 24 | Arm drop on a brute crossing into Severe; Downed exempt; burn never triggers; two-handed drops; no lockout | SS3D / taste | health.md §4, §5; combat.md §3 |
| 25 | Arm drop is the only localized pain effect | taste | health.md §5 |
| 26 | Arm drop needs no new state: a mask into DropHeldItems | code-led | HealthBodyPresentation.cs |
| 27 | Oxy formula with breathability A and stored Ls, capped at +Base | SS3D / taste | health.md §2, §3 |
| 28 | Breath draw min(1, 2L); cues audio, "short of breath", regen, scanner; stamina cap unchanged | GitBook / SS3D | GitBook Lungs; stamina.md §2; health.md §7 |
| 29 | Lateral lung damage via HitSide on the packet; blast, hurt, environment, napalm send Center | taste | ZoneTargetResolver.TryResolveHoverZone; CombatInteractionNetwork |
| 30 | Posture: Downed 1.75 > still 1.25 > moving 1.0; knockdown excluded; Seated cut until U23 | SS3D / taste | combat.md §5; expected-content U22, U23 |
| 31 | Stillness from server-observed displacement, never client velocity | code-led | HumanoidBodyStateMachine (client-fed velocity SyncVar) |
| 32 | Owner questions 1–5: recommendations accepted | owner | Owner, 2026-12-02 |
| 33 | All slices ship as one PR on `feature/health-lungs`, not one per slice; one protocol bump covers them (a `Protocol-Bump: yes` trailer since develop counts bumps, was 77), and the PR doesn't merge before `rig-prefabs` | owner | Owner, 2026-12-02 |
| 34 | Zones store `SlashShare` and `BluntShare` (brute-weighted, zeroed at Brute 0); `BleedBias` = 1 + 0.5·slash − 0.5·blunt is derived, so a zero-initialised zone reads as piercing (×1.0) | code-led | ZoneDamageState zero-init in tests and HealthDebugDetail |
| 35 | Blood capacity is derived from the severed zones (`HealthSimulation.BloodCapacity`), not a `SystemicPools` field: nothing un-severs mid-round, a zero-initialised pools struct can't divide by zero, and the snapshot doesn't change, so slice 1 needs no protocol bump | code-led | HealthSimulation.cs; zero-init `SystemicPools` in tests |
| 36 | The command is `blood <target> <ratio>`, target first like `hurt` and `heal`: an omitted optional target doesn't resolve to `me` in this console | code-led | CommandResolver.cs; HurtCommand.cs |
| 37 | Stillness reads the server's transform. Movement is a client-authoritative NetworkTransform (`HumanoidPredictedMovement` was deleted in tech-debt P3.2), so this is the owner's reported position, but faking it gains nothing that faking movement doesn't already give | code-led | Human.prefab NetworkTransform `_clientAuthoritative: 1`; HumanPrefabHygiene.cs |
| 38 | Review follow-up: oxy takes the worse of breath and circulation, `max(healthyDelta, Base·(1 − 2·A·Ls))`, instead of adding the breath term. Every slice 4a rule and A × L row holds; a body shot down by 8 center-mass rounds and bandaged at 0.9 blood recovers instead of drifting into oxy Critical | owner | PR #1595 review; health.md §4 |
| 39 | Pressure lung damage stops at a 75 % lung average. At 50 % (one lung) a rescued body holds its debt for the round, since lungs don't heal; 75 % recovers at half rate under the breathing cue's start | owner / code-led | PR #1595 review |
| 40 | The breathing cue from lungs is silent above 0.75, 0.5 at one lung, 1 at none | owner | PR #1595 review |
| 41 | A two-handed weapon drops when either arm crosses into Severe (`HealthBodyPresentation.HandDrops`); the 3-argument `ApplyZoneHit` overload is removed, since its only callers were tests | code-led | Decision 24; PR #1595 review |
| 42 | The proposed design rules move into the design docs | owner | Owner, 2026-12-02 |

## Phases

**Blind** (cloud session, no Unity), in ship order:

1. Slice 4a, lungs: `lung-oxy-formula`, `lung-compensation`, `lung-lateral`
2. Slice 2, subtypes: `subtype-data`, `subtype-sim`, `subtype-asset-audit`
3. Slice 1, blood: `blood-capacity`, `blood-bands`, `blood-command`
4. Slice 3, arm drop: `arm-drop`
5. Slice 4b, posture: `posture-regen`
6. `docs-sync`

All slices land in one PR (decision 33); each slice still runs `Testing/ui/validate.sh --steps compile,editmode`.

**Rig** (one owner visit, Unity editor): `rig-prefabs`, `rig-scenarios`, `rig-mppm`, run as `Testing/ui/validate.sh --steps compile,editmode,scenarios:Combat,scenarios:Medical,scenarios:Environment` plus `mppm:bloodloss`. Slice 2's PR doesn't merge before `rig-prefabs`, or the knife and hatchet lose severing.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| Healthy-lung, full-air oxy delta equals today's at every blood ratio; one lung holds at rest; thin air below 12 kPa O₂ builds debt | blind | EditMode | lung-oxy-formula |
| A chest hit from the left damages the left lung more; blast and `hurt` stay symmetric | blind | EditMode | lung-lateral |
| One lung on internals draws a full breath; snapshot carries lung function | blind | EditMode | lung-compensation |
| M4 Downed/Critical hit counts unchanged; HighShock precedes any oxy flag | blind + rig | EditMode, scenario (Combat) | subtype-sim, rig-scenarios |
| Knife and hatchet sever; crowbar, baton and guns never do; prefabs carry the right subtype | blind + rig | EditMode asset audit | subtype-data, subtype-asset-audit, rig-prefabs |
| A knife wound bleeds 3× a club wound of the same tier; a clubbed leg breaks sooner | blind | EditMode | subtype-sim |
| Severing never changes the blood ratio; severed leg reaches Critical in 25±1 s | blind | EditMode | blood-capacity |
| Below 0.6 blood a remote player can't sprint and walks at ≤ 0.85 | blind + rig | EditMode, MPPM | blood-bands, blood-command, rig-mppm |
| Self and onlooker examine lines appear at their bands | blind | EditMode | blood-bands |
| An arm taken to Severe drops its gun; a Downed body keeps it; a remote client sees the drop | blind + rig | EditMode, scenario, hand test (remote) | arm-drop, rig-scenarios, rig-mppm |
| A still body regains stamina faster than a walking one; Downed fastest; knockdown no bonus | blind | EditMode | posture-regen |
| Breathing, bleeding and environment scenarios still pass | rig | scenario (Medical, Environment) | rig-scenarios |

## Risks

1. **The lung fix makes fights end on oxy, not shock.** Chest hits now raise oxy debt in clean air. Watch for: the HighShock-before-oxy test, and `ShockScenarios` Critical flags.
2. **Thin-air debt changes breach pacing.** Partly vented rooms now suffocate slowly, where before only full vacuum did. Watch for: `EnvironmentScenarios` and a breach hand test in the rig visit.
3. **Severing breaks between merge and the prefab re-run.** Unserialized prefabs read Blunt. Watch for: the asset audit; slice 2 merges only after `rig-prefabs`.
4. **The server can't tell standing still from walking.** Resolved by decision 37: the server reads the owner-reported transform, which is as trustworthy as movement itself.
5. **The arm drop feels like random disarming.** Watch for: playtest reports; the owner can move it to Disabled (owner question 3) with a one-line threshold change in `arm-drop`.
