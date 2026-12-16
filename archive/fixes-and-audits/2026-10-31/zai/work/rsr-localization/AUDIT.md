# RSR 7.5.6.11 installed localization audit

Read-only inspection of `/Users/twiliminal/.xlcore_cn/devPlugins/RotationSolver/7.5.6.11/RotationSolver.dll` on 2026-10-31. No installed files changed by this audit.

## Native support exists

- `RotationSolver.Data.EnumExtensions.GetDescription(System.Enum)` contains Simplified Chinese mappings for `UiString` and several other enum families, selected by `RotationConfigWindow.CNLanguageClient`.
- `RotationConfigWindowTabExtensions.CNString` contains Chinese sidebar labels.
- `RotationConfigWindow` includes Chinese literal hints and controls, also gated by `CNLanguageClient`.
- `CNLanguageClient` reads cached Dalamud start info game language and accepts its string as `Chinese` or `ChineseSimplified`. It does not inspect Dalamud UI `EffectiveLanguage`.
- Window `OnOpen` fills that cached start info using `DalamudReflector.TryGetDalamudStartInfo`. No separate RSR language selector was found in the decompiled configuration window.
- ECommons localization supports `LanguageChinese.ini` in principle, but RSR main plugin does not initialize that localization system; adding such a file will not translate its current UI.

## Concrete defect in the installed binary

The newer generic overload `GetDescription<T>(T)` delegates to `DescriptionCache<T>.Get`, which reads the original English `DescriptionAttribute` directly. It never calls the older non-generic overload, so normal strongly typed calls such as `UiString.ConfigWindow_Basic_Timer.GetDescription()` bypass the existing Chinese mapping. The non-generic overload already caches its translated output.

Minimal fix: replace the generic method body with boxing to `System.Enum` and a call to existing `GetDescription(System.Enum)`, or apply equivalent language-aware dispatch without changing combat code. Confirm the CN language predicate separately if the sidebar is also English. The generic fix alone cannot resolve a false CN predicate.

## Scope and verification limits

This audit establishes static binary behavior and existing translations. It does not establish that every string in RSR or externally loaded rotation assemblies is translated, nor that the game has reloaded a patched build. Verify window headings, sidebar, settings descriptions, and main control window after plugin reload.

Relevant decompiled files in this directory: `enum-extensions.cs`, `config-window.cs`, `tab-extensions.cs`, `ui-string.cs`, and `ecommons-localization.cs`.

## API 15 CN predicate follow-up

Actual host inspection confirms both `Dalamud.Common.ClientLanguage` and compatibility `Dalamud.Game.ClientLanguage` have `ChineseSimplified = 4`. The existing string test therefore has the correct enum spelling. ECommons reflection still targets members present in this host (`Dalamud.Service<T>.Get()` and `Dalamud.StartInfo`), and no corresponding reflection failure was found in the current log.

The actual defect in the predicate is lifetime coupling: `_cachedDiagInfo` is filled in window `OnOpen` and cleared in `OnClose`, while `ChangeUITranslation()` runs during plugin load before opening that window. The translated description dictionary can consequently cache English before the predicate becomes true.

A minimal reliable predicate is `(int)Svc.ClientState.ClientLanguage == 4`. This public injected service is available because `ECommonsMain.Init` runs before any window is constructed. The host `ClientState` constructor sets that property directly from `Dalamud.StartInfo.Language`, making the comparison equivalent to the intended native CN-client test without reflective or window-lifetime dependencies.

`IDalamudPluginInterface.UiLanguage` also exists and is initialized from LanguageOverride before plugin construction, but replacing the global CN predicate with a UI-language check changes more than text: 16 actual binary references (main and Basic scanned) include the Logo github-vs-proxy URL and the AutoDuty plugin/recipe-install UI gating. No combat execution call sites use this getter. Therefore the game-language predicate is the smallest semantic-preserving fix; a separate future UI preference would need separate display-only dispatch.

Exact binary caller list: `cn-predicate-callers.tsv`. Read-only Mono.Cecil audit source: `CallAudit/Program.cs`.
