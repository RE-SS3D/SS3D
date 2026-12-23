---
name: Liquid transfer foundation
overview: Make moving liquid between containers work properly on the matter model, so the Bartender and Chemistry slices build on it. Pour into and fill from at a set amount per vessel, open and sealed containers, drinking, beakers and glasses, and a dispenser that fills the container placed in it. Three PRs: transfer core with the vessels; dropper, syringe, shattering glass and a liquid shader; then the dispenser.
todos:
  - id: batch-put
    content: "blind — PR1. SubstanceContainer: a server `BatchPut()` scope (try/finally) inside MoveShare. While it's open, LedgerPut adds the share and heat but defers ResolveReactionsAfterPour, OnContentsChanged and the SyncList push; disposing it runs each once. Scoop wraps its put the same way. EditMode: A→B and B→A give the same products and joules; pouring a two-reagent premix into an empty vessel raises no hazard."
    status: completed
  - id: phase-aware-pour
    content: "blind — PR1. MoveShare and every pour path move only reagents whose FreezingPointKelvin is below the source's temperature; frozen ones stay. EditMode: frozen water + loose ethanol-like reagent pours only the loose one; an all-frozen source offers no pour, fill, pour-out or drink."
    status: completed
  - id: container-flags
    content: "blind — PR1. SubstanceContainer authored `_refillable`, `_drainable`, `_startsOpen`, `_drinkFirst`, `_drinkGulpMl`, `int[] _transferStepsMl`, `_defaultStepIndex`. Runtime `SyncVar<bool> _isOpen` (was serialized only) and `SyncVar<byte> _stepIndex` (clamped on read). In needs refillable+open, out needs drainable+open. PoursByHand only means 'offers hand verbs' (the mop). Protocol-Bump: yes. Owner questions (e) and (f) touch this."
    status: completed
  - id: pour-verbs
    content: "blind — PR1. Delete PourSubstanceInteraction (only the .cs and HoverClickProbeTests reference it). Rename TransferSubstanceInteraction → PourIntoInteraction ('Pour into', plain-click default). Add FillFromInteraction ('Fill from', radial and item row only, target drainable+open). Both move min(step, loose source volume, target room) from the source's step, server-side. Not offered when the source is empty, the target is full or sealed, or everything is frozen. Server fallback lines, self-only through the action-message popup: 'You pour N mL into the X.', 'You fill the X with N mL from the Y.', 'The X is full.', 'The X is empty.', 'The X is sealed.', 'It's frozen solid.' Observers RPC plays Scoop's slosh clip at the target."
    status: completed
  - id: amount-and-open-verbs
    content: "blind — PR1. Pour amount controls (owner, 2026-12-16: think about game design and accessibility). (1) Always visible: the hand slot shows the held vessel's amount ('10 mL') through the stack-count label (HandsGearStrip.SetHandStackCount generalised to a short slot label), and the verbs name it ('Pour 10 mL into', 'Fill 10 mL from'). (2) Direct pick: the held vessel's item row (and radial) has an 'Amount' category (IRadialCategoryProvider) listing every step, the current one marked; one pick sets it. Check that the item row opens categories as the wheel does; if not, make it. (3) E: next step, wrapping, on vessels whose `_drinkFirst` is off (/tg/ attack_self); drink vessels keep Drink on E. (4) Two rebindable actions, 'Pour amount up' and 'Pour amount down', in the keybind settings, unbound by default (scroll is camera zoom). (5) Every change says 'Pouring N mL'; nothing needs a hold, a timing or a scroll, and nothing is shown by colour alone. In-hand 'Open' on a sealed container (one-way). The opened canned-air can vents through the existing BoilOff, with no new code; an EditMode test checks it. EditMode: the step model (pick, next, previous, wrap, clamp) and the label text."
    status: completed
  - id: drink
    content: "blind — PR1. `SubstanceContainer.TransferToSite(MatterSite, ml, room)` (the same phase-aware shares, TransferNow with the container's kelvin, inside BatchPut) and `BodyReagents.ServerIngestFrom(vessel, ml)` capped by the stomach's room. DrinkInteraction: held, open, self only. A full stomach gets 'You can't drink any more.' No burn from hot drinks, no feeding others (owner question g). EditMode DrinkLedgerTests: moles and joules conserved, census clean, a full stomach takes 0."
    status: completed
  - id: open-gates-elsewhere
    content: "blind — PR1. OpenVessel (sink fill and empty, waste aim), PourOut and Scoop also require IsOpen. FillAtSink fills by the vessel's step instead of to the brim (owner question i); EmptyIntoSink unchanged. FireExtinguisher.ServerRefill gains what tank.Remove actually returned."
    status: completed
  - id: examine-visuals
    content: "blind — PR1. SubstanceContainerExaminable gives the amount as a fraction of capacity (empty, a splash, about a quarter, half, three-quarters, nearly full, full) and adds 'Pours N mL at a time'; still no names (chemistry §7). LiquidSurface refreshes colour on any contents change, not only when the volume changes. EditMode for the band rules."
    status: completed
  - id: despawn-census
    content: "blind — PR1. EditMode census test first: a container despawned with contents (OnStopServer → UnregisterContainer) leaves the ledger balanced. If it's short, book the leftovers to an account in the unregister path. Low-confidence (j)."
    status: completed
  - id: retrofit-recipe
    content: "blind — PR1. SubstancesContentPrefabSetup (tier-B recipe, no YAML): Mug (open, refillable, drainable, drink-first, 10/25/50/100, default 100, LiquidSurface); Bucket (250/500/1000/5000, default 5000, not drinkable); soda cans (sealed, single step 25, drink-first); Fuel and water tanks (drainable only, open). Re-run in the rig visit; JanitorPrefabTests stays green."
    status: completed
  - id: core-tests-docs
    content: "blind — PR1. EditMode CanInteract gating per state (empty, full, sealed, frozen, out of range, other hand as target) and the transfer math (caps, steps, the clamp after a list shrinks). Update the substances, liquids and cleaning maps (Tests: networked pour now covered)."
    status: completed
  - id: core-rig
    content: "rig — PR1. Run the retrofit recipe. PlayMode scenario `LiquidTransferScenarios`: Mug at the sink, Pour into the Bucket, Fill from the water tank, soda can Open + Drink, health scan lists space_cola. No MPPM (owner, 2026-12-18): the open state and the pour amount are plain SyncVars, and `mppm:container` already covers the contents; the PR says the remote client wasn't checked. Visual: the hand slot shows the amount; the item row's Amount list picks it."
    status: completed
  - id: vessels
    content: "rig — PR1 (was PR2, merged in by the owner 2026-12-18). Import Beakers.blend, DrinkingGlass.blend and CocktailShaker.blend from SS3D-Art through the prefab recipe: beaker 50 mL (5/10/15/20/25/30/50, default 10), large beaker 100 mL (same + 100), drinking glass 250 mL and shaker 500 mL (10/25/50/100/250, drink-first), all open, LiquidSurface. Item size and weight table rows; place a few on classic-ministation's bar and chemistry tables. EditMode prefab test per vessel (flags, steps, capacity). Owner question a."
    status: completed
  - id: vessel-fixes
    content: "rig — PR1. Owner's visual pass, 2026-12-18: vessels at real heights against the 15 cm mug (beaker 9 cm, large beaker and glass 13 cm, shaker 20 cm), their own VesselGlass so they read on a glass table, and E steps the amount on every vessel with more than one (owner b, revised; /tg/ attack_self). `_drinkFirst` is gone; Drink is a menu verb, and the use key's only on an opened can."
    status: completed
  - id: dropper
    content: "blind + rig — PR2. Dropper from SS3D-Art Dropper.blend: a 5 mL vessel, 1/2/3/4/5 (/tg/ dropper.dm). A plain click fills it when it's empty and squirts when it isn't, through Fill from and Pour into. Not drinkable. EditMode prefab test. Built 2026-12-19: the graduated DropperV2 of the blend's three, stood up at export, 15 cm (a 10 cm dropper at 1.5); Pinch hold; no Spillable or floor pour; Draw up is Fill from's move as a plain click on an empty dropper (DrawUpInteraction), and Fill from skips droppers. One lies on classic-ministation's chemistry table. Owner hand-checked 2026-12-19."
    status: completed
  - id: syringe
    content: "blind + rig — PR2. Syringe from SS3D-Art Syringe.blend: 15 mL, 5/10/15 (/tg/ syringes.dm). Inject (default) into a container or a person's blood (TransferToSite on BodyReagents.BloodSite), 3 s DelayedInteraction on someone else, instant on yourself; Draw (secondary) from a container only. Drawing blood waits for a blood reagent. EditMode: moles conserved into the blood site; scenario: inject yourself, scan. Built 2026-12-19: Syringe.blend stood up at export, 21 cm (14 cm at 1.5), Pinch; InjectInteraction made per offer (0 s self, 3 s other, warning line to the target); an empty one draws up by plain click (decision 50). Blood draw deferred: it needs a site-to-container pull (CoreReagents.Blood exists now). The scenario draws from a beaker (a sink fills only vessels that pour out) and checks the blood mix rather than scanning. Owner hand-checked 2026-12-19."
    status: completed
  - id: shatter
    content: "blind + rig — PR2. The drinking glass shatters on a hard impact (beakers only spill: owner, 2026-12-19, lab glass, and a broken beaker would wreck the chemist's job; vessels pour out, only the bucket throws out), thrown, knocked off or dropped (owner, 2026-12-18; stricter than /tg/'s thrown drinking glasses), placing never: despawn, spawn a GlassShard, spill the contents through Spillable's floor path, a glass break sound. Impact speed threshold in a pure rule with EditMode tests."
    status: completed
  - id: liquid-shader
    content: "blind + rig — PR2. Issue RE-SS3D/SS3D#1337: the art's liquid mesh in each vessel, cut at a world-horizontal plane at the fill height, the plane springing and wobbling from the vessel's motion; the back faces drawn as the surface. Replaces the flat LiquidSurface disc where a vessel has a liquid mesh; the bucket keeps its disc. Seteron's old branch for reference. Rescoped 2026-12-19 (decision 51): no shader; LiquidSurface's disc stays level with the world (up to 35° off the vessel's axis) and sloshes, a spring on the vessel's acceleration over gravity plus a kick from its swing. Every vessel with a surface gets it, the bucket too. Owner checked 2026-12-19."
    status: completed
  - id: dispenser-core
    content: "blind — PR3. Systems/Substances/ReagentDispenser: authored tap ids (resolved at a [ReagentIdBoundary]), dispense kelvin or 'cell air', an AttachedContainer vessel slot with IItemPresenter as PowerCellCharger's. 'Put in' (held open refillable vessel), 'Take out', ServerDispense(tap) books from MatterAccount.Supply min(amount, room) at the dispense temperature. Its amount is dispenser state, from the vessel's step list, clamped on insert. MachinePowerConsumer load; unpowered refuses. Broken: the vessel drops to the floor; despawn takes it along. EditMode: booking to Supply balances, partial fill, clamp, no power. Built 2026-12-19 as PR 3a in Systems/Chemistry (a Substances machine would make a folder cycle, decision 58): the amount is the vessel's own step, not dispenser state (decision 56); no ID gate (53); an energy store, /tg/'s cell (54); a loaded dispenser swaps (55). No BreakableDevice on these prefabs: destroyed, the furniture path drops the vessel. Only Put in and Take out are hand verbs; tapping and the amount are the panel's (owner, 2026-12-19: no radial stand-in)."
    status: completed
  - id: dispenser-panel
    content: "blind — PR3. Machine-interface panel on the diegetic shell, as vending: DispenserInterfaceSnapshot/Mapper/Serializer/ViewModel/Controller, MachineInterfaceIds `substances.reagent-dispenser`, catalog rebuild. Tap list, amount row, the vessel's fill and eject; 'No power'. Chem dispenser wrapped in AccessGatedMachineInterfaceBehaviour (Medical, owner question c); booze/soda ungated. EditMode snapshot round-trip and view-model rules. Now PR 3b (decision 52): the bible page was redrawn 2026-12-19 and its calls settled (57); no access gate; a charge bar. Built 2026-12-19: `ReagentDispenserInterfaceController` + snapshot/serializer/mapper/view model/binder, `ReagentDispenserInterface.uxml`/`.uss`, both prefabs via `DispenserPrefabSetup`; a press lights its tap 1.5 s; an empty-handed click opens the panel (Take out drops to priority 59). Tests `ReagentDispenserPanelTests` and the panel cases in `ReagentDispenserTests`."
    status: completed
  - id: dispenser-rig
    content: "rig — PR3. Prefab recipe: ReagentDispenser + panel on ChemicalDispenser (water, precursor_a, precursor_b, heat_precursor; cell air) and TableBoozeDispenser (water, space_cola; 274.5 K) (owner question h). Scenario: dispense into a glass, pour into the shaker with a second glass, the placeholder recipe fires in a beaker, drink, scan. Visual check of the panel against the UI bible's machine shell. Done 2026-12-19: prefab recipe run; `ReagentDispenserScenarios` 2/2 (the chem beaker fills from the panel and reacts, Take out; the drinks glass fills chilled and is drunk). The shaker pour and the health scan are not repeated here; `LiquidTransferScenarios` covers pouring, and drinking reaches the stomach. Panel and tray slot owner-checked in game."
    status: completed
  - id: plan-docs
    content: "blind — each PR: update-system-docs (substances, liquids, cleaning, machine-interface maps), catalog rows CHM1/BAR2/BAR3 status, archive this plan when PR3 merges."
    status: completed
---

# Liquid transfer foundation

## Implements

- Catalog rows (`expected-content-station.md`): **CHM1** (dispense into a beaker), **BAR2** (dispense into a glass), **BAR3**'s mechanics (pour drinks together; the drink recipes are the Bartender slice's content), and **BAR4**'s verb (drink; the drunk effect is the Bartender slice). All sit in MVP3, which has no slice file yet; this plan doesn't move any gate.
- Design: [chemistry.md](../../design/chemistry.md) §2 (frozen doesn't pour), §3 (containers and transfer, revised below), §7 (unknowns stay unnamed), §9 (ingestion), §10 (dispenser), §11 (examine). [main-hud.md](../../design/main-hud.md) §8 (E and the item row). [inventory-storage.md](../../design/inventory-storage.md) §6.
- Builds on [matter model](../../architecture/2026-12_matter-model.md) phases 2, 3 and 6: the ledger, container heat, `BodyReagents`, the recipe table.
- Deviations: none from a design doc. Two from /tg/, both adaptations: the dispenser draws APC power, not a cell (chemistry §10), and the sink keeps the bucket's full fill through the bucket's default step, since SS3D's bucket is 5 L, not /tg/'s 70u.

## Starting state

- `SubstanceContainer` (`Systems/Substances/SubstanceContainer.cs`): mL SyncList, ledger-booked, server-only mutators, heat in joules, instant recipes on pour. It's on Mug, Bucket, eight soda cans, the fuel and water tanks, and the mop.
- Container to container: `TransferSubstanceInteraction` and `PourSubstanceInteraction` are the same verb twice, moving a fixed 25 mL (`SubstanceConstants.DefaultTransferVolumeMl`). Neither checks the lid (`_isOpen` gates only boil-off) or gives any feedback. `MoveShare` books one reagent at a time, so the target judges its recipe on a half-poured mix.
- No beaker, glass or shaker prefab; art is in SS3D-Art. `ChemicalDispenser` and `TableBoozeDispenser` are decorative.
- `BodyReagents.ServerIngest` exists but only the `dose` command calls it; the health scanner lists metabolising reagents.
- Examine gives an absolute volume band, so a 5 L bucket with 100 mL reads "large"; `LiquidSurface` (bucket only) keeps a stale colour after a reaction.
- No automated test runs a pour interaction.

## Owner questions

The owner agreed to every recommendation on 2026-12-16, and asked that the pour-amount controls be designed for play and accessibility with what the HUD already has (see `amount-and-open-verbs` and chemistry §11).

| | Question | Recommendation | Todos |
|---|---|---|---|
| a | Drink vessel sizes: /tg/'s 50u glass next to SS3D's 330 mL can and 100 mL mug? | Real sizes: glass 250 mL, shaker 500 mL; beakers keep /tg/'s 50 and 100 | `vessels` |
| b | What E does on a held vessel | By vessel kind (revised 2026-12-18 to: E steps the amount on every vessel, decision 38); a sealed can opens. No confirm for unknown contents | `amount-and-open-verbs`, `container-flags` |
| c | Who may use the chem dispenser | Medical access (the /tg/ chemistry room is medical); booze and soda ungated, as /tg/ | `dispenser-panel` |
| d | Dispenser in this plan or its own slice | Here, as PR3: both Chemistry and the Bartender need it | `dispenser-core`, `dispenser-panel`, `dispenser-rig` |
| e | Step lists and defaults | Beaker 5–50 default 10; glass and shaker 10/25/50/100/250; mug 10–100 default full; bucket 250/500/1000/5000 default full; can one 25 step | `container-flags`, `retrofit-recipe`, `vessels` |
| f | Step and opened state aren't saved | Accept: containers aren't saved at all today; a loaded map's can is sealed and full | `container-flags` |
| g | Hot drinks and feeding others | No burn, as /tg/'s cups; feeding someone else waits for its own pass | `drink` |
| h | Dispenser starter taps | Booze/soda: water and space_cola; chem: water and the placeholder precursors. The real lists are the next slices' content | `dispenser-rig` |
| i | Sink fill | By the vessel's step, as /tg/'s sink; the bucket and mug default to full, so the janitor loop doesn't change | `open-gates-elsewhere` |
| j | Low-confidence: does a despawned container book its leftovers? | Test first, fix the unregister path if the census is short | `despawn-census` |

## Design changes

All in [chemistry.md](../../design/chemistry.md), on this branch:

- §3: drop "drag one container onto another"; dragging moves an item (`inventory-storage.md` §6). Hold and use is /tg/'s `_cup.dm` `interact_with_atom`.
- §3, new rules: pour into and fill from (/tg/ `_cup.dm` primary and secondary); a set amount per vessel, stepped by the player (/tg/ `reagent_containers.dm` `amount_per_transfer_from_this`, `possible_transfer_amounts`; `sink.dm`); open and sealed containers (/tg/ `__DEFINES/reagents.dm` flags, `soda.dm` `open_soda`); drinking from a held open container (/tg/ `_cup.dm` `try_drink`).
- §11: a held container shows its pour amount on its slot and in the verb; the amount is picked from a list, stepped by the use key, and never set by holding, timing or scrolling (owner request, 2026-12-16; /tg/ `attack_self`).
- §10: the dispenser fills the one container placed in it, offers that container's amounts, and has a drinks variant that serves cold (/tg/ `chem_dispenser.dm`, `/drinks`).

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Ship beaker, large beaker, glass, shaker; no bottles, shot or wine glasses, syringes, droppers | taste | — |
| 2 | Beaker 50, large 100 (1u = 1 mL); glass 250, shaker 500 (owner a) | tg / taste | `cups/_cup.dm` |
| 3 | Drink verb in: self only, held, gulp into the stomach; drunk effect out | tg / taste | `cups/_cup.dm` `try_drink`, `gulp_size` |
| 4 | Dispenser in as PR3 (owner d) | taste | — |
| 5 | One pour gesture: hold and use; drag never pours | SS3D + tg | chemistry §3, inventory-storage §6, crafting.md; `_cup.dm` `interact_with_atom` |
| 6 | Delete the duplicate Combine pour; "Pour out" keeps meaning onto the floor | SS3D | substances map |
| 7 | Pour into (default) and Fill from (secondary, drainable target) | tg | `_cup.dm` `interact_with_atom`, `_secondary`; `reagent_containers.dm` `try_refill`, `try_drain` |
| 8 | Targets: a reachable world object, the item under the pointer, the other hand via the item row; not another player's hands | tg + SS3D | interactions-runtime map, "The inventory row" |
| 9 | Per-vessel step lists, stepped on the held vessel, server state | tg | `reagent_containers.dm:125-137` |
| 10 | The client sends no amount | tg | same |
| 11 | Every hand pour is instant | tg | `try_refill` has no `do_after` |
| 12 | Refillable / Drainable / IsOpen; tanks drainable only; cans sealed with a one-way Open | tg | `__DEFINES/reagents.dm`; `reagent_dispenser.dm:39`; `cups/soda.dm` `open_soda` |
| 13 | A pour moves min(step, source, room) and says so, self only; slosh sound for all nearby | tg | `try_refill` `to_chat`, `liquid_pour` |
| 14 | Frozen reagents stay; an all-frozen source offers nothing | SS3D | chemistry §2 |
| 15 | Opening canned air vents it through the existing boil-off | SS3D | matter model Decision 71; `SubstanceContainer.BoilOff` |
| 16 | Resolve reactions once per transfer (BatchPut) | SS3D | chemistry §3–§4 "the resulting mixture" |
| 17 | Hazards where the vessel is, through the existing paths | SS3D | chemistry §6; matter model phase 2 |
| 18 | E order by vessel kind, no confirm (owner b) | taste | main-hud §8 |
| 18a | The amount shows on the hand slot and in the verb name; picked directly from the item row; E and two unbound rebindable keys step it; never by hold, timing, scroll or colour alone | taste (owner asked, 2026-12-16) | main-hud §8; inventory-storage §5 (stack counts); /tg/ `reagent_containers.dm` `attack_self` |
| 19 | Drink through a container → stomach ledger move, heat travelling with it | SS3D | matter model, "The exchange ledger" |
| 20 | Full stomach takes nothing; unknown contents still drinkable | SS3D | `BodyReagents.ServerIngest`; chemistry §7 |
| 21 | No burn from hot drinks; no feeding others (owner g) | tg / taste | `try_drink` |
| 22 | Examine by fraction of capacity plus the step; no names | SS3D | chemistry §7, §11 |
| 23 | LiquidSurface on every open vessel, colour refreshed on any change | SS3D | substances map |
| 24 | No pour stream particle | taste | — |
| 25 | Step and opened state not saved (owner f) | SS3D / taste | containers have no save record |
| 26 | Sink fills by step; bucket and mug default full (owner i) | tg + adaptation | `sink.dm:159`; `_cup.dm:629-631` |
| 27 | Dispenser: one vessel slot, put in by hand, eject on the panel or by verb | tg | `chem_dispenser.dm` `replace_beaker` |
| 28 | Dispenser panel on the machine-interface diegetic shell | SS3D | chemistry §10; machine-interface map (vending) |
| 29 | Dispensed matter booked from the Supply account | SS3D | matter model ledger accounts |
| 30 | Amount row from the vessel's steps, held by the dispenser | tg | `chem_dispenser.dm:255`, `:287` |
| 31 | Drinks at 274.5 K; chem at the room's temperature | tg + adaptation | `chem_dispenser.dm:582`; chemistry §5 |
| 32 | APC power, no internal cell | adaptation | chemistry §10; area §5 |
| 33 | Chem dispenser Medical, booze/soda ungated, UI-time gate (owner c) | taste | `AccessGatedMachineInterfaceBehaviour`; `chem_dispenser.dm` has no `req_access` |
| 34 | Vessel in the slot is stowed; broken drops it, despawn takes it | tg + SS3D | `Item.IsStowed`; `PowerCellCharger.OnStopServer` |
| 35 | Starter taps (owner h) | taste | — |
| 36 | Despawned container's leftovers on the books (j) | low-confidence | test in `despawn-census` |
| 37 | Three PRs: core with the vessels (owner merged the vessels into PR1, 2026-12-18), then dropper, syringe, shattering and the liquid shader, then the dispenser | taste | — |
| 38 | E steps the amount on every vessel; Drink is a menu verb (owner, 2026-12-18, revising b) | tg | `reagent_containers.dm` `attack_self`; `_cup.dm` `try_drink` on a click on yourself |
| 39 | Glass vessels shatter on any hard impact, never when placed (owner, 2026-12-18) | taste (stricter than tg) | `cups/drinks.dm` `smash` on throw only |
| 40 | Dropper and syringe in PR2; syringe draws from containers only | tg + adaptation | `dropper.dm`, `syringes.dm`; no blood reagent yet |
| 41 | Liquid fill cut at a world-level plane with wobble (RE-SS3D/SS3D#1337) | SS3D | owner request; Seteron's branch |
| 42 | Only the drinking glass breaks; beakers and the shaker only spill | owner | 2026-12-19 hand test: lab glass is hardened, and breaking beakers would wreck the chemist's job (amends 39) |
| 43 | Held vessels pour out, only the bucket throws out | owner | 2026-12-19 hand test: Throw out beside Pour out on a floor was two verbs for one thing |
| 44 | Cocktail shaker 32 cm tall | owner | 2026-12-19 hand tests: 20 cm, then 26 cm, read as small for 500 mL |
| 45 | A break leaves a shard one time in three | tg | owner 2026-12-19; `glassbottle.dm` `mimic_broken` `prob(33)` |
| 46 | Pour out and Scoop up move the vessel's pour amount | SS3D | owner 2026-12-19: a shaker filled by 250 mL and emptied all at once; a bucket's amount is all of it |
| 47 | The shaker hides its liquid; the mug's static full-cup mesh is removed so its surface shows | owner | 2026-12-19 hand test |
| 48 | Held vessels hold the real amount, models at 1.5x real height: mug 300 mL (25/50/100/300, default full), large beaker 11 cm, glass 15 cm, soda cans 17 cm; bucket and tanks excepted | owner | 2026-12-19; amends a and e; guarded by `VesselScaleTests` |
| 49 | Large beaker is a real 250 mL beaker at 14 cm (5–250 mL, default 10), not /tg/'s 2:1 | owner | 2026-12-19: at 100 mL it was too close to the 50 mL beaker to tell apart; amends a and 48 |
| 50 | An empty syringe draws up with a plain click, as the dropper; Draw in its menu tops it up | agent | 2026-12-19: /tg/ draws on right click, which SS3D doesn't have; a menu-only draw on an empty syringe left its plain click doing nothing. Owner may revert to menu-only |
| 51 | The liquid wobble is the existing surface disc kept level and sloshing, not a cut-mesh shader | owner | 2026-12-19: "add some kind of interesting wobble to make it clear that there's a liquid in there"; no need to port Seteron's look (amends 41) |
| 52 | PR3 splits: 3a the dispenser with radial verbs and the prefabs; 3b the panel, after the UI bible page is approved | owner | 2026-12-19: "I first would like to see something in the UI Bible for this before building it" |
| 53 | No ID gate on the chem dispenser: the chemistry door gates it, as /tg/ | owner | 2026-12-19, agreed with the agent's recommendation; reverses owner c |
| 54 | The dispenser has an energy store, /tg/'s cell: 100 J a mL, 100 kJ, refilled at 300 W while its area powers it; a press it can't pay for in full pours nothing | owner | 2026-12-19, agreed; the panel shows a charge bar (amends the bible's "No power only") |
| 55 | Putting a vessel in a loaded dispenser swaps them: the old one goes to the hand (/tg/ `replace_beaker`) | owner | 2026-12-19, agreed |
| 56 | The amount is the vessel's own pour step, not dispenser state: the dispenser's Amount list and E on the vessel set the same thing | agent | 2026-12-19: one setting instead of two; /tg/'s dispenser keeps its own, limited to the beaker's list (amends `dispenser-core`) |
| 57 | Taps pour at once on a press; no removing at the machine; recorded recipes deferred with a greyed spot; temperature shown in °C | owner | 2026-12-19, agreed to the bible's five calls (question 5 superseded by 54) |
| 58 | The dispenser lives in `Systems/Chemistry`, not `Substances`: Inventory depends on Substances, so a dispenser there would make a folder cycle | agent | 2026-12-19, `SystemsFolderCycleTests` |
| 59 | PR3 ships as one branch and one PR, the machine and its panel together (amends 52: the split was for ordering the bible review, not for review size) | owner | 2026-12-19: "I think 3a and 3b should be one branch" |

## Phases

**PR1, transfer core and vessels.**
- Blind: `batch-put`, `phase-aware-pour`, `container-flags`, `pour-verbs`, `amount-and-open-verbs`, `drink`, `open-gates-elsewhere`, `examine-visuals`, `despawn-census`, `retrofit-recipe` (the code), `core-tests-docs`.
- Rig: `core-rig`, `vessels`. Testers fill beakers at a sink or from the water tank. One visual check covers the slot label, the Amount list and the new vessels.

**PR2, dropper, syringe, shattering and the liquid shader.** `dropper`, `syringe`, `shatter`, `liquid-shader`.

**PR3, dispenser.**
- Blind: `dispenser-core`, `dispenser-panel`.
- Rig: `dispenser-rig`.

`plan-docs` runs in each.

PR1 unblocks the content work for drinks and chemicals; PR3 closes CHM1 and BAR2.

## Done when

| Check | Lane | Tier | Todo |
|---|---|---|---|
| Pour order doesn't change products or heat; a premix raises no hazard | blind | EditMode | `batch-put` |
| Frozen reagents stay put | blind | EditMode | `phase-aware-pour` |
| Each verb is offered only in its states (empty, full, sealed, frozen, range, other hand) | blind | EditMode | `pour-verbs`, `core-tests-docs` |
| Steps can be picked, stepped up and down, and clamped, and they cap a pour; the slot label and verb names show the amount | blind | EditMode | `container-flags`, `amount-and-open-verbs`, `core-tests-docs` |
| The amount shows on the hand slot and can be picked from the item row | rig | visual | `core-rig` |
| A drink conserves moles and joules; a full stomach takes nothing | blind | EditMode | `drink` |
| Opening canned air vents it; a soda can doesn't change | blind | EditMode | `amount-and-open-verbs` |
| A despawned container leaves the census balanced | blind | EditMode | `despawn-census` |
| Examine reads relative to capacity | blind | EditMode | `examine-visuals` |
| Mug, bucket, sink, tank and can work on a host, and a drink shows on the scan | rig | PlayMode scenario | `core-rig`, `retrofit-recipe` |
| Each vessel prefab has its flags, steps and capacity | rig | EditMode prefab test | `vessels` |
| Dispensing books from Supply, fills partially, refuses unpowered | blind | EditMode | `dispenser-core` |
| The panel's snapshot round-trips; access gate on the chem dispenser | blind | EditMode | `dispenser-panel` |
| Dispense → pour → react → drink → scan on a host | rig | PlayMode scenario | `dispenser-rig` |
| The panel looks right on the machine shell | rig | visual | `dispenser-rig` |

## Risks

- **Batching hides a caller.** Any path that puts several reagents into a container outside `MoveShare` still resolves mid-pour. `MatterAudit` won't show it; the A→B / B→A test only covers `MoveShare`. Early sign: a grep for `TransferNow` into a container site outside the container.
- **Lid gate breaks a hidden user.** Something may pour from a sealed can or tank today (the extinguisher refill, waste aim, a scenario). Early sign: `scenarios:Environment` and the janitor and extinguisher scenarios after `container-flags`.
- **E muscle memory.** Drink-first on glasses may surprise players who expect E to step the amount. Shows at the first playtest; it's one bool per prefab.
- **Protocol bump** in PR1 and PR3 refuses old clients; the server update must ride the same release.
- **Dispenser panel scope.** The machine-interface pattern is six files per panel. If PR3 grows, ship the dispenser logic with its verbs and the panel as a follow-up.

## PR1 notes

- **Item row categories.** The menu over the hand slot laid every verb out flat. It now opens categories as the wheel does, with a Back cell in the hub's place (`HeldItemMenuView`, `HeldItemMenuRules.NodeAt`), so the Amount list works in both.
- **Drink heat (19).** What is drunk arrives at body temperature, and the difference is booked to Metabolism. The stomach site holds no heat of its own.
- **Despawn census (36).** It holds without a fix: a container leaving the ledger declares what it held (`MatterAudit.Joined`), so nothing needs booking. `LiquidTransferTests` pins it.
- **Fuel tank opened.** It was sealed against boil-off (Decision 71); Fill from needs it open. Welding fuel boils at 520 K, so nothing should go at room temperature. Check in the rig.
- **Canned air** is sealed and has no gulp: opening it vents it, and nothing drinks it.
- **`Init` sets the authored state.** A container set up in code, not spawned from a prefab, also gets its authored open state and pour step.
- **Tank verbs on the server.** A tank's vessel is on its `Body` child, but the server looks for a click's interaction on the root NetworkObject. The root `LeakableLiquidContainer` now offers the vessel's verbs too, and the forwarder only the tap. Without it Fill from a tank was refused (`NoSuchInteraction`).
- **Vessels (2026-12-18).** `VesselPrefabSetup` (Inventory editor, beside the janitor's) copies the mug and swaps in the SS3D-Art mesh, with the glass slot in `PaletteGlass`; `SubstancesContentPrefabSetup` sets capacity, amounts and the surface as for the mug. Lids and the art's liquid meshes are left out; the shaker's top and cap are joined to it. The glass and shaker default to 50 mL, a fifth of a glass as /tg/'s 10 of 50. Scaled to real heights in `vessel-fixes`. Three beakers on the glass tables by the chem dispenser, three glasses and the shaker on the bar's wood counter. `VesselPrefabTests` checks each prefab.
- **Visual pass (2026-12-18).** The owner found the flow good; fixed here: the vessels' scale and visibility on glass tables, and E (decision 38). New for PR2: dropper, syringe, shattering, liquid shader (39–41).
- **Rig so far (2026-12-16).** Recipe run (mug, cans, bucket, fuel tank; the water tank inherits the fuel tank's flags). `LiquidTransferScenarios` 2/2 with the extinguisher and tank scenarios. Action and examine keys seeded. MPPM steps written for `mppm:container` were dropped unrun (2026-12-18, see `core-rig`). Visual check of the slot label and the Amount list still to do.

## Implementation notes

PR2 (`feature/liquid-transfer-2`, 2026-12-19) departs from the plan here:

- **No liquid shader.** The owner asked for a wobble that shows there's liquid in a vessel, not Seteron's look. So `LiquidSurface`'s disc stays level and sloshes, on every vessel with a surface, the bucket included (decision 51).
- **The syringe doesn't draw blood.** `CoreReagents.Blood` exists now, but pulling from a body site into a container needs ledger code that doesn't exist yet. Clothing and zones don't gate an injection yet either (chemistry.md §9).
- **An empty syringe draws up on a plain click,** as the dropper does (decision 50).
- **Neither the dropper nor the syringe fills at a sink.** A sink fills only vessels that pour out, and /tg/'s syringe isn't sink-refillable either.
- **The sink's fill was silent.** It now narrates `action.fill_at_sink`.

PR 3a (`feature/liquid-transfer-3`, 2026-12-19) departs from the plan here:

- **Built in two steps, shipped as one.** The owner wanted the panel in the UI bible first, so the machine and prefabs came first and the approved panel second (decision 52); both ship on `feature/liquid-transfer-3` as one PR (decision 59). No radial Dispense or Amount list stands in for it (owner, 2026-12-19).
- **Closer to /tg/ than planned.** No ID gate, an energy store that a run of presses drains, and swapping on insert (53–55).
- **The amount is the vessel's.** The plan made it dispenser state; it is the vessel's own pour step, which the dispenser's Amount list and E both set (56).
- **The chem model's own beaker mesh** sits where the slot is, and a vessel in it overlaps it; left for the owner's visual check.
- **`dispenser-rig` is half done:** both prefabs are wired and tested; the scenario and the visual check of the slot positions wait for PR prep.

