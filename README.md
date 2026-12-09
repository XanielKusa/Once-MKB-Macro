# Once MKB Macro

Lightweight Windows 11 keyboard & mouse auto clicker and macro utility built with C# (WPF) using Win32 `SendInput`.

Repository: https://github.com/XanielKusa/Once-MKB-Macro

## Project Structure

- `OnceMKBMacro.sln` — Solution root
- `src/OnceMKBMacro/` — WPF desktop application (`net10.0-windows`, `.NET 8`-compatible source, outputs `Once MKB Macro.exe`)
  - `Interop/NativeMethods.cs` — Win32 P/Invoke (`SendInput`, `WH_KEYBOARD_LL`, `WH_MOUSE_LL`, `SetCursorPos`, `MapVirtualKeyExW`, `GetKeyNameTextW`, `EnumWindows`, `timeBeginPeriod`)
  - `Models/` — `KeyBinding`, `MouseModels`, `WindowInfo`, `SpamConfig`, `FavouriteItem`, `AppSettings`, `MacroModels`, `ChangelogModels`
  - `Services/` — `InputSenderService`, `GlobalKeyboardHookService`, `GlobalMouseHookService`, `SpamEngineService`, `MouseSpamEngineService`, `MacroRecorderService`, `MacroPlaybackService`, `WindowFocusService`, `SoundFeedbackService`, `SettingsStoreService`, `SystemTrayService`, `ChangelogService`, `FavouritePresetHelper`, `KeyBindingFactory`, `IntervalCalculator`, `KeyConflictValidator`, `AdminHelper`
  - `Assets/` — Custom transparent `app.ico` / `app.png`
  - `ViewModels/` — `MainViewModel`, `ChangelogViewModel`, `RelayCommand`
  - `MainWindow.xaml` / `ChangelogWindow.xaml` / `App.xaml` — Dark-themed UI
- `tests/OnceMKBMacro.Tests/` — Zero-dependency unit test runner

> **Target framework note:** Both projects currently target `net10.0-windows` to match the `.NET 10 SDK` (`10.0.404`) installed on this machine (no `.NET 8` targeting pack is installed locally and NuGet restore is unavailable in this environment). All C# and WPF code is 100% `.NET 8`-compatible and can be switched back to `net8.0-windows` in the `.csproj` files if you install the .NET 8 SDK.

## Implemented Features

### Keyboard Spammer (Separate Mode)
- **Scan-code key selection (`Set Key`)**: Defaults to `F`. Captures any physical key across laptop, 80% TKL, and full-size numpad layouts while distinguishing extended keys (e.g., Numpad Enter vs Main Enter).
- **Interval & safe minimum**: Separate Minutes, Seconds, and Milliseconds inputs with an enforced **20 ms minimum**.
- **Optional random offset**: `± ms` jitter applied per cycle, guaranteed never to drop below 20 ms.
- **Non-intrusive input**: Uses `SendInput` with `KEYEVENTF_SCANCODE` so manually held keys (like `WASD`) are not interrupted.

### Mouse Auto Clicker (Separate Mode)
- **Independent settings**: Separate mouse tab with its own button (`Left`, `Right`, `Middle`, `Side 1`, `Side 2`), **Single / Double** click type, interval (20 ms minimum), and `± ms` random offset.
- **Current cursor or fixed position**: Click wherever your mouse is pointing, or enable **Fixed position** (`X`, `Y`) with a one-click **Pick Position** screen picker.

### Macro Recorder & Playback
- **Record keyboard & mouse**: Captures physical key presses/releases and optional mouse clicks with millisecond timing while ignoring OS auto-repeats and excluding global hotkeys (`F6`/`F8`).
- **Playback modes**: Play back **Once**, **Repeat N times**, or **Loop until stopped**, with optional cursor movement to recorded click coordinates.
- **Macro management**: Save, rename, delete, and favourite macros directly in the app.

### Global Hotkeys, Focus Gating, Tray, Memory & Changelog
- **Global hotkeys**: Rebindable **Start/Stop** (`F6` default) and **Emergency Stop** (`F8` default) that work while your game is focused.
- **Focus gating & safety**: Optional *"Only send when the selected window is focused"* filter, optional sound cue on toggle, and automatic release of all held keys and mouse buttons on stop or exit.
- **Automatic `%AppData%` memory & Favourites**: Remembers all keyboard, mouse, macro, hotkey, and UI settings in `%AppData%\Once MKB Macro\settings.json`, with one-click **KEY**, **PRESET**, **MOUSE**, and **MACRO** favourites.
- **System tray**: Optional *"Minimize to system tray"* hides the app to the tray with quick **Show**, **Start/Stop**, **Emergency Stop**, and **Exit** menu actions.
- **In-App Changelog**: Click **Changelog** in the footer to dynamically fetch and display public GitHub Releases (newest first, categorized into Added / Changed / Fixed / Removed) without needing GitHub authentication.

## Release & Changelog Maintenance Workflow

For every future significant update:
1. Bump `<Version>` in `src/OnceMKBMacro/OnceMKBMacro.csproj` if desired and commit/push changes to `main`.
2. Create a new GitHub Release (e.g., tag `v0.2`, title `Once MKB Macro V0.2`) at https://github.com/XanielKusa/Once-MKB-Macro/releases/new.
3. Organize release notes using standard markdown sections:
   - `### Added` — New features
   - `### Changed` — Improvements or modifications to existing features
   - `### Fixed` — Bug fixes and corrections
   - `### Removed` — Removed features or functionality
4. Publish the release — the in-app **Changelog** window reads the public GitHub Releases API live, so existing users immediately see the new release notes without downloading a new build.

## Running & Building

Run from source:
```powershell
dotnet run --project src/OnceMKBMacro
```

Run tests:
```powershell
dotnet run --project tests/OnceMKBMacro.Tests -c Release
```

Publish (`publish\Once MKB Macro.exe`):
```powershell
dotnet publish src/OnceMKBMacro/OnceMKBMacro.csproj -c Release --no-restore -o publish
```

*(If your MMO runs as Administrator, right-click `Once MKB Macro.exe` and choose **Run as administrator** so Windows UIPI allows `SendInput` and global hotkeys to reach the game.)*
