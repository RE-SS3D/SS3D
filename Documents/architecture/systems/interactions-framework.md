> Code paths: Assets/Scripts/SS3D/Interactions/
> Entry points: IInteraction, IInteractionSource, IInteractionTarget, InteractionPipeline, InteractionIdentifier, InteractionId
> Status: shipped
> Verified: 5bd647ee7 — 2026-12-30

# Interactions (framework)

## Overview

Shared interaction contracts used across all gameplay systems. Defines how interaction sources discover targets, build `InteractionEntry` lists, and route client/server execution. Domain systems implement `IInteraction` on behaviours; runtime routing lives in [interactions-runtime](interactions-runtime.md).

RPCs identify interactions with `InteractionIdentifier` (`InteractionId` + `targetComponentIndex`), never display `GetName()`. An `InteractionId` comes from the interaction's type (contributor-scale debt I7), so a new interaction writes no name and can't share one; a type that stands for several interactions (an assembly step per rule, a store per container, a verb enum) adds a variant key. The wire carries the id's 32-bit hash. Each interaction declares the gesture the body plays, `IInteraction.Clip` (`InteractionClip`); `InteractionAnimation.ChooseClip` turns it into a take.

**Discover contract** (TECH_DEBT 1.3 / [2026-07_interaction-discover-contract](../../archive/architecture/2026-07_interaction-discover-contract.md)): Discover produces **candidates**; `FilterAndSort` is the sole full viability gate for menus/RPC. Target-bound entries have `Target != null`; source-only (e.g. Drop) use `InteractionEntry.SourceOnly` (`IsSourceOnly`, wire index `-1`). `InteractionEvent.HasPoint` is explicit — never treat `Point == zero` as unset.

## Start here

- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteraction.cs` — core contract (`Id` and `Clip` with default bodies, `Priority`, server-only `Start`)
- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteractionSource.cs` — objects that offer interactions (hands, items); `CreateSourceInteractions(..., context)`
- `Assets/Scripts/SS3D/Interactions/InteractionSource.cs` — base class of every source; `UpdateInteractions` runs the interactions in progress
- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteractionTarget.cs` — objects that receive interactions
- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteractionSourceExtension.cs` — source extensions; Discover contract in XML remarks. `IBodySourceExtension` marks one on a hand that is also asked while the hand holds an item, through the item (`InteractionSource.CreateSourceInteractions` walks up the `Source` chain)
- `Assets/Scripts/SS3D/Interactions/Interfaces/IMenuOnlyInteraction.cs` — never a plain click; `IMetabolismInteraction` narrows it to the menu M opens alone ([interactions-runtime](interactions-runtime.md))
- `Assets/Scripts/SS3D/Interactions/InteractionEntry.cs` — target + interaction + wire identifier; `IsSourceOnly` / `SourceOnly()`
- `Assets/Scripts/SS3D/Interactions/InteractionIdentifier.cs` — stable RPC wire ID
- `Assets/Scripts/SS3D/Interactions/InteractionId.cs` — an interaction's id from its type and variant; `Of<T>()`, `FromWire`; `Name` for logs and tests
- `Assets/Scripts/SS3D/Interactions/InteractionClip.cs` — the gestures an interaction can declare
- `Assets/Scripts/SS3D/Interactions/InteractionPipeline.cs` — discover → filter → sort; `MatchesIntent`; `TryEvaluateOutlineInteractability`; `FilterForOutline`
- `Assets/Scripts/SS3D/Interactions/InteractionEvent.cs` — source/target/`HasPoint`/point/normal; `WithTarget` / `WithSource`; hot-path `SetResolvedHit` / `ClearResolvedHit` (outline reuse)
- `Assets/Scripts/SS3D/Interactions/InteractionTier.cs` — instant / targeted / folder tiers for radial menu
- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteractionTierProvider.cs` — per-interaction tier override
- `Assets/Scripts/SS3D/Interactions/RadialCategorySegment.cs` / `Interfaces/IRadialCategoryProvider.cs` — optional client-side radial category path metadata (`Id`, `DisplayName`, `IconId`, `Order`) and `UsesPreviewIcon` hint; keeps domain systems decoupled from radial UI
- `Assets/Scripts/SS3D/Interactions/Extensions/InteractionExtensions.cs` — `RangeCheck` (uses `HasPoint`; the overload takes a horizontal reach scale, which pickup uses at 0.5; without a point it measures to `NearestReachPoint`, which `Hand.CanInteract` uses too), `GetInteractionTier()`
- `Assets/Scripts/SS3D/Interactions/Interfaces/IInteractionOriginProvider.cs` — `InteractionOrigin`, where swings and aim rays start, and `ReachOrigin`, where every reach is measured from (a hand's shoulder, so the reach doesn't change with the arm; [interactions-runtime](interactions-runtime.md) Hand reach). `RangeCheck` reads `ReachOrigin`
- `Assets/Scripts/SS3D/Interactions/Extensions/HeldItemExtensions.cs` — `TryGetHeldTarget<T>`: the target is in the acting body's active hand and has a `T`. The one check for a verb done to the item you hold (Eat, Drink, the pour amount); don't write another
- `Assets/Scripts/SS3D/Interactions/Extensions/GameObjectProviderExtensions.cs` — `GetGameObjectOrNull`, the destroy-safe read of an `IGameObjectProvider` that `GetGameObject()` / `GetComponent<T>()` on targets and sources use; a destroyed provider reads as null. `InteractionEvent.HasDestroyedParticipant` builds on it
- `Assets/Scripts/SS3D/Interactions/InteractionOptimisticFeedback.cs` — delayed loading bars during server confirm
- `Assets/Scripts/SS3D/Interactions/Interfaces/IIntentRestrictedInteraction.cs` — Help/Harm gate (unrestricted = Help-default; Harm must opt in); `IAnyIntentInteraction.cs` marks the rare verb that has nothing to do with intent and must work while aiming (the two-handed grip toggle); `MatchesIntent` lets it through on client and server
- `Assets/Scripts/SS3D/Interactions/Interfaces/ITargetedInteraction.cs` — armed-mode second-click targeting
- `Assets/Scripts/SS3D/Interactions/Interfaces/IUseInteraction.cs` / `IUseTarget.cs` / `IToolInteraction.cs` — a verb that operates its target (a panel, a door or lid, a lock, a switch) and a component that offers one; work with the held tool or material. The game cursor's pressing finger and wrench, and their jab and twist ([interactions-runtime](interactions-runtime.md) Hover cursors). A delayed tool verb keeps `IInteraction` in its own list too, for `Priority`
- `Assets/Scripts/SS3D/Interactions/Interfaces/IGrabInteraction.cs` / `IPlaceInteraction.cs` — a verb that takes something into a hand or onto a rope (pick up, take out of a container, drag) and one that puts the held item somewhere (drop, store, dispose). The game cursor's grab shake and placing press ([interactions-runtime](interactions-runtime.md) Hover cursors), so a verb opts in by what it is and not by its name
- `Assets/Scripts/SS3D/Interactions/DelayedInteraction.cs` — timed interaction base class (`CancelOnDamage`, `DelayedCancelReason`; `CanContinue` when work under way needs more than the offer did, like a lit welder). A step that needs no hand to start (`IHandsFreeInteraction`) needs none to go on either
- `Assets/Scripts/SS3D/Interactions/Interfaces/IOutlineSourceExtension.cs` / `IHeldItemInteraction.cs` — tool-side outline probe and the held-item marker
- `Assets/Scripts/SS3D/Interactions/InteractionIconLookup.cs` — resolves radial/menu sprites from `InteractionIcons` (`AddressablesAsync` DB; sync Get needs warmup — [data-codegen](data-codegen.md) pitfalls)

## Extension points

- Implement `IInteraction` (or subclass `DelayedInteraction`) on a `NetworkBehaviour` for new interaction types.
- Add `InteractionTargetBehaviour` (or `InteractionTargetNetworkBehaviour`) to world objects that should receive interactions.
- **Gesture:** declare `IInteraction.Clip` (an `InteractionClip`); the default, `None`, plays nothing. A new gesture is a new `InteractionClip` value plus its take in `InteractionAnimation.ChooseClip`, the one place clips map to takes; never branch on the interaction's type or name there.
- **A switch that needs to know who flipped it** (to refuse and tell them why, as the stun baton does without a cell): set `ToggleInteraction.ToggleCallback`. It gets the event, and the device's own `IToggleable.Toggle` isn't called.
- Implement `IInteractionTierProvider` to control radial menu tier (instant vs armed targeted).
- Implement `IRadialCategoryProvider` to group related verbs into nested radial menu categories without adding a dependency on `Systems/Interactions/UI`.
- Use `Requirement` and `IInteractionRangeLimit` / `RangeLimit` for gating.
- Register interaction icons via generated `InteractionIcons` asset refs ([data-codegen](data-codegen.md)); that DB is `AddressablesAsync` (warm-preloaded). Expose named helpers on `InteractionIconLookup` when shared. Do not add another one-shot icon rebuild `MenuItem` — see [TECH_DEBT.md](../TECH_DEBT.md) §1.5.
- Replicated state changes in `Start()` must go through networked components (`NetworkedOpenable.SetOpenState`, `SyncVar` toggles), not local-only animator writes.
- **Tool-side outline:** a held item's `IOutlineSourceExtension` adds the interactions it offers on the hovered target, so the outline lights them (construction tools and stacks). An item with one makes the outline tool-only: other target interactions count as yellow unless they implement the marker `IHeldItemInteraction` (they act with the held item, like `StackPickupInteraction`). See [construction](construction.md).
- **Body source extensions:** an `IBodySourceExtension` on a hand is also asked while the hand holds an item, through the item: `InteractionSource.CreateSourceInteractions` walks up the `Source` chain. The walk stops at 4 holders, enough for an item in a hand or one inside something held, and a guard against a chain that loops. Pee and Poop use it (`HandWasteExtension`), so what's in the hand doesn't matter.
- Source extensions: gate target-bound Adds (structural and/or `CanInteract`); never unconditional Add for every hover. Source-only verbs: `InteractionEntry.SourceOnly` once per Discover. Prefer `context.WithTarget(target)` so `HasPoint` is preserved.

## Pitfalls

- **A subclass's `Id` or `Clip` is ignored unless the interface calls it:** both have default bodies on `IInteraction`. A plain property on a subclass, under a base class that implements the interface without one, never replaces the default. Declare it `virtual` on the base and `override` it (as `DelayedInteraction` does), or list `IInteraction` on the subclass. `InteractionIdUniquenessTests` fails on the plain one.
- **Renaming or moving an interaction type changes its wire id:** `InteractionId` hashes the type's full name (namespace included) and any variant key, so a rename, a namespace move or a changed variant string sends a different value. Old and new builds then can't run that interaction together: the commit needs `Protocol-Bump: yes`.
- **A leftover `GetGenericName()` compiles and does nothing:** a branch from before typed ids that keeps it as a plain public method builds fine, but its name reaches neither the wire nor `ChooseClip`, so the interaction plays no gesture. Delete it and declare `Clip`. `InteractionIdUniquenessTests.NoInteractionDeclaresTheRetiredGenericName` fails on it.
- **Two interactions of one type on one target can't be told apart** unless the type adds a variant key to its `Id` (`ApcCoverInteractions`, `BotControlInteraction`). A plain click resolves the first match, as the name did before.

- **A new source's interactions never start:** `InteractionSource.Interact` only queues, and the base class has no `Update`, so a new subclass must call `UpdateInteractions()` from its own, as `Hand` and `Nuke` do. Items get it from `ItemSubSystem`'s loop ([inventory](inventory.md)). Nothing warns when it's missing.
- **The range check can refuse a held item:** a held item's colliders are off, so when the event point is out of reach `RangeCheck` has no target to fall back on. The client may offer the verb and the server then logs `Server refused inventory interaction … CannotInteract`. An in-hand verb that targets its own item (a `ToggleInteraction`, which range-checks by default) must allow the actor's hands itself, as `HandheldLight.CanSwitch` does.
- **In-hand use needs the Hand as source:** `InteractInHand(target, sourceObject)` silently returns when `sourceObject` has no `IInteractionSource`, and the body root has none (only `Hand` and `Item` are sources). The Use key (E) passed the root, so it never activated a held item, only its firearm reload shortcut (fixed 2026-11-14: `InteractionController.UseHeldItem` passes the selected hand). Use runs the highest-priority viable in-hand interaction with no menu. The `showMenu` path of `InteractInHand` has no caller, and clicking a hand in the HUD only selects it, so an item with several in-hand actions offers only the top one. `SyndicateBombScenarios` drives the beacon through `UseHeldItem`.

- **Find the person from the root source, not the held item:** a held item is the source, and it can carry an `Entity` of its own. A severed head is a `Human`, for its brain's mind, so `Source.GetComponentInParent<Entity>()` from a held head returned the head, which has no `Hands`. `ViewContainerInteraction` then threw, which emptied the whole menu on a locker, Store included. Use `Source.GetActorComponent<T>()` (`InteractionSourceExtension`), which looks up from the hand.

- **Pickable ≠ rangeable** (shared with [selection](selection.md)): shader pick works without colliders, but range checks and drop need a point resolved from colliders. A `Selectable` wall mount without a collider silently gets `HasPoint == false` and falls back to its transform. Ship a `BoxCollider` for selection rays.
- **Source-only vs outline:** Drop is `IsSourceOnly`. Outline LateUpdate must use `TryEvaluateOutlineInteractability` (skips source discovery) or `FilterForOutline` — never treat full Discover as “available on this hover.”
- **Unresolved point:** build events with the two-arg ctor (`HasPoint = false`), not `Point = Vector3.zero`. World-origin hits use the four-arg ctor with `Point = zero` and `HasPoint = true`.
- **Unconditional source `Add` pollutes Discover:** any extension that adds for every target lights yellow outlines / menus on every hover when that source is active. Gate at discover time. Historical example: empty-hand `Craft` → `OpenCraftingMenu` (purged with [crafting](crafting.md) / TECH_DEBT 1.6).
- **A toggle on a multi-target object shows a blank petal:** the radial wheel names and draws every petal against one event target, which on an object with several `IInteractionTarget`s (a machine and its panel controller) may not be the `IToggleable`; `ToggleInteraction.GetName` then returns null and no "Turn on" shows. Set `ToggleInteraction.Device` to the toggled component (`AtmosThermomachineController` does).
- **Destroyed providers aren't C#-null:** through the interface a despawned target or source still compares non-null, its `gameObject` throws, and an `Actor` returns its cached, destroyed GameObject. Read it with `GetGameObjectOrNull()` / `GetGameObject()`, which return null. UI that keeps an event is where this bites ([interactions-runtime](interactions-runtime.md) Pitfalls).
- **A source's verb is offered once per target component:** a worn PDA has three, so CPR and every treatment showed three times on it (playtest, 2026-12-30). `FilterAndSort` lists one interaction object once, for its first viable target. An extension that makes a new object per target still doubles: make it once and reuse it.
- **Outline evaluation reuses the event and may get cached arrays:** `TryEvaluateOutlineInteractability` sets `interactionEvent.Target` in place per candidate (restored on return), and hot targets such as `AirLockOpener` return a cached `IInteraction[]`. `CreateTargetInteractions` / `CanInteract` must not keep the event, and callers must not mutate the returned array.

## Tests

- EditMode: `InteractionPipelineTests`, `InteractionRangeCheckTests` (`Assets/Scripts/Tests/EditMode/`); dispatch matching lives in runtime's `InteractionDispatchTests`.

## Depends on / Used by

- **Used by:** [interactions-runtime](interactions-runtime.md), [inventory](inventory.md), [furniture](furniture.md), [tile](tile.md), and most gameplay systems
- **Depends on:** [core-subsystems](core-subsystems.md) (network actors)

## Related docs

- Effort: [2026-07_interaction-discover-contract](../../archive/architecture/2026-07_interaction-discover-contract.md)
- Effort: [2026-07_interaction-system-hardening](../../archive/architecture/2026-07_interaction-system-hardening.md)
- Plan: [interaction_system_improvements_9e14ae22.plan.md](../../archive/plans/interaction_system_improvements_9e14ae22.plan.md)
- Plan: [radial_menu_implementation_5a83bdf9.plan.md](../../archive/plans/radial_menu_implementation_5a83bdf9.plan.md)
- Design (read-only): [Documents/design/main-hud.md](../../design/main-hud.md) §7 intent
