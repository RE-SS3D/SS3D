# Code Entropy

An Editor window (**Tools ▸ SS3D ▸ Code Entropy**) that draws the C# under a folder (default `Assets/Scripts/SS3D`)
as a treemap: one rectangle per type, sized by lines of code, nested by assembly and folder, and coloured from
fine to bad. It reads source text only (its own lexer and bracket parser, no Roslyn and no compiled assemblies), so
it works on code that doesn't compile.

## Reading it

- **Code** picks which code counts: runtime, editor, automation or tests ("Runtime only" is one click). A file is
  tests if its asmdef builds tests (`UNITY_INCLUDE_TESTS`, NUnit, the Test Runner) or it sits under a `Tests` folder;
  else automation under an `Automation` or `Testing` folder (`Systems/Testing/`, `Editor/Automation/`); else editor
  code if its asmdef is Editor-only or it sits under an `Editor` folder; else runtime. Scores, totals, the assembly
  menu and the worst lists cover only what is shown.
- **Colour** picks the measure: entropy (the blend below), cognitive or cyclomatic complexity, responsibilities,
  coupling, size, or hot-path risk. **Size** picks lines or members.
- Click a type to see its numbers, findings, responsibility groups and hardest members in the side pane; double-click
  to open it. Click a folder's header to zoom in; right-click or Backspace zooms out. The search field dims the types
  whose name doesn't match.
- **Copy refactor brief for Claude** writes what the window knows about the selection to
  `Library/ClaudeCode/CodeEntropy/<time>/brief.md` and copies a prompt that points a Claude Code session at it.

## What it measures

- **Entropy** (`EntropyScore.cs`): nine factors (size, cognitive and cyclomatic complexity of the worst member,
  responsibilities, nesting, longest member, parameters, coupling, fields), each 0 at its "fine" value and 1 at its
  "bad" one. The score is 60% their weighted mean and 40% the worst, so one dreadful member still shows. Thresholds
  and weights are tuned there.
- **Responsibilities** (`CodeMetrics.cs`) is LCOM4: groups of members joined by a shared field or a call.
  Constructors, stateless helpers and plain properties don't count as groups.
- **Coupling** counts other types under the folder that a type names, matched by simple name.
- **Hot path** (`HotPathAnalysis.cs`) is a static guess at per-frame cost. It starts from Unity's per-frame
  messages, the names SS3D gives its PlayerLoop and tick handlers (`HandleUpdate`, `HandleTick`, …), and any member
  passed to `…UpdateEvent.AddListener(…)` or `OnTick`/`OnUpdate`-style `+=`. From those it follows the type's own
  direct calls and flags allocations, LINQ, string building, lambdas, lookups by search, logging and nested loops.
  It doesn't follow calls into other types or measure anything, so confirm a finding in the Profiler.

## Code and tests

- Assembly `SS3D.Editor.CodeEntropy` (Editor only, no game references): `CodeEntropyWindow` and
  `CodeEntropyDetails` are the UI, `CodeEntropyTreemap` and `SquarifiedTreemap` the drawing, and the rest is pure C#.
- `Assets/Scripts/Tests/EditMode/CodeEntropyTests.cs` covers lexing, parsing, the metrics on known snippets, hot-path
  entry points, the brief and the treemap layout.
