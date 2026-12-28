# Changelog

All notable changes to **Once MKB Macro** are documented here and synced with [GitHub Releases](https://github.com/XanielKusa/Once-MKB-Macro/releases) for the in-app Changelog viewer.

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
