> Code paths: Assets/Scripts/SS3D/Systems/Smoking/, Assets/Resources/Smoking/
> Entry points: Smokable, Lighter, CigarettePack, SmokeCloud
> Status: partial
> Verified: dbd2fc433 — 2026-12-26

# Smoking

## Overview

Cigars, cigarettes, a Zippo and a pack ([smoking.md](../../design/smoking.md)). The server keeps what has burnt and who pulls; each client shows it: the mesh shrinks, the ember glows, and a cloud of smoke of its own reacts to wind, walls and bodies. Built: the verbs, the mask slot, the seven gestures from SS3D-Art's smoking set, what tobacco does to the body ([plan](../../plans/smoking-effects.plan.md)), and the haze in a room full of smokers. Not built: fuel, other smokes. Only the operative's uplink sells any (the Syndicate's pack); nothing on the maps or in crates holds them yet.

**What it holds:** each smoke is a closed `SubstanceContainer` with its nicotine and room for a dip. It burns away with the length: `Smokable.ServerGiveOff` moves, twice a second, what was pulled on into the smoker's blood through `IInhaler` ([health](health.md)'s `BodyReagents`) and writes the rest off to `MatterAccount.Fire`. What nicotine, omnizine and withdrawal then do is health's and [substances](substances.md)'s.

**The smoky room** ([design](../../design/smoking.md) §6a) is a real gas, `AtmosConstants.TobaccoSmoke`, apart from the smoke each client draws. The same half-second step puts it in the smoker's tile (`SmokeAirCheck.GiveSmoke`); atmos spreads it, scrubbers take a small share a tick, and [atmospherics](atmospherics.md) sends and draws it as a haze. `SmokeCough` in [health](health.md) makes people cough in it.

## Start here

- `Systems/Smoking/Smokable.cs` — the smoke itself, on the server: burning, the pull, the breath, coughs, its heat, its butt
- `Systems/Smoking/SmokeDrag.cs` — how long a pull lasts and how strong its breath is, pure
- `Systems/Smoking/SmokeDose.cs` — how much of it is gone, what that gives off and what makes it go off when lit, pure
- `Systems/Smoking/DipSmokeInteraction.cs` — dips an unlit one in an open vessel, which offers it for the `IDippable` in the acting hand (`VesselVerbs`), or in a puddle, which the smoke offers
- `Systems/Inventory/Items/ItemStateIcons.cs` / `Systems/Smoking/SmokingIconPaint.cs` — the inventory icons that follow the state: the lighter open with a flame, a smoke glowing and as short as it is, in eight lengths
- `Systems/Smoking/SmokerBody.cs` — a body's mouth (the mask slot), its hands, what burns in them, and whose face a big breath reaches
- `Systems/Inventory/Items/CarriedFlame.cs` — where a carried flame or ember burns (its holder's tile, at its own height; nowhere when put away or in a disposal pipe, with a rider or by itself) and when it next heats the air: the lighter, the smokes and [construction](construction.md)'s welder share it
- `Systems/Smoking/LightSmokeInteraction.cs`, `PuffInteraction.cs`, `SmokeMouthInteractions.cs` — the verbs
- `Systems/Smoking/Lighter.cs`, `CigarettePack.cs` — and `LighterVisuals`, `CigarettePackVisuals` for their lids, flame and sounds
- `Systems/Smoking/LighterFlame.cs`, `Resources/Smoking/LighterFlame.shader` — the lighter's flame, a small solid fire that leans away from the air it moves through; its size is on the Zippo's prefab
- `Systems/Smoking/MouthPresenter.cs` — on the mask slot of `HumanHead.prefab`: hangs a smoke from the lips. `MouthPresenterPrefabSetup` puts it there ([entities-prefab-recipes](entities-prefab-recipes.md))
- `Systems/Smoking/SmokableVisuals.cs`, `BurningMesh.cs` — the shrinking mesh and the ember; the mesh is folded down, never rebuilt
- `Systems/Smoking/SmokeCloud.cs` — breaths and rings, as puffs (`SmokeMesh`, `Resources/Smoking/TobaccoSmoke.shader`); `SmokeStirrers` (what moves through the smoke), `SmokeAir` (still air's eddies)
- `Systems/Smoking/SmokeTrail.cs`, `Resources/Smoking/TobaccoTrail.shader` — the trail off the tip: a curve of points the air carries, drawn as one stream. The shader works out how much smoke a view ray passes through along each piece, and the pieces add up to the whole curve; `TobaccoSmoke.hlsl` is the colour and light both shaders share
- `Systems/Entities/Humanoid/Body/HeldItemGestures.cs` — the gestures' lengths and when they take effect ([entities-procedural-poses](entities-procedural-poses.md))

## Extension points

- **Another brand:** duplicate the cigarette's prefab and change its **Initial Mixture**, **Inhaled Share**, **Lung Wear** and burning times, as `SyndicateCigarette` does. Leave 15 mL of room over the mix, or it can't be dipped.
- **Another smoke:** duplicate the cigarette's prefab, give it its mesh and butt, and set **Alone Seconds**, **Pull Seconds**, the visuals' tip and shortest length, and its **MouthSocket**. It lies along Z in its blend's export, the lit end at +Z, and its mesh must be readable.
- **Another light:** implement `ISmokeLight`, offer `LightSmokeInteraction.WithClicked` among the item's target interactions and call `LightSmokeInteraction.AddFor` from its source interactions, as `WeldingTool` does. Without the first, a smoke used on it runs the item's own click: a lit welder was switched off. Keep its flame in a `CarriedFlame`.
- **Retune the smoky room:** **Smoke Moles** on each smoke's prefab is what a whole one leaves; `AtmosPortConstants.ScrubberSmokeShare` is how fast a scrubber clears it; **Tobacco smoke** on the renderer asset's Atmos feature is from how many moles it shows, how thick, how patchy and its colour; `SmokeCough` holds the coughs. `atmos gas smoke 25` in the F12 console fills a room at once. In a 5×5 room with one scrubber, one smoker settles near 0.05 mol a tile and four near 0.55; it shows from 0.06 and makes people cough from 0.3.
- **Retune the smoke:** the constants at the top of `SmokeTrail` and `SmokeCloud`; the shaders hold how it breaks up. `SmokeCloud.Step` runs it without frames, for a look outside Play.
- **Where it sits:** the prefab's `Attachment` for the hand, its `MouthSocket` (Z out of the mouth) for the point the lips hold (deep enough that the face hides the whole blunt end: 2.2 cm in from where the cigar reaches its full width), `MouthPresenter` on the head for the lips. The hand meets those lips in the four "Interact Smoke" clips of `HumanActions.asset`, so move their hand points with them. The `Attachment` lands on the hold's grip point (Soda in `HoldGuidePoses.json`), also during a gesture, not where the `hold.r` bone rests: measured from the bone, a smoke misses the lips by 6 cm.

## Pitfalls

- **The source of a click in the world is the held item, not the hand:** `Source is Hand` and `HeldBy.BodyOf` are false there, true for the use key and a hand's slot. The smoking verbs ask for the acting hand (`HeldItems.GetActingHand`, `GetHeldItem`) and what it can get at (`SmokerBody.CanGetAt`: loose or in an open locker within reach, or carried at any depth).
- **The head part has an Animator of its own**, without a skeleton, so `GetComponentInParent<Animator>` from the mask slot is not the body's. A presenter that finds no head puts the smoke in the slot's spot by the neck, with no error, and no breath leaves the lips. Check placement by running `Present` on `Human.prefab`, never by placing a smoke on the head yourself.
- **Hand and head are posed late in the frame:** the Animator keeps evaluating under the procedural body, so anything that reads where a held item is before that body's `LateUpdate` gets the Animator's pose, centimetres away. `SmokableVisuals`, `LighterVisuals` and `SmokeCloud` run at 1000 and later.
- **A flame drawn as a child of the item gets into its icon** as a solid white shape: the icon is a picture of a copy of the item as it is then, with its materials swapped. `LighterVisuals` takes it off in `IIconPose.PoseForIcon` and puts a plain one there (`SmokingIconPaint`). The copy only knows what is in serialized fields, so the state its icon shows is one (`_iconLit`), and property blocks are lost to the swap.
- **Lighting someone else's needs its own gesture:** the lighting clips bring the flame to one's own lips or other hand. `LightSmokeInteraction.Clip` holds the light out (`InteractionClip.HoldOut`) when another body carries the smoke, and `HoldOutPoint` (`IHeldOutInteraction`, which `InteractionFacing` reads) stops the hand where the flame meets the end of it; aimed at the smoke itself, the fist went into their face. `InteractionClip.Reach` is no use there: it takes effect at once and goes to no point.
- **Nothing in `ActionMessages` or `Interactions` may name a type of this folder:** smoking uses both, and `SystemsFolderCycleTests` counts folders that use each other. Its line keys are in `ActionMessages/SmokingLines.cs`.
- **`MouthPresenter` requires the mask slot's `AttachedContainer`**, so that can't be taken off a copy of the body before it. `OfflineHumanoid` drops every `IItemPresenter` first; until it did, the lobby's preview kept a networked slot (fixed 2026-12-26).
- **A smoke in the mouth shows nothing without `MouthPresenter`:** the clothes displayer skips an item without a `Cloth`, with no error.
- **A gesture mirrors with the selected hand:** lighting with the smoke's hand selected swaps the arms, so the lighter's hand plays the smoke's part. Accepted.
- **Offer a verb between two held things from the clicked one.** A click on the other hand's slot acts from the `Hand`, which asks no source verb of what it holds; only a click in the world acts from the item. The dip and the lighting both missed the slot that way.
- **Read the air, heat it and set off a blast at `CarriedFlame.IsInTheOpen`'s point**, never at the item's own: a hand up against a wall holds the item inside the wall, where there is no air and no tile to heat, and a blast that starts in a wall's tile doesn't get out of it (`ContainerHazards.Raise` takes the point).
- **A smoke that goes out must drop its pull** (`SmokeDrag.Reset`): nothing ticks an unlit one, so the pull went on and came out as a full breath once it was lit again.
- **An ember is not a fire:** `Smokable` warms its tile with `AtmosSubSystem.ServerExposeEmber`. `ServerExposeHeat` without `openFlame` means the whole tile burns: it heated the oxygen tank in the smoker's survival box until it broke, throwing scraps, a few seconds after lighting up (fixed 2026-12-26).
- **A gesture with a carried item turns the body nowhere** (`InteractionFacing.ActsOnCarriedItem`): the item turns with the body, so each puff of a held key turned the smoker further round (fixed 2026-12-26).
- **Don't draw the trail as a ribbon or as puffs:** a wide ribbon that turns on screen folds into a fan of bright lines, and overlapping puffs read as beads. `TobaccoTrail.shader` has neither because its pieces add up exactly; that holds only while neighbours share the width, age and metres where they meet.
- **Don't light the haze by what is under the pixel:** a wall has no floor under it, and the haze in front of one glowed in a dark room. `AtmosTobaccoLight` reads the light on the floor below the smoke instead.
- **A preview of the haze needs the registry's gas looks** (`GasVisualProfileBuilder.Build(registry)`): with `CoreDefaults`, plain air shows as white fog.
- **The smoke follows the station's light**, so a preview without a lamp shows it nearly black.

## Tests

- EditMode `SmokeDragTests` (the pull and its breath), `BurningMeshTests` (the shape at each length), `SmokeDoseTests` (what a burning one gives off), `SmokeCoughTests` (coughs in a smoky room), atmospherics' `ScrubberFilterTests` and `AtmosDirtyChunkTrackerTests` (the haze cleared and sent), `Matter/SmokeContentsTests` (what the shipped ones hold, dipping, and what reaches the blood, through a server's ledger), `SmokeLightingTests` (what a click and the menu offer on smokes, lights and packs, wherever they are, where a carried flame burns, and whose face a breath reaches), `MouthPresenterTests` (both smokes on the lips of `Human.prefab`), `SmokingFrameOrderTests` (they show after the body is posed).
- Not covered: the icons, a dead smoker, a cough in a disposal pipe, dipping in a puddle, the verbs over the network, and the smoke's look, which is judged by eye.

## Depends on / Used by

- **Depends on:** [health](health.md) (`IInhaler`, coughs), [substances](substances.md) (its contents, `ContainerHazards`), [interactions-framework](interactions-framework.md), [inventory](inventory.md) (hands, mask slot, presenters), [combat](combat.md) (`TwoHandedWeaponRules.FindOtherHand`), [disposal](disposal.md) (`StowRegistry.IsInPipe`), [atmospherics](atmospherics.md) (heat, oxygen, wind, the gas it leaves), [rendering](rendering.md) (station light, the fires' colours), [action-messages](action-messages.md), [examine](examine.md), [audio](audio.md)
- **Used by:** [construction](construction.md) (the welding tool lights smokes)

## Related docs

- Design: [smoking.md](../../design/smoking.md)
- [INDEX.md](../INDEX.md)
