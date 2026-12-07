> Parent map: [audio.md](audio.md)
> Code paths: Assets/Content/Data/Databases/Sounds.asset, Assets/Content/Data/ObjectAssetReferences/, `*AudioTrackIds.cs` per domain
> Status: partial
> Verified: 1e18e5ae4 — 2026-12-01

# Audio content (clips and track ids)

## Overview

How sound clips are found, registered and named in code, plus which registered clips are wired to anything. Playback mechanics (pool, occlusion, ambience, personal audio) live in the parent [audio](audio.md) map.

## Start here

- `Assets/Content/Data/Databases/Sounds.asset` — the sound database; clips resolve via `Assets.Get<AudioClip>(AssetDatabases.Sounds, id)`, the single clip-lookup path
- Per-domain id classes name registered clips instead of inlining GUIDs:
  - `Systems/Audio/AudioTrackIds.cs` — personal audio (`HeartbeatSlow` / `HeartbeatFast`, /tg/'s `slowbeat` for shock building toward a collapse and `fastbeat` in Critical, which `PersonalAudioSubSystem.SetHeartbeatIntensity` swaps between; `HeavyBreathing`, `Breathing`, `AlertCue`, and `AdminMessageCue`, the SS14 `adminhelp.ogg` "bwoink" for an admin's message to you), plus `MagbootClunk` and `InternalsOn` (SS14 `Effects/internals.ogg`) for the EVA switches
  - `Systems/Audio/FootstepAudioTrackIds.cs` — footfall sets (`Floor`, `Plating`, `Wood`, `Carpet`, `Catwalk`, `Grass`, `Asteroid`, `HardBarefoot`, `WoodBarefoot`, `CarpetBarefoot`, `Heavy`), /tg/'s `sound/effects/footstep/` as `Footstep*.ogg` under `Assets/Art/Sound/Entities/Humanoid/Footsteps/`, registered by `Entities/Editor/FootstepContentSetup.RegisterSounds` on the Human recipe aggregator; picked by `FootstepSounds`
  - `Systems/Atmospherics/AtmosAudioTrackIds.cs` — `SpaceWind`, /tg/'s `space_wind.ogg`, which `AtmosSubSystem.PlayWindRush` plays on a body the wind pushes when `Ragdoll.ServerApplyWind` says it is due: `BodyWind.TakeRush` allows it at most once per `SpaceWindSeconds` per body
  - `Systems/Audio/AmbientLoopTrackIds.cs` — machine loops, with each `AmbientLoopKind`'s level and reach; the air alarm is SS14 `Machines/alarm.ogg` (`World/Ambience/Alarms/AirAlarm.ogg`, SS14 default licence), replacing SS3D-Art `Alarm 1` on 2026-11-14
  - `Systems/Atmospherics/Canisters/CanisterAudioTrackIds.cs` — canister burst, SS14 `Effects/spray.ogg` (`World/Atmospherics/SS14/CanisterBurst.ogg`); the leak loop is `AmbientLoopKind.GasLeak`, SS14 `gas_hiss.ogg` (`GasHiss.ogg`, CC-BY-4.0), playing while `GasCanister` vents through its valve or holes
  - `Systems/Area/LightSwitchAudioTrackIds.cs` — wall switch `On` / `Off` (/tg/'s `magin` / `magout`, `LightSwitchController.Toggle`); `Click` stays SS3D's, for a bulb seating in its socket
  - `Systems/Audio/VendorAudioTrackIds.cs` — vending dispense (`VendingMachineController.PlayVendSound`)
  - `Systems/Inventory/Items/Generic/HandheldLightAudioTrackIds.cs` — flashlight switch clicks, /tg/'s `magin` / `magout` (`Items/Functional/TG/MagIn.ogg` / `MagOut.ogg`), registered by `HandheldLightPrefabSetup`; each client plays them locally when the synced state changes
  - `Systems/Furniture/AirlockAudioTrackIds.cs` — airlock deny (`AirLockOpener.ServerPlayAccessDenied`); open/close use generated `Sounds.AirlockOpen` / `AirlockClose`, the external airlock included (an empty `_openSoundId` / `_closeSoundId` falls back to them)
  - `Systems/Construction/ConstructionToolAudio.cs` — /tg/'s `welder` / `welder2` (one clip about every 1.6 s while a weld step runs, beside the 0.25 s sparks) and `crowbar` (each 1.4 s scrape tick) for `ConstructionPlacementSubSystem`'s work cues, which played `StructuralAudioTrackIds.MetalHit` / `MetalStrain` before; `deconstruct` from `ConstructionApply` when a step spends a sheet, tile or pane; `crowbar` as a supply crate is pried open (`SupplyCrate.PryInteraction`)
  - `Systems/Inventory/Containers/StorageAudio.cs` — /tg/'s `rustle1–5` when an item goes into or out of carried storage (a storage panel on an item: backpack, toolbelt; not a locker, a supply crate or a body slot), from `HumanInventory.CmdTransferItem` and `StoreInteraction`
  - `Systems/Furniture/LockerAudioTrackIds.cs` — locker door (`click`) and lock (`locktoggle`), /tg/'s older closet sounds, played by `Locker.ServerPlaySound` from the door, lock and unlock interactions
  - `Systems/Furniture/Disposal/DisposalAudioTrackIds.cs` — `Flush`, /tg/'s `disposalflush`, which `DisposalSubSystem` plays at the bin as an item enters the pipes
  - `UI/MachineInterface/ConsoleAudio.cs` — /tg/'s console and panel sounds, at the machine, 10 m: `terminal_on`/`terminal_off` as a console's screen opens and closes and `terminal_button01–08` per control, for a `MachineInterfaceBehaviour` whose `IsConsole` is true (ID console; cargo console while powered); `deniedbeep` when an access-gated panel's ID scan fails; `click` per APC breaker; cargo's `synth_yes` (placed or approved), `click` (denied), `buzz-sigh` (refused) and `ping` at the pad as a crate arrives
  - `Systems/Comms/CommsAudioTrackIds.cs` — /tg/'s whole `misc/announce.ogg` chime (`UI/Comms/TG/`; SS3D's cut `UI/Comms/Announce.ogg` is no longer played), optional `Welcome.ogg` follow-up. `OperativeBriefing.SoundId` (SS14 `Ambience/Antag/nukeops_start.ogg`, `UI/Comms/NukeOpsStart.ogg`) rides the operative's private briefing (`CommsSubSystem.SendPrivateFeed`'s `soundId`), and `CommsFeedController` plays it on the announce source
  - `Systems/Furniture/NukeAudioTrackIds.cs` — nuclear device clips (SS14 imports under `Items/Weapons/Explosive/SS14/Nuke*.ogg`), registered by `ExplosivePrefabSetup.RegisterNukeSounds`; `NukeAudioTests`
  - `CombatAudioTrackIds` (gunfire / surface / `FleshHit` arrays, empty click, reload), `HealthAudioTrackIds` (gasp / choke / blood; /tg/'s `malescream_1–5` for every body until bodies have a sex, `bodyfall1–4` from `HumanHealthController.HandleKnockdownChanged`, `thudswoosh` from `HelpUpInteraction`)
  - `Systems/Combat/MeleeAudio.cs` — /tg/'s per-weapon melee hit at the body, from `MeleeHitInteraction.ServerApplyLivingHit`: `punch1–4` unarmed, `genhit1–3` blunt items, `bladeslice` for Slash, `egloves` for a knockdown (the stun baton), picked by `HitClipsFor`; `HealthVocalAudio.NoteHitSoundPlayed` then skips that hit's generic `FleshHit`, which still sounds for bullets and every other brute. `punchmiss` at the hand when a swing lands on nothing
  - `Systems/Audio/ItemCollisionAudioTrackIds.cs` — clip sets per `ItemCollisionMaterial` (metal, heavy metal, can, wood, plastic, glass) for `NoisyCollision`
  - `Systems/StructuralDamage/StructuralAudioTrackIds.cs` — hit, strain and break sets per material, wreckage thud, blast near, far and echo, under `Assets/Art/Sound/World/Destruction/` (/tg/ picks in its `TG/` folder). `StructuralAudioPresenter.OnBlast` picks the tier by listener distance: near up to `BlastFarDistance` (30 m), /tg/'s `explosionfar` for a blast of any size up to `BlastEchoDistance` (120 m), then /tg/'s `explosion_distant` echo at a flat volume for a big blast and nothing for a small one, as /tg/'s `shake_the_room`
- `Systems/Combat/CombatAudioTrackIds.cs` — `FlameJet` is the CC0 SS14 `Effects/fire.ogg` import under `Items/Weapons/Flamethrower/`, registered by `FlamethrowerPrefabSetup`; `FlamethrowerVfx` holds one pooled, occluded local loop until server pulses cease, bracketed by /tg/'s `welderactivate` / `welderdeactivate` (`FlameIgnite` / `FlameExtinguish`), and `NapalmSurfaceVfx` holds one quieter loop at the nearest audible burning surface. Also ballistic clips plus `FireFor(VisualStyle)` for energy weapons. /tg/ picks in `Firearms/TG/` and `Energy/TG/`: the M4 fires `gunshot2–4`, both pistols `gunshot` (the C-20r keeps SS14's), the laser `laser`, the ion rifle `ionrifle`, and an empty or reloading energy gun `empty`. Every ballistic gun reloads with /tg/'s one set (`FirearmSounds`: `MagazineOutFor` picks the full or empty eject by rounds left, then `gun_magazine_insert_full_1–5`, then `gun_chamber_round` / `gun_slide_lock_1–5`). A bullet hitting a body plays `pierce` (`BulletFleshHit`) in place of the generic `FleshHit`. SS14 `ship_svalinn` (laser), `plasma_cutter` (ion), `taser2`, `energy_metal1–2`, `energy_meat1–2`, and machine `beep` are under `Assets/Art/Sound/Items/Weapons/Energy/SS14/`, registered by `EnergyWeaponPrefabSetup` on the combat recipe aggregator. Credits and source paths are in ATTRIBUTIONS.
- `Assets/Scripts/SS3D/Data/Generated/Sounds.cs` — generated constants for the older clips (airlock open/close, bike horn, cans, generator, title stings)
- `Assets/Resources/AmbienceProfileCatalog.asset` lists the `AmbienceProfile` assets in `Assets/Content/Data/Ambience/`. Profiles reference their `AudioClip`s directly, so room tone needs no `Sounds.asset` entry. The catalog also holds the three wind layers and the space beds (/tg/'s `ambispace` and `ambispace2`, one track at a time). Clips live under `Assets/Art/Sound/World/Ambience/`, and long ones import as Compressed In Memory, because the catalog holds them all.
- Third-party credits: [Sound ATTRIBUTIONS](../../../Assets/Art/Sound/ATTRIBUTIONS.md). Sound effects may be CC0, CC-BY, CC-BY-SA or CC-BY-NC; the NC clips (SS14's metal breaks) are no longer played since /tg/'s `meteorimpact` replaced them, and custom-licensed music stays out. An SS14 clip with no `attributions.yml` entry falls under the SS14 README's default (CC-BY-SA-3.0, owner decision 2026-11-12); credit it as "SS14 default" in ATTRIBUTIONS so it can be found and replaced if its origin is ever disputed.

- `Systems/StructuralDamage/Editor/ExplosivePrefabSetup.cs` registers the five-second minibomb and fifteen-second charge countdowns, defused cue and small explosion under `Assets/Art/Sound/Items/Weapons/Explosive/SS14/`; `TimedCharge` seeks a single non-looping countdown recording from the synchronized fuse; blasts pick at random from `Explosion1`–`6` and /tg/'s `explosion1`–`3` (small: `MinibombExplosion`, `ExplosionSmall2`–`3`) under `Assets/Art/Sound/World/Destruction/`, through `StructuralAudioTrackIds`.

## Extension points

- **Check the [Sound Bible](../../../Tools/sound-bible/README.md) first** for which clip an action should play: its `sfx-choices.json` holds the owner's pick per action, and its page plays SS3D's clips next to /tg/'s (`Tools/sound-bible/tgstation/sound/`).
- **Find a clip first** in [art-asset-index.md](../../art-asset-index.md) → `art-available-for-import.json`. SS3D-Art has hundreds of unimported sounds, and some imported ones aren't registered yet.
- **/tg/ SFX pass:** the owner's per-action picks are in `Tools/sound-bible/sfx-choices.json`. Their clips are registered like any other (Register a clip, below). A /tg/ clip whose file name already names another asset's reference is registered as `Tg` plus its name (`TgExplosion1`, `TgIonRifle`): `ImportedItemPrefab.RegisterSound` refuses to re-point a reference that belongs to another asset. `SoundIdRegistrationTests` checks every audio clip id written in SS3D code is registered. A hit that brings its own sound (a punch, a bullet) calls `HealthVocalAudio.NoteHitSoundPlayed` first, so the body skips its generic flesh hit that frame.
- **Register a clip:** create an `ObjectAssetReference` under `Assets/Content/Data/ObjectAssetReferences/` with `Id = <clip asset GUID>` and `Database = AssetDatabases.Sounds`'s `DatabaseID`. Then add a matching `_key`/`_value` entry to `Sounds.asset`'s `Assets._list` (`_value` is `{fileID: 8300000, guid: <clip guid>, type: 3}`). Name it in the owning domain's `*AudioTrackIds` class. For a third-party import, add a row to ATTRIBUTIONS.
- **Registered but not wired (content decides):** The SS3D-Art `Socks`/`Shoes`/`Boots` walking loops in `Footsteps/` that per-step footfalls replaced. `GrilleHit`, `Rod1` and `TrayHit1-2` aren't in any `NoisyCollision` set.
  - `SpaceAmbience1`–`3`: /tg/'s space tracks replaced them as the space bed.
  - `ExplosionFar`, `ExplosionSmallFar`, `MetalBreak1`–`5`, `MetalCrunch`, `WoodDestroyHeavy1` and `NukeDiskInsert`: /tg/ picks replaced or dropped them. `NukeTick` is the syndicate bomb's beep only (`NukeAudioTrackIds.BombTick`); the nuke ticks with /tg/'s `timer` and plays `explosion_distant` station-wide as it detonates.
  - `Heartbeat` and `MaleScream1`: /tg/'s heartbeats and screams replaced them.
  - `TrayHit1-2`: SS3D has no serving tray for them to belong to.
  - SS14's `Rifle`/`Rifle2`, `PistolFire`, `Mk58Fire`, the `LtRifle`/`Smg`/`Pistol` `MagOut`/`MagIn`/`Cock` reloads, `LaserFire`, `IonFire` and `EnergyReady`: /tg/ picks replaced them. `Ric1`–`Ric5`: a bullet hitting a wall plays `BulletHit` only, the owner's pick.
  - SS3D-Art's `FlashlightOn`/`FlashlightOff` and SS14's `ExternalAirlockOpen`/`ExternalAirlockClose`: /tg/ picks replaced them.
- **Ad-hoc `AudioSource` users outside the pool:** `StructuralIntegrityPresenter` (hiss) and `FootstepAudio`, both routed to the SFX group and occluded through `AudioSourceOcclusion`.

## Depends on / Used by

- **Depends on:** [data-codegen](data-codegen.md) (asset databases)
- **Used by:** every domain with an `*AudioTrackIds` class above

## Related docs

- Parent: [audio](audio.md)
- Design (read-only): [audio.md](../../design/audio.md) §2, §3, §10
