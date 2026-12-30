using System.Windows;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class SettingsWindow : Window
{
    private ChangelogWindow? _changelogWindow;

    public SettingsWindow()
    {
        InitializeComponent();
        Closed += OnSettingsWindowClosed;
    }

    private void CreateFromBase_Click(object sender, RoutedEventArgs e)
    {
        OpenCustomThemeEditor(CustomThemeEditorMode.CustomizeFromBase, editingTheme: null);
    }

    private void CreateFromAi_Click(object sender, RoutedEventArgs e)
    {
        OpenCustomThemeEditor(CustomThemeEditorMode.AiGenerator, editingTheme: null);
    }

    private void EditCustomTheme_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.SelectedTheme is null || vm.SelectedTheme.IsBuiltIn)
        {
            return;
        }

        var initialMode = vm.SelectedTheme.IsAiImported
            ? CustomThemeEditorMode.AiGenerator
            : CustomThemeEditorMode.CustomizeFromBase;

        OpenCustomThemeEditor(initialMode, vm.SelectedTheme);
    }

    private void DeleteCustomTheme_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.SelectedTheme is null || vm.SelectedTheme.IsBuiltIn)
        {
            return;
        }

        var name = vm.SelectedTheme.Name;
        var confirm = MessageBox.Show(
            this,
            $"Delete the custom theme \"{name}\"? The app will revert to Night Mode.",
            "Delete Custom Theme",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm == MessageBoxResult.Yes)
        {
            vm.DeleteSelectedCustomTheme();
        }
    }

    private void OpenCustomThemeEditor(CustomThemeEditorMode mode, ThemeDefinition? editingTheme)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        var editorVm = new CustomThemeViewModel(
            vm.ThemeServiceInstance,
            vm.AvailableThemes,
            initialMode: mode,
            editingTheme: editingTheme,
            previewLiveCallback: vm.PreviewTheme,
            revertLivePreviewCallback: vm.RestoreActiveTheme);

        var window = new CustomThemeWindow(editorVm) { Owner = this };
        if (window.ShowDialog() == true && window.SavedTheme is not null)
        {
            vm.SaveCustomTheme(window.SavedTheme, activate: true);
        }
    }

    private void OpenManageProfiles_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        var window = new ManageProfilesWindow(vm) { Owner = this };
        window.ShowDialog();
    }

    private void OpenChangelog_Click(object sender, RoutedEventArgs e)
    {
        if (_changelogWindow is { IsLoaded: true })
        {
            if (_changelogWindow.WindowState == WindowState.Minimized)
            {
                _changelogWindow.WindowState = WindowState.Normal;
            }

            _changelogWindow.Activate();
            return;
        }

        _changelogWindow = new ChangelogWindow { Owner = this };
        _changelogWindow.Closed += (_, _) => _changelogWindow = null;
        _changelogWindow.Show();
    }

    private void RelaunchAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.IsAdministrator)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            "Relaunch Once MKB Macro as Administrator?\n\nThis allows macros to work in games running with elevated privileges (Windows UIPI). Active macros and recordings will be stopped and settings saved before restarting.",
            "Relaunch as Administrator",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        vm.PrepareForRelaunch();

        if (AdminHelper.TryRelaunchAsAdministrator(out var errorMessage))
        {
            Application.Current?.Shutdown();
            return;
        }

        if (!string.IsNullOrWhiteSpace(errorMessage))
        {
            MessageBox.Show(
                this,
                $"Could not relaunch as Administrator:\n{errorMessage}",
                "Elevation Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnSettingsWindowClosed(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel vm && (vm.IsCapturingTrigger || vm.IsCapturingEmergencyStop))
        {
            vm.CancelCaptureCommand.Execute(null);
        }
    }
}
