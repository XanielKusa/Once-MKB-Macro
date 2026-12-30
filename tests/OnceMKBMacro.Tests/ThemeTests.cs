using System.IO;
using System.Windows.Threading;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro.Tests;

public class ThemeTests
{
    public void BuiltInThemes_ExistHaveAllValidTokensAndMeetWcagAa()
    {
        var service = new ThemeService();
        var themes = service.GetBuiltInThemes();

        TestAssert.Equal(3, themes.Count);
        TestAssert.True(themes.Any(t => t.Id == ThemeService.LightThemeId && t.Name == "Light Mode"));
        TestAssert.True(themes.Any(t => t.Id == ThemeService.NightThemeId && t.Name == "Night Mode"));
        TestAssert.True(themes.Any(t => t.Id == ThemeService.DarkThemeId && t.Name == "Dark Mode"));

        foreach (var theme in themes)
        {
            TestAssert.True(theme.IsBuiltIn, $"{theme.Name} must be marked built-in.");
            foreach (var d in ThemePalette.TokenDescriptors)
            {
                var hex = theme.Palette.GetValue(d.Key);
                TestAssert.True(
                    ThemeColorMath.TryNormalizeHex(hex, out _),
                    $"{theme.Name} token {d.Key} has invalid hex '{hex}'.");
            }

            var appContrast = ThemeColorMath.ContrastRatio(theme.Palette.PrimaryText, theme.Palette.AppBg);
            var cardContrast = ThemeColorMath.ContrastRatio(theme.Palette.PrimaryText, theme.Palette.CardBg);
            var accentContrast = ThemeColorMath.ContrastRatio(theme.Palette.OnAccentText, theme.Palette.Accent);

            TestAssert.True(appContrast >= 4.5, $"{theme.Name} PrimaryText/AppBg contrast {appContrast:0.00} < 4.5");
            TestAssert.True(cardContrast >= 4.5, $"{theme.Name} PrimaryText/CardBg contrast {cardContrast:0.00} < 4.5");
            TestAssert.True(accentContrast >= 4.5, $"{theme.Name} OnAccentText/Accent contrast {accentContrast:0.00} < 4.5");
        }
    }

    public void ColorMath_HsvRoundTripsAndDerivesDependentTokens()
    {
        var samples = new[] { "#FF0000", "#00FF00", "#0000FF", "#2563EB", "#F59E0B", "#1A1D24" };
        foreach (var hex in samples)
        {
            var (r, g, b) = ThemeColorMath.HexToRgb(hex);
            var (h, s, v) = ThemeColorMath.RgbToHsv(r, g, b);
            var (r2, g2, b2) = ThemeColorMath.HsvToRgb(h, s, v);
            TestAssert.True(Math.Abs(r - r2) <= 1 && Math.Abs(g - g2) <= 1 && Math.Abs(b - b2) <= 1,
                $"HSV round-trip drifted for {hex}: ({r},{g},{b}) vs ({r2},{g2},{b2})");
        }

        // Normalize short, unprefixed, and ARGB hexes
        TestAssert.True(ThemeColorMath.TryNormalizeHex("#abc", out var h1));
        TestAssert.Equal("#AABBCC", h1);
        TestAssert.True(ThemeColorMath.TryNormalizeHex("2563eb", out var h2));
        TestAssert.Equal("#2563EB", h2);
        TestAssert.True(ThemeColorMath.TryNormalizeHex("#EB11141B", out var h3));
        TestAssert.Equal("#11141B", h3);

        var service = new ThemeService();
        var night = service.ResolveTheme(ThemeService.NightThemeId, null).Palette;
        var overrides = new Dictionary<string, string>
        {
            [nameof(ThemePalette.Accent)] = "#FACC15" // Bright yellow accent -> dark contrasting text
        };

        var derived = ThemeColorMath.DerivePaletteFromOverrides(night, overrides);
        TestAssert.Equal("#FACC15", derived.Accent);
        TestAssert.Equal("#0F172A", derived.OnAccentText);
        // Unrelated group stays identical to base
        TestAssert.Equal(night.AppBg, derived.AppBg);
        TestAssert.Equal(night.CardBorder, derived.CardBorder);
    }

    public void BuildAiThemePrompt_IncludesAllTokensAndZeroForbiddenNames()
    {
        var service = new ThemeService();
        var prompt = service.BuildAiThemePrompt(service.ResolveTheme(ThemeService.NightThemeId, null));

        TestAssert.False(prompt.Contains(string.Concat("Gem", "ini"), StringComparison.OrdinalIgnoreCase),
            "AI prompt must only reference Once MKB Macro branding.");
        TestAssert.True(prompt.Contains("ThemeName=", StringComparison.Ordinal));
        TestAssert.True(prompt.Contains("[DESCRIBE YOUR DESIRED THEME HERE", StringComparison.Ordinal));

        foreach (var d in ThemePalette.TokenDescriptors)
        {
            TestAssert.True(prompt.Contains($"{d.Key}=", StringComparison.Ordinal),
                $"AI prompt is missing token {d.Key}.");
        }
    }

    public void ParseAiThemeResponse_SupportsMultipleFormatsFallbacksAndRejectsEmpty()
    {
        var service = new ThemeService();
        var fallback = service.ResolveTheme(ThemeService.NightThemeId, null).Palette;

        var emptyResult = service.ParseAiThemeResponse("   ", fallback);
        TestAssert.False(emptyResult.Success);

        var junkResult = service.ParseAiThemeResponse("Hello world, no colors here!", fallback);
        TestAssert.False(junkResult.Success);

        var mixedInput = """
            ```text
            ThemeName=Nord Frost
            AppBg=#2E3440
            CardBg: #3B4252
            "Accent": "#88C0D0",
            PrimaryTextBrush=#ECEFF4
            <Color x:Key="DangerColor">#BF616A</Color>
            ```
            """;

        var parsed = service.ParseAiThemeResponse(mixedInput, fallback);
        TestAssert.True(parsed.Success, parsed.ErrorMessage);
        TestAssert.Equal("Nord Frost", parsed.SuggestedName);
        TestAssert.Equal(5, parsed.MatchedTokenCount);
        TestAssert.Equal("#2E3440", parsed.Palette.AppBg);
        TestAssert.Equal("#3B4252", parsed.Palette.CardBg);
        TestAssert.Equal("#88C0D0", parsed.Palette.Accent);
        TestAssert.Equal("#ECEFF4", parsed.Palette.PrimaryText);
        TestAssert.Equal("#BF616A", parsed.Palette.Danger);
        // Unspecified token falls back cleanly
        TestAssert.Equal(fallback.KindMacroBg, parsed.Palette.KindMacroBg);
        TestAssert.True(parsed.Warnings.Count > 0, "Expected warning for fallback tokens / low contrast.");
    }

    public void SettingsStoreService_RoundTripsAndSanitizesCustomThemes()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"oncemkb_theme_test_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStoreService(tempFile);
            var settings = AppSettings.CreateDefault();
            var custom = new ThemeDefinition
            {
                Id = "custom-forest",
                Name = "Forest",
                IsBuiltIn = true, // sanitizer must coerce to false
                BaseThemeId = ThemeService.DarkThemeId,
                Palette = ThemeService.GetDefaultPalette()
            };
            custom.Palette.Accent = "#10B981";
            custom.Palette.AppBg = "not-a-hex"; // sanitizer must repair

            settings.CustomThemes.Add(custom);
            settings.CustomThemes.Add(new ThemeDefinition
            {
                Id = ThemeService.LightThemeId, // collides with built-in -> sanitizer assigns new id
                Name = "Light Copy",
                Palette = ThemeService.GetDefaultPalette()
            });
            settings.ActiveThemeId = "custom-forest";

            store.Save(settings);
            var loaded = store.Load();

            TestAssert.Equal("custom-forest", loaded.ActiveThemeId);
            TestAssert.Equal(2, loaded.CustomThemes.Count);
            TestAssert.False(loaded.CustomThemes[0].IsBuiltIn);
            TestAssert.Equal("#10B981", loaded.CustomThemes[0].Palette.Accent);
            TestAssert.True(ThemeColorMath.TryNormalizeHex(loaded.CustomThemes[0].Palette.AppBg, out _));
            TestAssert.False(ThemeService.IsBuiltInThemeId(loaded.CustomThemes[1].Id));

            // Unknown ActiveThemeId falls back to Night Mode
            loaded.ActiveThemeId = "does-not-exist";
            var repaired = SettingsStoreService.Sanitize(loaded);
            TestAssert.Equal(ThemeService.DefaultThemeId, repaired.ActiveThemeId);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    public void MainViewModel_SwitchesSavesEditsDeletesAndPersistsThemes()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"oncemkb_vm_theme_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStoreService(tempFile);
            var vm1 = CreateMinimalVm(store);

            TestAssert.Equal(3, vm1.AvailableThemes.Count);
            TestAssert.Equal(ThemeService.NightThemeId, vm1.ActiveThemeId);
            TestAssert.False(vm1.CanEditOrDeleteSelectedTheme);

            // Switch to Light Mode
            var light = vm1.AvailableThemes.First(t => t.Id == ThemeService.LightThemeId);
            vm1.SelectedTheme = light;
            TestAssert.Equal(ThemeService.LightThemeId, vm1.ActiveThemeId);

            // Save a custom theme
            var custom = new ThemeDefinition
            {
                Id = "custom-cyber",
                Name = "Cyber Neon",
                BaseThemeId = ThemeService.DarkThemeId,
                Palette = ThemeService.GetDefaultPalette()
            };
            custom.Palette.Accent = "#EC4899";
            vm1.SaveCustomTheme(custom, activate: true);

            TestAssert.Equal(4, vm1.AvailableThemes.Count);
            TestAssert.Equal("custom-cyber", vm1.ActiveThemeId);
            TestAssert.True(vm1.CanEditOrDeleteSelectedTheme);

            // Reload in a fresh VM and verify persistence
            var vm2 = CreateMinimalVm(store);
            TestAssert.Equal(4, vm2.AvailableThemes.Count);
            TestAssert.Equal("custom-cyber", vm2.ActiveThemeId);
            TestAssert.Equal("Cyber Neon", vm2.SelectedTheme?.Name);

            // Edit custom theme
            var updated = vm2.SelectedTheme!.Clone();
            updated.Name = "Cyber Neon v2";
            vm2.SaveCustomTheme(updated, activate: true);
            TestAssert.Equal(4, vm2.AvailableThemes.Count);
            TestAssert.Equal("Cyber Neon v2", vm2.SelectedTheme?.Name);

            // Delete custom theme -> reverts to Night Mode
            TestAssert.True(vm2.DeleteSelectedCustomTheme());
            TestAssert.Equal(3, vm2.AvailableThemes.Count);
            TestAssert.Equal(ThemeService.NightThemeId, vm2.ActiveThemeId);
            TestAssert.False(vm2.CanEditOrDeleteSelectedTheme);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static MainViewModel CreateMinimalVm(ISettingsStoreService store)
    {
        return new MainViewModel(
            Dispatcher.CurrentDispatcher,
            new NoOpSpamEngine(),
            new NoOpMouseSpamEngine(),
            new NoOpMacroRecorder(),
            new NoOpMacroPlayback(),
            new NoOpKeyboardHook(),
            new NoOpMouseHook(),
            new NoOpWindowFocus(),
            new NoOpSound(),
            store,
            new NoOpAppDetection(),
            new IconService(Path.Combine(Path.GetTempPath(), $"oncemkb_icons_{Guid.NewGuid():N}")),
            new ProfileManagerService(),
            new PresetShareService(),
            new ThemeService());
    }

    private sealed class NoOpSpamEngine : ISpamEngineService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<long>? PressCountChanged { add { } remove { } }
        public bool IsRunning => false;
        public bool IsPausedForFocus => false;
        public long PressCount => 0;
        public void Start(SpamConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void UpdateConfig(SpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class NoOpMouseSpamEngine : IMouseSpamEngineService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<long>? ClickCountChanged { add { } remove { } }
        public bool IsRunning => false;
        public bool IsPausedForFocus => false;
        public long ClickCount => 0;
        public void Start(MouseSpamConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void UpdateConfig(MouseSpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class NoOpMacroRecorder : IMacroRecorderService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<int, long>? ProgressChanged { add { } remove { } }
        public bool IsRecording => false;
        public bool IsPaused => false;
        public int RecordedEventCount => 0;
        public void StartRecording() { }
        public void StartRecording(MacroRecordingOptions options) { }
        public void PauseRecording() { }
        public void ResumeRecording() { }
        public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks) { }
        public void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseMove(int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseWheel(int delta, bool isHorizontal, int x, int y, long timestampTicks) { }
        public IReadOnlyList<MacroEvent> StopRecording() => Array.Empty<MacroEvent>();
    }

    private sealed class NoOpMacroPlayback : IMacroPlaybackService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<int, int?>? IterationChanged { add { } remove { } }
        public bool IsPlaying => false;
        public bool IsPausedForFocus => false;
        public int CurrentIteration => 0;
        public int? TotalIterations => null;
        public void Start(MacroPlaybackConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void Dispose() { }
    }

    private sealed class NoOpKeyboardHook : IGlobalKeyboardHookService
    {
        public event Action? TriggerPressed { add { } remove { } }
        public event Action? EmergencyStopPressed { add { } remove { } }
        public event Action? RecordTogglePressed { add { } remove { } }
        public event Action? RecordPausePressed { add { } remove { } }
        public event Action<KeyBinding>? CustomHotkeyPressed { add { } remove { } }
        public event Action<KeyBinding, bool, long>? PhysicalKeyEvent { add { } remove { } }
        public void Install() { }
        public void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey) { }
        public void UpdateRecordingHotkeys(KeyBinding? recordToggleHotkey, KeyBinding? recordPauseHotkey) { }
        public void UpdateCustomHotkeys(IEnumerable<KeyBinding> customHotkeys) { }
        public void StartCapture(Action<KeyBinding> onCaptured) { }
        public void CancelCapture() { }
        public void SetRecordingActive(bool isRecording) { }
        public void Dispose() { }
    }

    private sealed class NoOpMouseHook : IGlobalMouseHookService
    {
        public event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent { add { } remove { } }
        public event Action<int, int, long>? PhysicalMouseMoveEvent { add { } remove { } }
        public event Action<int, bool, int, int, long>? PhysicalMouseWheelEvent { add { } remove { } }
        public void SetRecordingActive(bool isRecording) { }
        public void SetTrackMouseMove(bool trackMove) { }
        public void StartPositionPick(Action<int, int> onPicked) { }
        public void CancelPositionPick() { }
        public void Dispose() { }
    }

    private sealed class NoOpWindowFocus : IWindowFocusService
    {
        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => true;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => null;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return null; }
    }

    private sealed class NoOpSound : ISoundFeedbackService
    {
        public void PlayStartCue() { }
        public void PlayStopCue() { }
        public void PlayEmergencyStopCue() { }
    }

    private sealed class NoOpAppDetection : IApplicationDetectionService
    {
        public event Action<DetectedAppInfo?>? ForegroundAppChanged { add { } remove { } }
        public DetectedAppInfo? CurrentExternalApp => null;
        public void Start() { }
        public void Stop() { }
        public DetectedAppInfo? RefreshNow() => null;
        public IReadOnlyList<DetectedAppInfo> GetRunningApplications() => Array.Empty<DetectedAppInfo>();
        public void Dispose() { }
    }
}
