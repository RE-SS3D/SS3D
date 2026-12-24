> Code paths: Assets/Scripts/SS3D/Systems/Chemistry/
> Entry points: ReagentDispenser, DispenserVerbs, DispenserRules, DispenserPrefabSetup
> Status: partial
> Verified: 68c1f9a6f — 2026-12-19

# Chemistry machines

## Overview

The machines that make and move reagents ([chemistry.md](../../design/chemistry.md) §10). So far, the reagent dispenser: /tg/'s `chem_dispenser` and its drinks subtype as one component with other taps. The substances themselves, containers, the ledger and reactions are [substances](substances.md); this folder only uses them.

**Dispenser.** A `ReagentDispenser` holds one open vessel in an `AttachedContainer` slot (Small items: a beaker, a glass, a mug; not a bucket). A tap pours the vessel's own pour amount, capped by its room, from `MatterAccount.Supply` through `SubstanceContainer.Add`, at the dispenser's temperature (0 means the air's). Each mL costs 100 J from its own store (100 kJ). The store refills at 300 W on `ElectricitySubSystem.OnTick` while its `MachinePowerConsumer` is powered: the in-use load while short of full, the idle load once full. A press the store can't pay for in full pours nothing (/tg/). Putting a vessel into a loaded dispenser drops the old one and hands it to you (/tg/ `replace_beaker`). On despawn it deletes the vessel; when destroyed, the furniture path drops it first. There is no ID gate; the room's door is the gate (plan decision 53).

**Verbs.** By hand only Put in / Swap vessel and Take out, as /tg/'s use-a-beaker-on-it; dispensing, the amount and the charge are the panel's (`ReagentDispenserInterfaceController`, [machine-interface](machine-interface.md); the UI bible's `#gameplay/chem-dispenser`), never the radial. Take out sits below the panel's Open, so an empty-handed click opens the panel. The panel's amount sets the *vessel's* pour step (`ServerSetStep`), the same setting E steps on the held vessel (decision 56).

**Prefabs.** `DispenserPrefabSetup.SetupAll` wires `ChemicalDispenser` (water, precursor_a, precursor_b, heat_precursor; room temperature) `TableBoozeDispenser` and `TableSodaDispenser` (/tg/'s 25 taps each, `DrinkSeeds`; 274.5 K; the soda one wears the booze one's model until the art has its own): the slot, the dispenser, an `ElectricDeviceAdjacencyConnector` and the power draw. Both already carry `MachineComponentParts` (the board's parts and cell, kept for teardown); the dispenser's store is separate from it.

## Start here

- `Editor/BarContentSetup.cs`: makes the soda dispenser, its board and the Bartender job (role, loadout, one slot)
- `ReagentDispenser.cs`: the slot, taps (`[ReagentIdBoundary]` `ResolveTaps`, once per registry), `ServerPutIn`, `ServerTakeOut` (both through `SingleSlotOps`), `ServerDispense`, `ServerRecharge`
- `DispenserRules.cs`: pure arithmetic (pour, affordable mL, recharge), tested offline
- `DispenserInteractions.cs`: `DispenserVerbs.For`, Put in and Take out; the panel narrates with `action.dispense` and `action.dispenser_drained` (`DispenserLines`)
- `Editor/DispenserPrefabSetup.cs`: the prefab recipe (its own editor asmdef, for `NetworkPrefabBehaviours`)

## Extension points

- **A new dispenser**: a prefab with `ReagentDispenser`, its taps and kelvin; add it to `DispenserPrefabSetup`. Taps are reagent ids; an unknown one logs and pours nothing.
- **Grinder, heater, ChemMaster** ([chemistry.md](../../design/chemistry.md) §10) belong here, beside the dispenser.

## Pitfalls

- **This folder can't live under `Substances`:** Inventory depends on Substances (`Item.cs`), so a machine there that uses slots and hands makes a folder cycle (`SystemsFolderCycleTests`). Nothing may depend on `Chemistry`.
- **`Log.Error` is silent in EditMode:** it goes through Serilog, unconfigured outside play, so `LogAssert.Expect` never sees it. Assert the outcome instead.
- **The chem model's `ChemicalDispenserContainer` is its reservoir, not a vessel:** the canister in the ring, with a window onto red liquid. The vessel stands on the drip tray in front of it, like a cup under a coffee machine's spout. With the slot at the canister's pivot, a beaker sat hidden inside the ring. The 2023 import also left a loose copy of the canister at the prefab root; `DispenserPrefabSetup` deletes that copy and keeps the model's own. Hit 2026-12-19.

## Tests

- EditMode `ReagentDispenserTests` (Matter): pour from Supply with the census balanced, the room cap, unpowered, a press the store can't pay for, recharge and idle, refused vessels, an unknown tap, and each prefab's slot, taps and power.
- EditMode `ReagentDispenserPanelTests` (Matter): the panel's snapshot round trip and every bible state (ready, poured, recharging, full, no vessel, drinks).
- PlayMode `ReagentDispenserScenarios` (category Scenarios): a beaker put in the chem dispenser fills from the panel's taps, Precursor A and B react into Product C, the amount row sets its step, Take out hands it back; the soda dispenser pours chilled cola into a glass that is drunk. Both on the room's APC through the real prefabs. Run the class alone (`run_tests` `group_names`), not the category.

## Depends on / Used by

- **Depends on:** [substances](substances.md) (containers, the ledger's Supply account, the registry), [inventory](inventory.md) (slot, hands), [electricity](electricity.md) (`MachinePowerConsumer`, `PowerGate`, the tick), [interactions-framework](interactions-framework.md)
- **Used by:** its panel, `ReagentDispenserInterfaceController` ([machine-interface](machine-interface.md))

## Related docs

- [chemistry.md](../../design/chemistry.md) §3, §10
- [liquid-transfer-foundation.plan.md](../../archive/plans/liquid-transfer-foundation.plan.md) PR3, decisions 52–58
