# Changelog

All notable changes to **Once MKB Macro** are documented here and synced with [GitHub Releases](https://github.com/XanielKusa/Once-MKB-Macro/releases) for the in-app Changelog viewer.

## v0.4.1 — 2027-01-01

### Added
- **Simultaneous Multi-Preset Execution (Same-Category & Cross-Category):** Upgraded **Multi-Active** mode from one engine per category to a dynamic per-preset engine pool, allowing multiple Keyboard, Mouse, and Macro presets to run at the same time as long as their keys/buttons do not overlap (for example, spamming `Left Click`, holding `Right Click`, and spamming `Space` simultaneously on the same `F6` hotkey).
- **Blocking Input Overlap Detection & Resolution Dialog:** Added `PresetOverlapDetector` and a theme-aware modal **Overlapping Key / Button Detected** dialog (`PresetOverlapDialogWindow`) that inspects physical keyboard keys, mouse buttons, and macro scroll axes across Multi-Active selection, hotkey triggers, the UI Start button, and live macro edits. Whenever two presets share a key or button, execution/selection is blocked until you explicitly choose **Keep Existing**, **Keep New**, or **Keep None**.
- **Standalone Windows Executable Release Asset:** Added a self-contained single-file `Once-MKB-Macro-v0.4.1-win-x64.exe` download directly on GitHub Releases so users can run the app immediately without compiling from source or installing the .NET runtime.
- **Expanded Automated Test Suite:** Grew from 99 to 108 passing zero-dependency tests covering non-overlapping simultaneous presets (`LMB + Hold RMB + Space` on a shared hotkey), keyboard/mouse/macro/scroll overlap detection, scoped cross-engine key/button release, all overlap resolution choices, and runtime hotkey/macro-edit conflict blocking.

### Changed
- **Shared-Hotkey Group Toggle & Multi-Preset Status:** Pressing a shared trigger key (such as `F6`) with multiple active presets now toggles the entire matching group cleanly (stopping all running presets in the group if any are active, or validating overlaps and starting all of them together). Updated the Start/Stop button (`Start All (N)` / `Stop All`), activity counter (`N active presets`), and status bar summary to list concurrent running presets.
- **Isolated Live Editor Updates:** Guarded live editor config updates so inspecting or switching presets in Multi-Active mode cannot overwrite another currently running preset's interval or button configuration.

### Fixed
- **Single-Engine Contention & Stuck Toggle on Same-Category Multi-Active Presets:** Fixed an issue where selecting two presets of the same category (such as two Mouse presets) on the same trigger key silently ignored the second preset and overwrote the running preset ID, causing only one to run and preventing clean toggle-off on the next keypress.
- **Cross-Engine Held Input Release:** Scoped normal stop, window-focus pause, and macro loop cleanup in `SpamEngineService`, `MouseSpamEngineService`, and `MacroPlaybackService` to release only the specific keys/mouse buttons owned by that engine instance—preventing one stopping or looping preset from releasing another preset's held key or mouse button—while preserving global `ReleaseAllHeldKeys()` for **Emergency Stop** (`F8`), **Stop All**, and app exit.

## v0.4.0 — 2026-12-30

### Added
- **Mouse Action Recorder (`Actions Only` & `Exact Path` Modes):** Expanded the Macros recorder to capture cursor movement trajectories, left/right/middle/side clicks, double-clicks, click-and-drag gestures, and vertical/horizontal scroll wheel events with exact `Stopwatch` timing. Includes a toggle between **Actions Only** (clicks, drags, and scrolls with zero `WM_MOUSEMOVE` overhead) and **Exact Path** (smartly throttled cursor path sampling by distance and interval to prevent bloated macro files).
- **Screen-Absolute & Window-Relative Coordinates:** Added a **Screen | Window Relative** coordinate mode toggle in the Macros panel, paired with multi-monitor virtual-desktop `SendInput` (`MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`) positioning for mixed-DPI and negative-origin multi-monitor setups, plus live window-bounds anchoring and offsetting for window-relative macros.
- **Pause / Resume Recording, Optional 3s Countdown & Global Recording Hotkeys:** Added **Pause / Resume** recording (excluding paused duration and cleanly closing held inputs), an optional **3s countdown** toggle, and rebindable/clearable **Start / Stop Macro Recording** (default `F10`) and **Pause / Resume Recording** (default `F7`, active only while recording) global hotkeys under **Settings → Global Hotkeys**, while keeping `F6` (Start/Stop Trigger) and `F8` (Global Emergency Stop) unchanged.
- **Upgraded Floating Recording Overlay:** Enhanced the high-contrast top-center recording control bar and screen border with live state transitions (**RECORDING** in red, **PAUSED** / **STARTING IN N…** in amber), active mode badge (`Actions` / `Exact Path`, `Win Rel`), live hotkey hints, and clickable **Pause / Resume** and **Stop** buttons (excluded from recorded clicks).
- **Upgraded Macro Step Editor (Add, Reorder, Delete & Full Mouse Actions):** Enhanced `Edit Macro` and the sequence inspector to recognize and round-trip **Key Press**, **Click**, **Double-Click**, **Drag** (start/end coordinates and intermediate path), **Move / Path** (grouped waypoints), and **Scroll** (direction + notches) steps, with **`+ Key` / `+ Click` / `+ Drag` / `+ Move` / `+ Scroll`** insertion, **Reorder (`↑` / `↓`)**, **Delete (`✕`)**, editable hold duration, and `Win rel` toggles.
- **Configurable Macro Playback Speed (`0.25×`–`4×`):** Added quick speed presets (`0.5×`, `1×`, `1.5×`, `2×`) and custom multiplier input in the Macros panel, persisted per macro, per favourite, and inside `OMKB1:` share codes.
- **Expanded Automated Test Suite:** Grew from 89 to 99 passing zero-dependency tests covering Exact Path throttling, Actions Only & Window-Relative recording, Pause/Resume timing exclusion, Move/Drag/Scroll/Window-Relative playback, Playback Speed scaling, multi-monitor virtual-desktop coordinate math, advanced step editor round-trips, settings/share persistence, and recording hotkeys.

### Changed
- **Smart Cursor Positioning on Playback:** Macros containing explicit cursor paths, drags, scrolls, or window-relative actions automatically position the cursor during replay while keeping existing legacy click-only macros backward-compatible.
- **Backward-Compatible Schema & Settings Sanitization:** Extended `MacroEvent`, `MacroDefinition`, `MacroPresetConfig`, `FavouriteItem`, and `SharedPresetPayload` with optional defaults so existing `settings.json` files and `OMKB1:` share codes remain fully compatible.

## v0.3.0 — 2026-12-30

### Added
- **Live-Switching Theme System & 3 Built-In Presets:** Added **Appearance & Themes** under **Settings** with **Light Mode** (white), **Night Mode** (grey-ish slate, default), and **Dark Mode** (true black/OLED). All 3 built-in palettes meet WCAG AA contrast ($\ge 4.5{:}1$) for primary and accent-button text and swap live without restarting via 45 semantic `{DynamicResource}` color tokens across all standard windows (keeping recording overlays high-contrast dark/red over games).
- **Custom Theme Studio — Option 1 (Customize from Base):** Pick any built-in or saved custom theme as a base and customize 8 guided color slots using **both** direct hex entry (`#RGB`, `#RRGGBB`, or `RRGGBB`) and an interactive 2D HSV **Saturation/Value gradient + Hue rainbow bar** picker with live RGB readout, smart derived shades, per-slot/full reset, mini-preview card, and optional **Preview live on main window** (reverts cleanly on Cancel).
- **Custom Theme Studio — Option 2 (AI Theme Generator):** Generates a copyable 45-token prompt (with clipboard copy confirmation + popup alert) that you can paste into any AI assistant to design a theme inspired by any app, game, or movie, then paste back the returned list (`Key=#RRGGBB`, `Key: #RRGGBB`, JSON, or XAML `<Color>`) with fallback filling, swatch strip, and WCAG AA contrast warnings.
- **Saved Focused App Profiles Manager:** Added a **Manage** button in Focused Apps (plus **Manage Saved Profiles** on the onboarding card and **Settings → Saved Focused App Profiles**) to view all saved profiles across all apps/platforms with search filtering, badges (`ACTIVE`, `SHARED`, `SESSION ONLY`), **Open**, and **Remove** (with confirmation and immediate persistence).
- **Copy / Move Presets from General to Focused Apps:** Added a **`From General`** picker (and **`Import from General…`** shortcut on the empty Favourites card) to **Copy** or **Move** selected presets and their linked macros into the active Focused Apps profile with regenerated IDs and preserved per-preset hotkeys. Also added a **`Start with a copy of my saved presets & macros from General`** checkbox when creating a new Focused Apps profile.
- **Clickable Privilege Mode (UAC Relaunch):** Clicking **`Mode: Standard`** in **Settings** prompts to stop active macros/recording, save settings, and relaunch **Once MKB Macro** as Administrator via UAC (silent if cancelled). When elevated, it displays a green **`Mode: Administrator`** badge.
- **Expanded Automated Test Suite:** Expanded from 76 to 89 passing zero-dependency tests covering themes, WCAG contrast, HSV/derived color math, AI prompt generation/parsing, settings theme sanitization, GeForce NOW / explorer shell detection, profile editor `IsCreateNewMode` binding, icon thumbnail notifications, profile manager lifecycle, and General-to-Focused-Apps transfers.

### Changed
- **Moved Footer Utilities into Settings:** Consolidated **Privilege Mode**, **Settings File Location / Open Folder**, and **Changelog** inside **Settings** for a cleaner main workspace.
- **Theme-Aware Native Control Styling:** Added `{DynamicResource}` styles for `PrimaryButtonStyle`, `CheckBox`, `RadioButton`, `ToolTip`, `ContextMenu`, `MenuItem`, `Separator`, and disabled control states across all themes.
- **Top-Anchored Saved Presets List:** Removed the hardcoded `MaxHeight="470"` cap and anchored the Favourites `ScrollViewer` to the top so saved presets sit cleanly directly beneath the filter bar at any window height.
- **GeForce NOW Multi-Process Unification:** Unified `GeForceNOW`, `GeForceNOWStreamer`, `GeForceNOWContainer`, and `GeForceNOWCEF` under the same **GeForce NOW** platform family for detection, profile matching, and Window Focus Filtering, and allowed empty-title fullscreen multi-game stream windows to appear in the Running Apps picker.

### Fixed
- **GeForce NOW Switching to Windows Explorer:** Ignored Windows 10/11 Alt+Tab, Win+Tab, Task View, and `explorer.exe` shell overlay classes (`XamlExplorerHostIslandWindow`, `MultitaskingViewFrame`, `TaskSwitcherWnd`, `ForegroundStaging`, etc.) while keeping real File Explorer folder windows (`CabinetWClass` / `ExploreWClass`), so Alt+Tabbing out of an active GeForce NOW game retains **GeForce NOW** instead of switching to Windows Explorer.
- **Crash When Clicking `Link` / `Link Existing Preset`:** Added the missing setter on `ProfileEditorViewModel.IsCreateNewMode` required by WPF's default TwoWay `RadioButton.IsChecked` binding, and added a clear notice banner when no other saved profiles exist to link yet.
- **Blank Online Icon Thumbnails in Create/Edit Profile:** Implemented `INotifyPropertyChanged` on `IconChoiceItem`, switched thumbnail downloads to concurrent tasks with cancellation, and updated items on the UI dispatcher so downloaded Steam / App Store previews and the composite Preview render immediately.
- **Invisible Hover Tooltips:** Styled `ToolTip` (and right-click `ContextMenu`/`MenuItem`) with active theme brushes so light `PrimaryTextBrush` no longer renders invisibly on WPF's default light-gray tooltip background.
- **Clipped `TextBox`, `ComboBox`, and Onboarding Buttons:** Removed duplicate `Margin="{TemplateBinding Padding}"` from `TextBox`'s `PART_ContentHost` (fixing vertical text clipping in fixed-height inputs), added `ContentTemplateSelector`/`ContentStringFormat` plus `ThemeDefinition.ToString()` so `Reference Palette` displays the theme name instead of the class name, and converted the Focused Apps onboarding button row to a centered `WrapPanel` so all four buttons fit without clipping.

### Removed
- **Main Window Footer Bar:** Removed the bottom `Default Start/Stop • Emergency Stop` reminder row and moved the footer action buttons into **Settings**.

---

## v0.2.1 — 2026-12-29

### Added
- **Macro Step & Gap Editor:** Edit saved macros and newly recorded drafts before saving — modify pressed keyboard keys or mouse buttons (with X/Y coordinates) and manually adjust gaps between presses in seconds and milliseconds (capped at 60 seconds).
- **Recording Screen Overlay & Auto-Focus Workflow:** Starting macro recording minimizes Once MKB Macro, focuses the window behind it, displays a click-through red screen border and a non-activating top-center pill (`Press <Trigger> to stop` + live counter + clickable **Stop** button excluded from recorded mouse clicks), and restores Once MKB Macro on stop to edit, save, or discard.
- **Dedicated Settings Window:** Added a top-bar **Settings** button (cog icon + `"Settings"`) opening an extensible Settings window housing **Global Hotkeys** (`Default Start / Stop Trigger` and `Global Emergency Stop`) and **Application Preferences** (toggle sound cues, minimize to tray, settings folder).
- **Per-Preset Start / Stop Hotkeys:** Every Keyboard, Mouse, and Macro preset can bind its own Start / Stop trigger key (with `↺` reset to global default) directly from its editor card while keeping Emergency Stop strictly global; each preset card in the Favourites list displays its Start / Stop keycap badge (blue accent for custom triggers, green border + dot while running) with conflict checks against Emergency Stop and keyboard target keys.
- **Multi-Active Preset Selection & Concurrent Execution:** Added a **Multi-Active** toggle at the top of the Favourites list to keep multiple presets active and highlighted simultaneously, allowing Keyboard, Mouse, and Macro presets to be toggled independently and run concurrently via their assigned triggers (with global Emergency Stop stopping everything).
- **Preset List Filter View:** Added **All | Keyboard | Mouse | Macro** filter buttons (default **All**) above the saved presets list.
- **Expanded Automated Test Suite:** Expanded from 68 to 76 passing zero-dependency tests covering macro step/gap editing, recording lifecycle events, preset filter views, multi-active concurrent execution, and per-preset hotkey validation & persistence.

### Changed
- **Cleaner Main Workspace Layout:** Moved Global Hotkeys, sound cue, and minimize-to-tray controls into the new Settings window, leaving `WINDOW FOCUS FILTER` in the left column and rearranging `KEY TO SPAM / HOLD` into a balanced two-column card alongside `PRESET START / STOP`.
- **Safe Capture Cleanup:** Closing the Settings window automatically cancels any in-progress hotkey rebind capture.

---

## v0.2 — 2026-12-28

### Added
- **General & Focused Apps Sections:** Split the workspace into `General` (independent default configuration, always selected on startup) and `Focused Apps` for per-application and per-game profiles.
- **Automatic Foreground App Detection:** Uses Win32 `EVENT_SYSTEM_FOREGROUND`, `GetWindowThreadProcessId`, `QueryFullProcessImageNameW`, UWP child-window unwrapping, and `FileVersionInfo` to identify real app names and icons while ignoring Once MKB Macro's own window.
- **Multi-Game Platform & Cross-Platform Profile Support:** Recognizes browsers (`Firefox`, `Chrome`, `Edge`, `Brave`, `Opera`, etc.) and cloud gaming hosts (`GeForce NOW`, `Boosteroid`, `Parsec`, `Moonlight`, etc.) without guessing when ambiguous; supports optional window-title matching rules, linking the same game preset across multiple platforms without duplicating config, and **Fork** for independent platform tweaks.
- **Native, Online, Custom & Overlay Icons:** Extracts native executable/window icons cached locally under `%AppData%\Once MKB Macro\icons\`, adds browser-style game/icon autocomplete search (Steam Store, iTunes Software, Wikipedia public APIs), local image import, and top-left corner platform overlay badges.
- **Online Configuration Suggestions:** Discovers public PCGamingWiki, GitHub, and Wikipedia references with clickable source links, explicit verification badges, and confirmation before applying any template.
- **Self-Contained Offline Preset Sharing (`OMKB1:`):** Exports and imports portable compressed codes (versioned JSON + SHA-256 integrity hash + Brotli + URL-safe Base64) with shortened UI previews, full-code clipboard copy confirmation, optional compact embedded PNG icons, and **Import and Save** / **Import for This Session** / **Cancel** choices.
- **Hold Mode for Keyboard & Mouse:** Added continuous **Hold** mode to both the Keyboard spammer and Mouse auto-clicker, with automatic release on Stop (`F6`), Emergency Stop (`F8`), Dispose, or target-window focus loss (and re-hold when focus returns).
- **Edit / Rename Button for All Presets:** Added an Edit (`✎`) button next to delete (`×`) on every saved Key, Keyboard, Mouse, and Macro item in the right-hand Favourites panel via a new rename dialog.
- **High-Contrast Preset & Macro Sequence Details:** Clicking any saved Key, Keyboard, or Mouse preset displays a high-contrast summary card (button badge, mode, hold duration, gap/cycle range, and coordinates/focus info). Clicking a saved Macro displays a step-by-step sequence timeline with exact per-press hold durations and gaps/overlaps between presses.
- **Schema v2 Settings Migration:** Automatically upgrades Schema v1 `%AppData%\Once MKB Macro\settings.json` files to Schema v2 (`General`, `Platforms`, `Profiles`, `PlatformAssociations`) while preserving atomic writes and corrupt-JSON backup recovery.
- **Expanded Automated Test Suite:** Grew from 39 to 68 passing zero-dependency tests covering detection, profiles, overlay icons, sharing codes, mocked online discovery, Hold mode, preset formatting, and ViewModel state isolation.

### Changed
- **Consistent Preset Naming:** Renamed the `PRESET` badge on keyboard presets to `KEYBOARD` (and `+ Save Preset` to `+ Save Keyboard`) to match `MOUSE` and `MACRO`.
- **Unified Saved Macros in Favourites:** Newly recorded and legacy saved macros are now automatically listed and highlighted in the right-hand Favourites panel; deleting a macro's last favourite entry also cleans up the underlying macro.
- **Improved Window Sizing & Responsiveness:** Enabled window resizing with a clean scrollable workspace and flexible Favourites card title layout.
- **Clean Shutdown Hardening:** Set `ShutdownMode="OnMainWindowClose"` and explicit `Application.Current?.Shutdown()` on main window close so exited instances do not linger and lock files.

### Fixed
- Fixed live platform-overlay preview when creating the first profile for a newly detected application and when online icon thumbnails finish downloading asynchronously.
- Fixed background process lingering after closing the main window when `Minimize to system tray` is enabled.

### Removed
- Removed the redundant left-side **SAVED MACROS** list, rename textbox, **Rename** button, and **+ Favourite** button from the Macros card.

---

## v0.1 — 2026-12-09

### Added
- Keyboard auto clicker using Win32 SendInput hardware scan codes (WASD-safe, 20 ms minimum interval, optional ± ms random offset).
- Separate Mouse auto clicker (Left, Right, Middle, Side 1/2; Single/Double click; current cursor or fixed X/Y screen picker).
- Macro recorder and playback (keyboard + optional mouse clicks; Once, Repeat N times, or Loop until stopped; save, rename, delete).
- One-click Favourites panel (Keys, Keyboard Presets, Mouse Presets, Macros) with automatic %AppData% JSON persistence.
- Global Start/Stop (F6) and Emergency Stop (F8) hotkeys, target-window focus gating, toggle sound cues, custom transparent app icon, and Minimize to System Tray.
