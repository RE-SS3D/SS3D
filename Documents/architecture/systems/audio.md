> Code paths: Assets/Scripts/SS3D/Systems/Audio/
> Entry points: AudioSubSystem, AmbienceSubSystem, PersonalAudioSubSystem
> Status: partial
> Verified: 10db04bb3 — 2026-12-23

# Audio

## Overview

Networked positional SFX/music playback, split out of [chat-audio-screens](chat-audio-screens.md)
once Phase 1 of [audio-foundation](../2026-07_audio-foundation.md) shipped client-local occlusion.
`AudioSubSystem` owns a per-client pool of `AudioSource`s; the server calls `PlayAudioSource` (server only),
which fans out via `[ObserversRpc]` so each client plays its own pooled source at the given world
position with Unity's own distance falloff (`minDistance`/`maxDistance`). The server itself runs no
pool (`#if !UNITY_SERVER` — playback is observer-only). Per [audio.md](../../design/audio.md) §1,
occlusion and (later) ambience are **client-local presentation**, not server state — a wall muffles a
sound *for a given listener*, which the server's "play clip X at position P" RPC has no notion of.

## Start here

- `Assets/Scripts/SS3D/Systems/Audio/AudioSubSystem.cs` — pool: `PlayAudioSource` / `StopAudioSource` (server) → `RpcPlayAudioSource` (observers); `PlayAudioSourceLocal` (returns a voice handle, accepts `startTime` for a synchronized recording) / `StopAudioSourceLocal` play on this machine's pool only (no-op on the server), for a domain's own synced or buffered state; `StopAudioSourceLocal` stops and returns to the pool every pooled source under the parent (`ReleaseSourcesUnder`, `JukeboxAudioTests`); only a source that can play is handed out (`FirstIdle`: one taken off an object in the frame it is destroyed stays disabled); pool sizing and periodic purge (`PurgeIdleAudioSources`: drops destroyed sources, trims idle ones to the minimum; `AudioSourcePurgeTests`)
- `Assets/Scripts/SS3D/Systems/Audio/AudioSourceOcclusion.cs` — client-local occlusion (§3, a `SS3D.Utils.LineOfSight` consumer), added to every pooled source and primed by `PrepareForPlayback` before each `Play()`; pure math in `AudioOcclusionState.cs` (`AudioOcclusionStateTests`)
- `Assets/Scripts/SS3D/Systems/Audio/AmbienceSubSystem.cs` — Phase 2 per-Area ambience crossfade (§2); self-bootstrapped, polls the local player's area every 0.5 s, two non-positional sources, no occlusion. Plays the `AmbienceProfile` for the area's resolved id (`AmbienceProfileCatalog`, loaded from Resources), or the generic `station` profile: a bed, occasional clips timed by `AmbienceScheduler`, and the catalog's thin air bed underneath. A `PowerGated` bed fades with `AreaSubSystem.IsAreaEquipmentPowered`. Outside any area, silence. Replaces legacy `AmbienceHandler.cs`.
- `Assets/Scripts/SS3D/Systems/Audio/ListenerAirTracker.cs` / `AudioAirState.cs` — air and wind at the listener from this client's atlas, no messages; pure muffle curve and wind crossfade in `AudioAirState`. `AmbienceSubSystem` publishes the level as `AudioSourceOcclusion.ListenerAir`, halved while the player is shut behind a [locker](furniture.md)'s door (`StowRegistry.IsBehindDoor`)
- `Assets/Scripts/SS3D/Systems/Audio/AmbientLoopSubSystem.cs` — machine hums (§3): 12 client-local voices lent to the nearest running `AmbientLoopSource`s, each occluded through `AudioSourceOcclusion`; choice is pure in `AmbientLoopSelection.cs`, and each kind's clip, level and reach in `AmbientLoopTrackIds.cs`. A kind with `StaysInArea` (the air alarm) only takes a voice while the listener stands in the machine's own Area (`IAmbientLoopArea`, resolved client-side through `AreaSubSystem.TryResolveAreaIdForDevice`), so it says which room is alarming instead of carrying through walls. Wall-mounted kinds (air alarm, APC) set `FrontOffset`, so their voice sits just past the wall face (`AmbientLoopSource.EmitPosition`); at the tile centre the wall's own 1 m collider occluded them beyond point-blank range
- `Assets/Scripts/SS3D/Systems/Audio/LocalHearing.cs` — how well this player's own ears work (§4): one factor, 1 to 0.1, that `AudioSourceOcclusion` multiplies into the air's on every source, and `AmbienceSubSystem` into its beds. A sound played straight from a prefab's own source has no occlusion and must multiply it in itself, as `SupermatterCrystalView` and `GeigerCounter.Click` do. [health](health.md)'s `SensesView` is its only writer, from deafness and from shock
- `Assets/Scripts/SS3D/Systems/Audio/PersonalAudioSubSystem.cs` — Phase 3 owner-only heartbeat, breathing, alert ding and ringing ears (§4), non-positional. The ringing is a loop made in code (`SetRinging`): no clip in the repo rings. Driven by `HealthPersonalAudioMapper` / `StaminaPersonalAudioMapper` from each domain's existing local-owner hook.
- `Assets/Scripts/SS3D/UI/MainHud/Components/AlertStackAudioMapper.cs` — Phase 4 (§6): `HasNewAlert` diff; `MainHudSubSystem.PushAlertState` is the single funnel that calls `PlayAlertCue()`
- `Assets/Scripts/SS3D/Systems/Audio/FootstepAudio.cs` — client-local footfalls, not the pool: one clip each time a foot lands (`ProceduralHumanoidAnimator.FootLanded`, on every peer, so no messages), on a per-foot child source at the plant point. The floor comes from the Turf, then Plenum, `TileObjectSo.footstepSurface`; the footwear from the shoe slots, `EvaGearController.WearsSealedSuit` and `MagbootsAnchored`. The clip set and loudness come from `FootstepSounds` (pure, after /tg/'s footstep tables). A foot in a gib's pool squishes over its footfall (`GibAudio`), and in liquid splashes: `FootstepAudio.Underfoot` asks floor liquid, which Audio doesn't reference, for the clip (`FloorLiquidAudio.StepIn`, [liquids](liquids.md)). Silent while down, crawling, seated, dragged or floating (`IsOnItsFeet`), and for steps on the spot (turning, settling the feet). With no procedural body it steps on a timer from speed. Off on a dedicated server (`UNITY_SERVER`). On `Human.prefab` via `Entities/Editor/FootstepContentSetup.WireHuman`
- `Assets/Scripts/SS3D/Systems/Audio/LocalVoice.cs` — one client-local positional voice under a body: a 3D SFX `AudioSource` on a named child with its own `AudioSourceOcclusion`, moved to each sound's point and played there. `FootstepAudio` and `RagdollThudAudio` make theirs here; a new body sound that every peer works out for itself should too
- `Assets/Scripts/SS3D/Systems/Audio/NoRepeatClipPick.cs` — a random clip from a set of sound ids, never the one picked last; loads it from the Sounds database and names a missing one
- `Assets/Scripts/SS3D/Systems/Audio/RagdollThudAudio.cs` — client-local soft thuds while a body lies ragdolled (`Ragdoll.IsRagdollPhase` or `IsKnockedDown`), not the pool. Only the server simulates ragdolls, so no peer gets collisions for them: it reads each `RagdollPart`'s height every LateUpdate and thuds when one that was dropping at 1.5 m/s or more stops (below 35% of that speed) with something other than its own body within 0.4 m below. /tg/'s `bodyfall` (`HealthAudioTrackIds.BodyFall`) at 0.12–0.4 volume, lower pitch for harder landings (full at 5 m/s), one per body each 0.15 s and four per fall (refilled after 1.5 s quiet), on one child source occluded through `AudioSourceOcclusion`. The knockdown's own fall sound stays the server's (`HealthVocalAudio.PlayBodyFall`). `FootstepAudio.Awake` adds it at runtime (Audio may reference Entities, not the other way); off on a dedicated server
- `Assets/Scripts/SS3D/Systems/Audio/NoisyCollision.cs` — server-side item collision sounds; `CollisionSoundLimiter.cs` caps them per item and overall, through `AudioSubSystem.TryPlayCollisionSound`
- `Boombox.cs`, `JukeboxPlayback.cs`, `ChangeMusicInteraction.cs`, `ListenerPosition.cs`, `AudioType.cs` — jukebox, music swap, listener follow, `Sfx`/`Music`/`Ambient` enum. The server only sets the jukebox's `JukeboxPlayback` SyncVar (on, song, start tick); every client, the host's included, plays from it, joining a song partway for a late observer. Losing power turns it off. Volume 1, full within 4 m, silent past 18 m.
- `Assets/Content/Systems/Audio/Resources/MainMixer.mixer` — `Master` → `Music`/`SFX`/`Ambience`/`Personal` groups, each with an exposed volume (`MasterVolume`, `MusicVolume`, `SFXVolume`, `AmbienceVolume`, `PersonalVolume`) driven by `PlayerSettingsSubSystem` ([2026-10_player-settings](../2026-10_player-settings.md)). Pool prefabs (`SFXAudioSource.prefab`, `MusicAudioSource.prefab`) target their groups by reference. Music sources roll off linearly: Unity's logarithmic rolloff stops falling at `maxDistance`, which left the jukebox at 15 % across the whole station.
- `Assets/Scripts/SS3D/Systems/Audio/MainAudioMixer.cs` — runtime handle on the mixer (`Resources.Load`) plus group/parameter names; code-built sources (ambience, personal, footsteps) set `outputAudioMixerGroup` through `FindGroup`
- `Assets/Scripts/SS3D/Systems/Audio/SoundPitch.cs` — /tg/'s `vary`: `SoundPitch.Vary()` is a random pitch over its `get_rand_frequency` range (0.73 to 1.25); `VaryVoice()` is its narrower emote range (0.91 to 1.09), for screams, gasps, choking and groans
- Clips, track ids and registration: child map [audio-content](audio-content.md)

## Extension points

- Positional sound: `SubSystems.Get<AudioSubSystem>().PlayAudioSource(AudioType, clipId, position, parent, ...)` (server-only). Its `startTime` skips a recording's quiet opening, for a sound that must be heard with a gesture (`MouthAudio`). Route anything that should occlude through the pool.
- Pitch variation: pass `SoundPitch.Vary()` as a one-shot's `pitch` where /tg/ passes `vary = TRUE`, never a hand-written `Random.Range`. Melee, guns, bullet and structural hits, blasts, sparks, tools, footsteps, item collisions, door motors, lockers, body falls, cleaning gear and extinguishers use it (an airlock's deny beep and bolts stay fixed, as in /tg/); other sounds still carry their own narrower ranges. Leave loops and synchronized recordings at a fixed pitch.
- Positional sound a client derives from a message it already has: `PlayAudioSourceLocal` plays on the same pool with no message, as `StructuralAudioPresenter` does. Listener position: `AudioSourceOcclusion.TryGetListenerPosition`.
- Energy weapon reports/impacts: `CombatAudioTrackIds.FireFor(VisualStyle)` selects the registered SS14 energy set; `EnergyWeaponPrefabSetup` registers clips alongside the combat content. Ion rifle, laser rifle and taser are metal collision entries in `AudioContentPrefabRecipes`.
- A new item's collision sound: add it to `Materials` or `SilentItems` in `Audio/Editor/AudioContentPrefabRecipes.cs`, then call `SetupItemCollisions` (or **SS3D → Audio → Run Content Prefab Recipes**). `ItemPrefabs_MatchTheRecipeLists` fails until you do. A prefab variant inherits its base's entry.
- Area ambience: tag the room's department, or set an override in the Map Editor room form or with `AreaSubSystem.SetAreaAmbienceProfileId(areaId, profileId)` (server). In game, the `areaambience (profileId|clear)` console command (`AreaAmbienceCommand`) targets the caller's own area. Syncs via `RpcSyncAreaProfiles` (BufferLast, shared with room light profiles).
- Machine hum: implement `IAmbientLoopState` from synced state, add an `AmbientLoopKind`, and list the prefab in `AudioContentPrefabRecipes.MachineLoops` (an item instead carries its `AmbientLoopSource` on its own prefab). For a sound that should stay in its room, set `staysInArea` on its `AmbientLoopSettings` and implement `IAmbientLoopArea` on the machine. `MachinePrefabs_MatchTheRecipeList` fails if a prefab with that state isn't listed.
- Personal cues (e.g. virology symptoms, audio.md §4): `SetHeartbeatIntensity`, `SetStaminaBreathingIntensity` / `SetHealthBreathingIntensity` (max-merge), `SetCalmBreathingIntensity` and `SetOnInternals`, which silences the calm loop while a tank gives breath. Internals have no loop: `EvaGearController.ServerSetInternals` plays the SS14 valve clip (`AudioTrackIds.InternalsOn`) once, positionally, when they open; closing is silent. This diverges from armor.md §6 ("you hear your own breathing while internals are on") by owner choice (2026-11-14): the calm loop sounded out of breath. Build no parallel non-positional path.
- Code-built `AudioSource`: set `outputAudioMixerGroup = MainAudioMixer.FindGroup(...)` so the player's category slider reaches it (ambience, personal, footsteps, blast, structural hiss, the comms chime and main-menu music all do). Unrouted sources play under Master only.
- Looping machine sound (e.g. `FuelPowerGenerator`): sync the running state with an `[ObserversRpc(BufferLast = true)]` that calls `PlayAudioSourceLocal` / `StopAudioSourceLocal`.
- New positional source: add `AudioSourceOcclusion` and call `PrepareForPlayback` before `Play()`, or it ignores walls and keeps playing in vacuum. Set `IgnoresWalls` for one that should only take the air. A clip shorter than the muffle's ease (a footstep) calls `PrepareSettled`, which takes the wall's muffle at once.
- A new floor's footstep sound: set `footstepSurface` on its `TileObjectSo` asset (the default is `Floor`, tile), and add a case to `FootstepAudioTests.FloorAsset_SaysWhatItSoundsLikeUnderfoot`. A new floor sound is a `FootstepSurface` value plus its sets in `FootstepSounds`; new clips are `Footstep*.ogg` under `Art/Sound/Entities/Humanoid/Footsteps/`, levelled to about -22 dB mean with peaks at most -3 dB (/tg/'s recordings are near-silent as they come, and Unity's import doesn't raise them), registered by `FootstepContentSetup` from **SS3D → Entities → Run All Human Prefab Recipes**.
- Volume settings: `SubSystems.Get<PlayerSettingsSubSystem>().SetVolume(PlayerVolume, linear)`; never `SetFloat` the exposed volumes from elsewhere, the next settings apply overwrites them.
- Menu music: `MenuMusicSubSystem` (client-only, created by `SystemsBootstrap`, non-positional, Music group, tracks from the main-menu catalog). The main menu and the lobby each report whether their screen wants it (`MenuMusicDemand`); it plays when one does and the player's Menu music setting is on. `PlayerSettingsSubSystem` pushes that setting into `MenuMusicSubSystem.Enabled`, because Audio must not reference Settings (`SystemsFolderCycleTests`). A join hands over from menu to lobby, so it carries on through the session load ([lobby effort](../../archive/architecture/2026-11_lobby-character-window.md) Decision 15).
- Not built yet: PDA notification cues; see [audio-foundation](../2026-07_audio-foundation.md).

## Pitfalls

- **Furniture muffles sounds (deviation from [audio.md](../../design/audio.md) §1):** `AudioSourceOcclusion` counts any solid collider on the Default layer, so a locker or a machine between you and a sound muffles it. The design wants walls and closed doors only, as speech does since 2026-12-21 (`SpeechBlockers`).
- **A solid object muffled the sounds it makes itself:** the occlusion ray ends inside the emitter, so an airlock's own leaves and proximity trigger counted as a wall from 1.5 m out (v0.24, 2026-12-10). Occlusion asks `LineOfSight.HasLineOfSightInto`, which skips triggers and the colliders the sound lies in.
- **Footsteps were silent from 2026-11-11 with no error.** `FootstepAudio` was added at runtime by `HumanoidPredictedMovement`, and deleting that script removed the only `AddComponent`; nothing referenced the component, so nothing failed. It is now on `Human.prefab` through a recipe, and `FootstepAudioTests.Human_HasFootstepAudio` fails if it goes. A component added from code that something else deletes leaves no trace: prefer the prefab recipe.
- **`PrepareForPlayback` starts a sound clear and eases into the wall's muffle** over about a quarter second, so a footstep behind a wall played through it at full volume. Short one-shots on a kept source call `PrepareSettled`.
- **`Audio/Editor` compiles into the runtime `SS3D.Systems` assembly**, which has no Addressables editor reference, so an `Audio/Editor` recipe cannot register a clip (`ImportedItemPrefab.RegisterSound`). The footstep content recipe lives in `Entities/Editor` (`EntitiesEditorAssembly`) for that reason.

- **A prefab recipe save bakes `[RequireComponent]` into the prefab.** `SaveAsPrefabAsset` added `PlacedTileObject` and `AuthLogDeviceBehaviour`, both `NetworkBehaviour`s, to GasPump, AirAlarm and APC when `SetupMachineLoops` first ran, and refreshed stale fields. The machine loops went in by text to keep those out. Read the prefab diff after any recipe run.
- **Missing atmos data is not vacuum.** A pure client's atlas holds only chunks that changed since it joined, so `MaskEmpty` or a tile outside the atlas means unknown. Reading it as 0 kPa silences every late joiner with no error. `AudioAirState.ResolveAir` calls it air unless the server's `IsFloating` says open space, so a late joiner who missed a settled breach hears air there until [atmos client sync](../2026-07_atmos-client-visualization-sync.md) Phase 2 sends a late-join bootstrap. Designed around 2026-11-05.
- **`AudioSourceOcclusion` can be asked to play where `Awake` never ran.** EditMode tests drive `StructuralIntegrityPresenter`, so `AddComponent` then `PrepareForPlayback` must work with no `Awake`; it caches its components itself. Hit 2026-11-05.
- **Occlusion is client-local — do not gate it behind a server guard or an RPC.** The listener position only
  exists on each client; baking a muffled/clear decision into the server RPC would require per-observer
  variants of every play call. `AudioSourceOcclusion.Update()` runs unconditionally on whichever machine
  owns the `AudioSource` instance (clients only, since the server never builds a pool).
- **Reuse `SS3D.Utils.LineOfSight`, do not fork a raycast.** Same shared occluder mask
  (`LayerMask.GetMask("Default")`) as Drop, combat LOS, and comms occlusion — solid geometry that
  should occlude sits on the `Default` layer in this project, not a dedicated `Walls` layer.
- **Occlusion rays must not cast at feet height.** `ListenerPosition` follows the body root, and
  plenum/airlock-tile colliders on `Default` top out near y=0 — a root-height ray false-positives on
  the floor and muffles every pooled SFX. Sample planar LOS at chest height
  (`AudioSourceOcclusion.OcclusionSampleHeight`) so walls still block and floors don't.
- **Item collision sounds can't be client-side.** `Item.OnStart` makes rigidbodies kinematic on client-only peers, so `OnCollisionEnter` only fires on the server. Each sound is a message, which is why `CollisionSoundLimiter` runs there; don't call `PlayAudioSource` from a new collision path without it.
- **`AudioMixer.SetFloat` is ignored when called from `Awake`.** `PlayerSettingsSubSystem` loads in
  `OnAwake` but first applies volumes in `OnStart`; an exposed parameter set any earlier silently keeps
  its snapshot value.
- **Exposed volumes replace the snapshot value.** The `Ambience` group's snapshot level (≈−10 dB) is
  overwritten by the Ambience slider at boot. Balance levels in the settings defaults, not the snapshot.
- **`MainMixer` Master defaults to 0 dB.** The inherited snapshot had Master at ≈−20 dB (~10% linear);
  pooled SFX/Music route through it, so that alone made every diegetic sound inaudibly quiet even with
  clear LOS. Per-category balance is a tuning pass — don't re-bury Master as a stand-in for it.
- **Do not call `LayerMask.GetMask` / `NameToLayer` from a MonoBehaviour field initializer or static
  ctor.** Unity throws `UnityException` during `AddComponent` type init (pool create path hit this on
  `AudioSourceOcclusion`). Resolve lazily or in `Awake` — same rule `VisionSubSystem` already documents.
- **Pooled sources are never destroyed between plays** — the same `GameObject` is reused, so
  `AudioSourceOcclusion` state (cutoff, volume scale, occlusion flag) persists across unrelated clips
  unless reset. `AudioSubSystem.RpcPlayAudioSource` must call `PrepareForPlayback(volume)` before every
  `Play()` — skipping this leaves a newly played sound inheriting the previous clip's muffle.
- **A long clip follows the air while it plays:** `AudioSourceOcclusion` rescales every frame from `ListenerAir`, so a room venting under a 3–5 s blast swallowed the boom. A blast calls `HoldStartAir()` on its source (`StructuralAudioPresenter.OnBlast`), and the clip keeps the air it started in. `PrepareForPlayback` clears the hold, so the pooled source's next clip hears the vacuum.
- **`AmbienceHandler` is legacy — do not wire new features onto it.** No `AreaSubSystem` awareness, no
  power gating; `AmbienceSubSystem` (Phase 2) replaces it wholesale rather than extending its
  `_air`/`_windiness` fields.
- **Breathing contributors must max-merge:** stamina and health both drive heavy breathing. Use
  `SetStaminaBreathingIntensity` / `SetHealthBreathingIntensity` — a single setter lets the last
  writer silence the other domain's cue.
- **Breathing loops fade back (`BreathingHabituation`):** after 12 s at one level a heavy or calm breathing loop fades
  to 35 % over 12 s; a rise of 0.2 intensity renews it and silence resets it (2026-12-06 playtest: the 4 s heavy loop
  played for minutes). Lungs alone are silent down to one lung's worth: they don't heal, and pressure leaves them at 75 %.
- **"New alert" means None → any severity, not any change.** `AlertStackAudioMapper.HasNewAlert`
  deliberately does not fire on Warning → Critical escalation — the visual chip is already showing,
  so re-cueing it would contradict §6's "not a continuous loop, only draws attention when something's
  actually wrong" restraint. Route any future alert-audio change through this diff, not a raw
  field-by-field equality check.
- **`StopAudioSource(parent)` stops every pooled source under that NetworkObject.** A finished clip stays
  parented where it played, so stopping only the first child found used to stop a stale source and leave
  the jukebox's new song playing over it. Don't parent unrelated one-shots to a NetworkObject whose
  sound you stop, or the stop kills them too. Prefer `parent: null` for
  transient SFX (gunfire already does).
- **A process-wide DDOL subsystem outlives any one player body.** `AmbienceSubSystem` never gets
  destroyed/recreated across disconnect/respawn/map-reload the way a `NetworkSubSystem` on the hub
  does, so it clears its own `_lastResolvedAreaId`/`_currentTrackId` when `LocalPlayerObjectChanged`
  reports no body — otherwise ambience loops the last live area's track forever with nothing left to
  poll, and a fresh map's `AreaId`s can numerically collide with the old ones. `PersonalAudioSubSystem`
  used to trust its driving consumers alone (`HumanHealthController.ClearScreenEffectsIfDriving`), but
  stamina never pushes a final zero and the health clear skipped internals, so breathing kept looping
  under the launcher after Leave. It now zeroes every target when `LocalPlayerObjectChanged` names a
  different (or no) body, and stops every source outright on `SceneManager.sceneUnloaded` for Game.
  Do not rely on `LocalPlayerObjectChanged(false)` alone at session end: `Entity.OnDestroyed` checks
  `IsOwner`, which is already false by then. `AmbienceSubSystem` had the same leak (bed, wind and
  occasional clips kept playing under the launcher after Leave) and now also hard-stops every source and
  clears its profile/air state on `sceneUnloaded` for Game.
- **`PlayAudioSource` reaches only the observers present at that moment.** A loop started that way
  (machine hum, generator) is silent for late joiners and clients re-entering AOI. Persist the state in
  a `BufferLast` ObserversRpc that calls `PlayAudioSourceLocal`; and call `PlayAudioSource` /
  `StopAudioSource` from server code only (from a client they log "server is not active" and return).

## Tests

- EditMode: `AudioAirStateTests`, `AudioOcclusionStateTests`, `HealthPersonalAudioMapperTests`, `StaminaPersonalAudioMapperTests`, `AlertStackAudioMapperTests`, `PlayerAudioMixTests`, `PlayerSettingsStoreTests`. `Testing/ui/validate.sh --steps mppm:breach` proves a remote client hears wind and thinning air from its own patches. Pool playback, occlusion and the mix itself have no automated coverage; check them by ear.

## Depends on / Used by

- **Depends on:** [area](area.md) (`AreaRecord.EffectiveAmbienceProfileId`, `TryResolveAreaIdForWorldPosition`, `TryGetAmbienceProfileId`), [electricity](electricity.md) (`MachinePowerConsumer` gates Boombox; `FuelPowerGenerator` loop), [entities](entities.md) (`LocalPlayerObjectChanged` — `ListenerPosition` / `AmbienceSubSystem`)
- **Used by:** [chat-audio-screens](chat-audio-screens.md); [health](health.md) (`HealthPersonalAudioMapper`, hit/gasp/blood via pool); [stamina](stamina.md) (`StaminaPersonalAudioMapper`); [inventory](inventory.md) (`AlertStackAudioMapper` / `MainHudSubSystem.PushAlertState`); [combat](combat.md) (gunfire/reload + `FleshHit`); [furniture](furniture.md) (airlock open/close/deny + boombox; the cracked-wall hiss is a consolidation candidate); [structural-destruction](structural-destruction.md) (impacts, breaks, blasts via `PlayAudioSourceLocal`)

## Related docs

- Design (read-only): [Documents/design/audio.md](../../design/audio.md)
- Architecture effort: [2026-07_audio-foundation](../2026-07_audio-foundation.md); [ambience-and-impact-audio](../../archive/architecture/2026-11_ambience-and-impact-audio.md); health feel clip registration also in [2026-07_health-env-feel](../../archive/architecture/2026-07_health-env-feel.md)
- Precedent: [2026-07_screen-space-effects](../../archive/architecture/2026-07_screen-space-effects.md) (client-local snapshot-mapper pattern)
