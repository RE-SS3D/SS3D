> Code paths: Assets/Scripts/SS3D/Localization/
> Entry points: LocalizedTextService
> Status: partial
> Verified: 462f14bed — 2026-12-29

# Localization

## Overview

Static `LocalizedTextService` (own `SS3D.Localization` asmdef) backed by [Project Fluent](https://firefox-source-docs.mozilla.org/l10n/fluent/index.html). Strings live in `.ftl` files under `Assets/StreamingAssets/Localization/<locale>/`; the service parses English (`en`) at startup and the selected locale when present. Lookups accept named Fluent variables via `Get(key, ("name", value))` or legacy positional arguments via `GetFormattedString` (`arg0`, `arg1`, ...). Fluent identifiers cannot contain dots, so keys such as `items.tools.wrench.name` are normalized to `items-tools-wrench-name` transparently. A key missing from the selected locale falls back to the English bundle; a key missing from English too returns `[MISSING: key]` plus a warning in Editor/development builds, and the caller's fallback (or the key) in release. Locale selection follows `-language=<code>`, then the OS language, then English; `SetLocale` changes it and raises `LocaleChanged`.

The engine (`Assets/Scripts/SS3D/Localization/Fluent/`) is hand-written, pure C# and dependency-free so it runs in Unity without adding a package or native assembly; it supports Fluent patterns, select expressions (plural categories for en/fr/pt/ru, string and boolean variants), variables, number formatting (`NUMBER`), message/term references, attributes, and escapes. Only English ships: the old French, Portuguese and Russian tables were empty and removed; a translation is added by dropping a `.ftl` into `Assets/StreamingAssets/Localization/<locale>/`. `ExamineData` stores Fluent key strings (`NameKey`, `DescriptionKey`). Only consumer is the [examine](examine.md) feedback strings (resolver, ID-card and structural-integrity examinables, character health builder, examine overlay). Editor export/import lives under `SS3D/Localization/Examine/`; content setup recipes seed the English Examine source through `FluentSource`.

## Start here

- `Assets/Scripts/SS3D/Localization/LocalizedTextService.cs` — Fluent-backed localization service
- `Assets/Scripts/SS3D/Localization/FluentSource.cs` — writer for English `.ftl` entries used by editor recipes
- `Assets/Scripts/SS3D/Localization/Fluent/FluentParser.cs` / `FluentBundle.cs` / `FluentNumber.cs` — Fluent parser, evaluator and number/plural rules
- `Assets/StreamingAssets/Localization/en/Examine.ftl` — English examine strings
- `Assets/Scripts/SS3D/Systems/Examine/Editor/ExamineLocalizationEditorMenu.cs` — `SS3D/Localization/Examine/` export menu
- `Assets/Scripts/SS3D/Systems/Examine/Editor/ExamineLocalizationExporter.cs` / `ExamineLocalizationImporter.cs` — JSON round-trip for translation
- `Assets/Scripts/SS3D/Systems/Examine/Editor/ExamineIdentificationKeySetup.cs` — Tier C (no menu) seeding of ID-card, integrity and feedback keys

## Extension points

- Code-driven lookups: resolve via `LocalizedTextService` / `ExamineText`; pass named variables for new Fluent features, keep the English fallback constant beside the key.
- New messages: add them to `Assets/StreamingAssets/Localization/<locale>/*.ftl` with an identifier matching `LocalizedTextService.NormalizeKey`.
- Setup recipes that add English examine text call `FluentSource.UpsertEnglish`.

## Pitfalls

- **Fluent identifiers are hyphenated:** dots in legacy keys become hyphens in `.ftl` (`items.tools.wrench.name` → `items-tools-wrench-name`). The service normalizes on lookup; author `.ftl` ids with hyphens/underscores only.
- **Variant keys need their own lines and the closing `}` must be indented** under the message pattern; Fluent treats a column-zero line as the next message.
- **A `{ $var }` missing from the argument map renders empty.** Legacy `GetFormattedString` maps positional arguments to `arg0`, `arg1`, …; patterns generated from `string.Format` text use `{ $argN }`.
- **`NUMBER` formats with the bundle locale** (group separators follow the culture); plural categories cover en, fr, pt and ru, with a one/other fallback for other languages.

## Tests

- EditMode: `LocalizedTextServiceTests`, `FluentBundleTests`, `ExamineContentResolverTests` (`Assets/Scripts/Tests/EditMode/`).

## Depends on / Used by

- **Depends on:** [logging](logging.md)
- **Used by:** [examine](examine.md)

## Related docs

- Issue: RE-SS3D/SS3D#1496
- Plan: [examine_localization_design_5ca361a6.plan.md](../../archive/plans/examine_localization_design_5ca361a6.plan.md)
