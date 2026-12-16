# KeyboundAuto 0.2.4 — Installation

Author: **踢嗷嗷**  
**FFXIV Wordmaster! Auto-typing for Keybound Brawler!**

Install this package through Dalamud's local development-plugin settings. Extract the ZIP, then register the DLL. This ZIP is not a custom plugin repository and is not a direct-import installer.

## Requirements and scope

- Windows x64 FFXIV with **Dalamud API 15** and its matching **.NET 10** runtime. End users do not need the .NET SDK.
- On macOS, use a Wine-based launcher that already runs the Windows game with API 15 Dalamud. It loads the same Windows x64 DLL.
- The gameplay code comes from the Chinese-client Key King 1.0.1.5 and uses Chinese button and registration-NPC names. The reference environment is CN client `2026.10.06.0000.0000` with Dalamud `15.0.3.8`. Global clients, other patches, and native Windows gameplay have not completed in-game acceptance testing.

Version 0.2.4 retains the directly incorporated gameplay from the source plugin. It does not require `profile.json`, KnownSchema, character calibration, or manual data exports. There is no hard client-version lock; this does not establish compatibility with other versions. The English-description package changes the plugin-list description only; it does not add English-client support or translate the settings window.

Version 0.2.4 keeps four tabs without a Pause button: **控制** (controls), **UI 数据探测** (UI data inspection), **跨平台诊断** (cross-platform diagnostics), and **日志与导出** (logs and exports). They provide UI data inspection, diagnostics, logs, and local JSON exports. Observation and diagnostics are independent, read-only features and do not participate in word selection, typing, or submission. Normal use requires no manual capture or export.

## Keep the package layout

```text
KeyboundAuto.dll
KeyboundAuto.Core.dll
KeyboundAuto.json
KeyboundAuto.deps.json
images/
  icon.png
```

Keep the four main files together and preserve the relative path `images/icon.png`. `KeyboundAuto.json` is the plugin manifest, not personal settings. Do not delete it. Do not copy Dalamud, FFXIVClientStructs, or game files into this directory. Installation does not need account parameters, another user's settings, game logs, diagnostic exports, or debug PDB files.

## Windows

1. Extract the whole package into a permanent directory with an English path, for example `C:\FF14Plugins\KeyboundAuto\`. Confirm that `KeyboundAuto.dll` is directly inside it.
2. Enter the game normally through your Dalamud-enabled launcher.
3. Run `/xlsettings`, then open **Experimental → Dev Plugin Locations**.
4. Add the complete DLL path, for example `C:\FF14Plugins\KeyboundAuto\KeyboundAuto.dll`. Click the add button, check **Enabled** for the entry, and save. Select the DLL file, not its directory.
5. Run `/xlenableplugin KeyboundAuto`, or enable KeyboundAuto in the development-plugin section of `/xlplugins`.
6. Run `/keyboundauto` and check that the settings window shows **0.2.4**.

## macOS / Wine

1. Extract the whole package into a permanent directory, such as `FF14Plugins/KeyboundAuto/` inside your own home directory. Do not extract only the main DLL.
2. Enter the game through your working Wine launcher with Dalamud API 15.
3. Run `/xlsettings`, open **Experimental → Dev Plugin Locations**, and use the file picker to select `KeyboundAuto.dll`. The path must be accessible from the Wine environment running this game.
4. If that Wine environment maps `Z:` to the macOS filesystem root, an example is `Z:\Users\<your-Mac-account>\FF14Plugins\KeyboundAuto\KeyboundAuto.dll`. Replace the placeholder with your own account name. If drive mappings differ, use the path shown by the file picker.
5. Add the entry, check **Enabled**, and save. Run `/xlenableplugin KeyboundAuto`, then `/keyboundauto`, and confirm **0.2.4**.

## Start and stop

Disable a running Key King instance first so both plugins do not type together. KeyboundAuto also requests its deactivation and suspends its own updates while Key King remains loaded.

Typing starts disabled each time this plugin loads. In Keybound Brawler, open `/keyboundauto` and check **启用打字辅助** (enable typing assistance), or run `/keyboundauto start`. The same window contains the word interval and random variation settings.

On the **控制** (controls) tab, click `NPC 交互确认键：<current key>（点击设置）` (NPC interaction/confirm key — click to set), then press the same single key as your in-game confirm/interaction binding. The key is detected and saved; the default is Numpad 0. Ctrl/Alt/Shift combinations are not supported. The plugin does not read your bindings automatically or change game keybindings. Esc, loss of focus, closing the window, or switching tabs cancels capture and leaves the previous key unchanged.

While waiting for that key, the plugin pauses its own key sending so automatic Numpad 0 or Enter cannot be captured as the new key. Sending resumes immediately when capture ends; the feature switches retain their configured values. The setting changes NPC interaction only; typing Enter, registration, commencement, leaving, and anti-AFK retain their existing behavior.

**自动排本** (automatic registration/duty flow) and **防暂离** (anti-AFK) have independent switches. A fresh configuration defaults automatic duty flow to off. Anti-AFK retains the original default of on and sends Ctrl every 45 seconds. Automatic duty flow can apply, confirm participation, commence, and leave the results screen. Set both switches to suit your intended use. Anti-AFK does not guarantee avoidance of duty-finder penalties.

`/keyboundauto stop` stops typing only. The two additional features follow their own switches. To stop all plugin actions, turn off all three switches or run `/xldisableplugin KeyboundAuto`.

## Updates and troubleshooting

- Before updating, run `/xldisableplugin KeyboundAuto`, replace all five runtime files at the same location, then enable it again. Keep your own plugin configuration; do not import another user's settings.
- Plugin missing: check the full DLL path, its Enabled checkbox, the Save button, and the adjacent manifest. Saving a development-plugin path registers the plugin; you must still enable it.
- Old version or author/description: disable and re-enable it through `/xlplugins`. For a stale icon, use `/xldev → Plugins → Clear cached images/icons`.
- Loading fails: verify API 15 and consult your own Dalamud plugin log. Changing an API number in the manifest does not make an incompatible build compatible.

Source: user-supplied Key King 1.0.1.5, whose original author field is `tynia`; the user confirmed the original worked in their game. The static comparison covers 13 unchanged gameplay methods, one configured-key substitution in `HandleAutoDuty`, and one capture-time key-sending guard in `OnFrameworkUpdate`. After normalizing those two changes, all 15 methods match the 0.2.2 baseline. Source consistency and offline checks do not constitute full in-game testing or establish that this build has completed an automatic round. Confirm behavior in your own environment.
