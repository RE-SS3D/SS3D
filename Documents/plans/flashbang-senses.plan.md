---
name: Flashed, deafened and the flashbang
overview: "A body can be flashed and deafened, each with a strength and an end time; the flashbang does both, and sunglasses and security headsets help against it."
todos:
  - id: senses-rules
    content: "blind: SenseLoss, pure Senses, SensesModifier, two fields in HealthSnapshot, EditMode SensesTests"
    status: completed
  - id: senses-feedback
    content: "blind: SensesView, white over the whole screen, ringing, LocalHearing, the Dark flashes setting; the deaf get no speech or radio"
    status: completed
  - id: flashbang
    content: "blind: Grenade base out of CleanerGrenade, Flashbang, FlashbangRules, FlashbangView, EditMode FlashbangRulesTests"
    status: completed
  - id: content
    content: "rig: Flashbang prefab and registrations, SenseProtectionItemExtension on 13 worn items, PlayMode FlashbangScenarios"
    status: completed
  - id: film
    content: "rig: FlashbangRecording, for the owner to approve (approved 2026-12-30)"
    status: completed
  - id: remote-check
    content: "rig: a remote client is flashed, and watches someone else be flashed"
    status: pending
  - id: docs
    content: "blind: design docs, catalog, maps, INDEX (update-system-docs)"
    status: completed
---

# Flashed, deafened and the flashbang

> Status: in-progress — built and filmed; a check with a second client is left

Owner asked for "senses (flashbang)", which takes flashbangs off the Later list ([expected-content.md](../milestones/expected-content.md):120). /tg/ source at `44f537bd`: `flashbang.dm`, `_grenade.dm`, `living_defense.dm:71` (ear protection), `:701` (`flash_act`), `:721` (`soundbang_act`), `living_say.dm:281`, `mob.dm:227`.

## What is there today
- **No eyes or ears.** [health.md](../design/health.md):60 leaves them to "their own existing effects", and `fov.md` §9, `action-messages.md`:113 and `construction.md`:360 all wait for them. Nobody has a cover-the-eyes pose.
- **State:** `HumanHealthController._snapshot` (:61) is one synced struct every client gets. Modifiers can join at runtime (`ChokeModifier`, from `BodyGrab.cs:170`) and are folded in at :1024. The file has 1186 lines, so it may not grow.
- **Screen:** `ScreenEffectsSubSystem` has 888 of 900 lines. `TriggerWhiteout` (:298) only raises exposure, so dark rooms stay dark. The unconscious blackout is a fullscreen pass after post and under the HUD (`UiBackdropBlurRenderPass.cs:51`, shader pass 2).
- **Sound:** walls and thin air muffle each source in `AudioSourceOcclusion.ApplyHearing` (:266). **The muffle of shock (`audio.md` §4) does nothing today:** only `AmbienceHandler` reads it, and no scene or prefab has that component.
- **Speech:** `LocalSpeechListener.HearingCap` (:75) already silences the unconscious. The server picks who gets radio and announcements in `CommsAudience.Hears` (:40).
- **Grenade:** `CleanerGrenade.cs` has it all: primed by Use or a throw, 5 s, screwdriver for 3 s, goes off where its holder is. **Sight on the server:** `VisionLineOfSight.HasSight`. **Falls:** `Ragdoll.ServerKnockdownAtLeast` (:370). **Stagger:** `HumanoidBodyStateMachine.ApplyStagger` (:724). **Dropping:** `HealthBodyPresentation.DropHeldItems` (:88).

## Shape
```
Flashbang (server) ─ per body: distance, sight, gear ─> FlashbangRules ─> knockdown or stagger, drops
        │                                                     └─> SensesModifier ─> HealthSnapshot.Flash / .Deafness
        └─ RpcBang ─> FlashbangView: light                                              │ sent once, everyone has it
own client: SensesView, each frame: seconds left ─> white veil, blur, ringing, LocalHearing   server: CommsAudience, slower walk
```

`SenseLoss { uint UntilTick; float Strength }`, once per sense. The level is `Strength × clamp01(seconds left / fade)`, with a fade of 2 s for eyes and 4 s for ears. So nothing is resent while it runs down, and a late joiner sees it right. A new hit keeps the later end and the higher strength, never the sum.

## Rules

Distance is flat, from the grenade to the body. Eyes part = 0 with eye protection of 1 or more, else 1. Ears part = max(0, 1 − protection ÷ loudness), which is /tg/'s formula.

| | Held or within 0.5 m | to 1 m | to 3 m | 3 to 7 m | /tg/ |
|---|---|---|---|---|---|
| Loudness | 4 | 2 | 1 | 1 | the same steps |
| Flash strength, seconds | 1, 5 s | 1, 5 s | 1, 5 s | down to 0.5, 2.5 s | 2.5 s at any range |
| Deafness, each × ears part | 1, 12 s | 1, 12 s | 1, 12 s | down to 0.6, 4 s | 1.5 s plus ear damage |
| Body, by the larger part | down 5 s | down 5 s | down 6 ÷ distance s, at least 2 | stagger 0.8 s | down 20 to 6 s, dizzy beyond |

- Any part above 0 also empties both hands. A knockdown that comes out under 1 s is a stagger.
- Veil = level^1.5 and blur = level. While the flash level is above 0.5 the body walks unsteadily (`HealthSimulation.ApplyUnsteady`), which others can see. Speech is lost while the deafness level is above 0.5.

## File by file
**State** (`Assets/Scripts/SS3D/Systems/Health/`)
- New `SenseLoss.cs`; new `Senses.cs`, pure: `Level`, `Merge`, `Apply(snapshot, modifiers, tick)`, `IsDeaf`; new `SensesModifier.cs` with `static void ServerAdd(HumanHealthController, SenseLoss flash, SenseLoss deafness)`, which registers itself once and publishes. The next health tick after the end clears the fields.
- `IHealthEffectModifier.cs`: `SenseLoss Flash => default; SenseLoss Deafness => default;`. `HealthSnapshot.cs`: the two fields and their defaults.
- `HumanHealthController.cs`, no new lines: wrap :1024 in `Senses.Apply(…)`; `PublishSnapshot()` (:1013) becomes `internal`, so the bang doesn't wait up to 1 s for the health tick.

**View**
- New `Systems/Health/SensesView.cs`, a plain MonoBehaviour that `HealthScreenEffectMapper.Apply` adds to the screen effects object and hands the snapshot and its own concussion value; `Clear` empties it (death, ghosting). Each frame it sets the sheet, `Concussion = max(own, blur)`, ringing and hearing. The white takes 0.2 s to rise.
- The white is one sheet in the UI shell's `Diegetic` layer, above the HUD and every panel and below the Escape menu: class `screen-flash` in `ss3d-tokens.uss`, its opacity from `SensesView`. It thins as an unconscious player's blackout comes up. Dark flashes stay stronger for longer, as black hides less than white at the same strength.
- New `Systems/Audio/LocalHearing.cs` (`[SessionScoped]`): `Factor` = 1 − 0.9 × max(shock, deafness), eased over 0.25 s so the bang itself is heard. Multiply it into `hearing` in `AudioSourceOcclusion` (`ApplyHearing`, `HearingNow`) and into the six `_air.Air` volumes of `AmbienceSubSystem` (:263 to :364). `HealthPersonalAudioMapper` writes shock here, not to `AmbienceHandler.HealthMuffle`. Never touch mixer volumes: they belong to the settings.
- `PersonalAudioSubSystem.cs`: a ringing loop, `SetRinging(level)`, also in `ClearTargets` and `SilenceAll`. **No clip in the repo rings** (measured): the loop is a 3.2 kHz tone made with `AudioClip.Create`, as `Recording.cs:258` does. Fallback: `Assets/Art/Sound/Items/Weapons/Explosive/SS14/NukeArmBeep.ogg` (a steady 2 kHz) at pitch 1.6.
- Setting "Dark flashes", off: `PlayerSettings.cs` beside :183, `PlayerSettingsSubSystem.cs` beside :323, `PlayerSettingsPanel.Rows.cs` beside :118. `SensesView` reads it; Health may use Settings, as Settings doesn't use Health.

**Speech:** `LocalSpeechListener.HearingCap` returns `Inaudible` when `Senses.IsDeaf`; `CommsAudience.Hears` refuses a deaf body, never a ghost.
**Gear:** new `Systems/Health/SenseProtectionItemExtension.cs` (`_eyes`, `_ears`), like `SlowdownItemExtension`. `SenseProtection.Of(HumanInventory)` takes the best over Glasses, Mask, Head and both ears; a pocket or hand doesn't count. On prefabs in `Assets/Content/WorldObjects/Items/Clothing/`:
- eyes 1: `Sunglasses`, `GlassesSecurityHud`; eyes 2: `WeldingMask`, `SyndicateHardsuitHelmet`, `EngineerHardsuitHelmet`, `AtmosHardsuitHelmet`, `MedicalHardsuitHelmet`, `HelmetHardsuitOld`
- ears 1: `HeadsetSecurity`, `HeadsetHeadOfSecurity`, `HeadsetSyndicate`, `HeadsetCaptain`, `HeadsetCentCom`

**Grenade** (`Systems/Combat/`; Cleaning already uses Combat, so no new folder cycle)
- New `Grenade.cs`, abstract: fuse, priming, examine lines and both interactions, moved from `CleanerGrenade.cs`, which keeps its file, its `_primeSound` field and its foam. `protected abstract void ServerGoOff(Vector3 at, Entity holder)`. Existing text keys serve both.
- New `Flashbang.cs`: loops `SceneRegistry<HumanHealthController>`; skips the dead, `EntityInvincibility.IsInvincible` and whoever is stowed out of the open (`IBodyStow.InTheOpen` false: a disposal pipe now, a shut locker once `locker-hiding.plan.md` lands); sight from the grenade raised to `VisionOccluder.EyeHeight` to `Entity.ViewPoint` (its holder always counts). No sound part where `AtmosSimulation.GetCellPressure` is near 0 (lookup as `GasCanister.cs:346`), unless held. Then `GamemodeEventLog.Write` with thrower and place, `RpcBang`, `ItemLifecycle.ServerDelete`.
- New `FlashbangRules.cs` (the table, pure) and `FlashbangView.cs` (white light 9 m, 0.2 s, no shadows; while primed a red light 3 m wide shows the knockdown range, as in /tg/).
- Sounds, all registered: bang = `96a8d4bfd59a48749c0d06cbcb99ff00` (ShotgunShot, the crack) at pitch 1.3 with `a320b9fb4ed255f388a483ffff0c5ad6` (ExplosionSmall2, the body) at pitch 1.5, range 25 m; pin = `9cdf48ea33f0c0cc4adc4608a51d0185` (C4Defused), as the cleaner grenade.

**Item.** The growth check allows no new item recipe, so run a throwaway script through the Editor MCP (`execute_code`), as the PDAs did, and don't commit it:
1. `ImportedItemPrefab.EnsurePrefab` copies `Items/Functional/Tools/Custodial/CleanerGrenade.prefab` to `Items/Weapons/Flashbang.prefab`. Swap the script for `Flashbang` and clear the `SimpleExaminable` key: the item then shows `_name` "Flashbang" (`ExamineDataTests` allows it) and no table changes.
2. Same mesh, `Assets/Art/Models/Items/Weapons/Explosive/CleanerGrenadeMesh.asset`, with a dark tinted copy of `Assets/Content/WorldObjects/World/Materials/Palette.mat`. The real `FlashBangV2.blend` is only in SS3D-Art.
3. `ImportedItemPrefab.SetItem`, then `Register(reference, path, "Flashbang", "Weapons")`: Items database, Addressables, map-editor item. **Not `WireExamine`**: it writes the localization table.
4. By hand: the `Flashbang` line in `Data/Generated/Items.cs` (the generator rewrites 250 files); `new("Weapons/Flashbang", SizeClass.Small, 0.4f)` in `ItemSizeWeightTable.cs` by :323, then `ItemSizeWeightRecipe.SetupAll()`; `{ "Flashbang", ItemCollisionMaterial.Metal }` in `AudioContentPrefabRecipes.cs` by :213.
5. `MapEditorCatalogRegenerator.RegenerateCatalog()`; `Tools/maps/saved_objects.py` for `Testing/fixtures/maps/saved-objects.json`; FishNet adds it to `DefaultPrefabObjects.asset` on import. Icon: rendered from the model like every item's, so no asset; copy the cleaner grenade's `_iconRotation`.

**Design docs:** `health.md` new "Senses" section (states, levels, gear); `combat.md` the flashbang and its table; `audio.md` §4 deafness and ringing; `comms.md` what the deaf miss; reword the out-of-scope lines in `fov.md` §9, `action-messages.md`:113 and `construction.md`:360. Catalog: off Later, a new row by SEC10 (`expected-content-station.md`:125). Commit trailers: `Protocol-Bump: yes` (snapshot, new prefab), `Version-Bump: minor`.

## Decisions
| # | Decision | Tag | Why |
|---|---|---|---|
| 1 | Fuse 5 s, screwdriver sets 3 s; range 7 m, knockdown to 3 m | tg | `det_time`; range 7, sweet spot a third of it |
| 2 | Down 2 to 5 s, not 6 to 20 s | SS3D | `combat.md` §5: baton 5 s, others 2 to 3 s |
| 3 | Flash and sound both need line of sight; glass lets them through; facing away doesn't help | tg | `get_hearers_in_view`, which never checks facing |
| 4 | Headsets don't fully save whoever is within 1 m or holding it | tg | loudness 2 and 4 against protection 1 |
| 5 | The dead feel nothing; the unconscious are flashed and deafened, no more | tg | dead skipped, unconscious bodies still flashed |
| 6 | Deaf: no local speech, no radio, no announcements. Typing dots still show | tg | "says something but you cannot hear them", radio nothing |
| 7 | No sound part in vacuum, unless held | tg | needs air on the grenade's tile |
| 8 | No wounds, no lasting eye or ear damage | scope | /tg/ damages ears; we have no such organ |
| 9 | The one security HUD counts as sunglasses, the five headsets as /tg/'s bowmans | adaptation | /tg/ has separate plain versions; we have one of each |
| 10 | One slow white-out, never a strobe; the setting makes it dark and drops the bang's light | tg | `darkened_flash` preference |
| 11 | ~~The HUD stays readable through the white~~: the white covers the HUD too, as in Counter-Strike. Others see the fall, stagger, dropped items and unsteady walk | Owner, 2026-12-30 | after the first film; the Escape menu stays on top so nobody is stuck; no pose exists |
| 12 | From spawn, admin and the map editor; no belt, armory or uplink yet | scope | SEC10 and the armory are their own rows |
| 13 | Shock dulls hearing again | repair | `audio.md` §4 says so and the same line does it |

Made while building (2026-12-29):

| # | Decision | Why |
|---|---|---|
| 14 | `SensesModifier` is a component put on the body by the first bang | the controller's list of modifiers is private and the file may not grow; `ChokeModifier` joins the same way |
| 15 | Shock takes at most 45 % of the hearing, not the 90 % a bang takes | at full strength shock would silence a fight; this keeps the highs dull and words clear |
| 16 | `AmbienceHandler.HealthMuffle` is gone | nothing reads it once `LocalHearing` does the job |
| 17 | The flashbang throws sparks too, which can light plasma | `flashbang.dm` calls `do_sparks` |
| 18 | "No air" means under 5 kPa on the grenade's tile; a tile atmos doesn't know counts as air unless it is space | the same line `audio.md`'s muffle goes silent at |
| 19 | The bang's light lasts 0.35 s, not 0.2, and dies away | at 0.2 s it reads as a flicker |
| 20 | A full heal (the `heal` command, the admin panel) also gives sight and hearing back | "fully healed" should leave nothing wrong with the body |
| 21 | Priming by hand is logged under the primer's name, as a throw is | an admin needs to know who set it off |
| 22 | `Glasses` and `GlassesRound` drop the protection they inherit | their prefabs are variants of `Sunglasses` |
| 23 | The item was made by a throwaway batch script in the test checkout, not through the owner's Editor | the owner's Editor was in use |
| 24 | The bang plays its two sounds at 0.6 and 0.5 of full volume, not 1 | at 1 the mix clipped on every take, even from behind a wall |

## Verification
- **EditMode** `SensesTests` (level, fade, merge, expiry, dead, `IsDeaf`), `FlashbangRulesTests` (every column, bare and with each protection, wall, vacuum, held), `LocalHearing.Factor`, a gear content test naming the 13 prefabs, and new cases in `LocalSpeechHearingTests`, `HeadsetRadioTests` (radio audience) and `PlayerSettingsStoreTests`. Rerun the item audits, `SystemsFolderCycleTests` and the cleaner grenade scenario.
- **PlayMode** `FlashbangScenarios`, one test modelled on `JanitorialCartScenarios.cs:194`: at 2 m a bare body is flashed, deaf, down and empty-handed; one with sunglasses and a security headset stands and keeps its item; it goes off once, and both states end on time.
- **Film** `Recordings/FlashbangRecording.cs`, on Crew Quarters' open floor, a boombox playing so the muffle is heard (`Wear` helper as in `EvaGearScenarios`):
  1. Thrown at someone while you wear sunglasses and a security headset: they fall and drop their item, you stand.
  2. Caught in it at 2 m, game view: white, ringing, blur, then clear with the music back. 3. The same with Dark flashes on.
  4. Caught at 6 m: a stagger, a half-white view, item dropped. 5. Sunglasses only: you see, but you fall and can't hear.
  6. Round a corner: the bang, and nothing happens to you.

## Risks
- **The white lies over everything, unconsciousness too.** Check fainting, dying and the map editor as well as the white.
- `LocalHearing` touches every sound in the game; at `Factor` 1 it must change nothing.
- **Another session has open edits** in `CombatInteractionNetwork.Throw.cs`, `HumanoidBodyStateMachine.cs`, `ThrownItem.cs`, `ActionMessageKeys.cs`, `combat.md`, `expected-content.md`, `DefaultPrefabObjects.asset` and `INDEX.md` (thrown hits). This plan edits only the last four; do that after that work is committed.

**Not here:** the handheld flash (C9, SEC8), which can reuse all of this; earmuffs; welding glare; creatures and robots; eye and ear organs; a HUD chip for deafness; hiding hover names while blind.

## Questions for the owner
1. Knockdown of 2 to 5 s, or closer to /tg/'s 6 to 20 s?
2. ~~While the view is white, should the names under the cursor go too?~~ They do: the white covers the whole interface (owner, 2026-12-30).
3. Who should carry flashbangs first: security belts (SEC10), the armory or the nuke ops uplink?
