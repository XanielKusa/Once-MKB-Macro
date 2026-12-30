using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class CustomThemeWindow : Window
{
    private readonly CustomThemeViewModel _viewModel;
    private bool _saved;

    public ThemeDefinition? SavedTheme { get; private set; }

    public CustomThemeWindow(CustomThemeViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = _viewModel;
        Closing += OnWindowClosing;
    }

    private void SlotRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: EditableColorSlot slot })
        {
            _viewModel.SelectedSlot = slot;
        }
    }

    private void SlotHex_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: EditableColorSlot slot })
        {
            _viewModel.SelectedSlot = slot;
        }
    }

    private void CopyPrompt_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_viewModel.AiPromptText);
            _viewModel.PromptCopiedRecently = true;

            MessageBox.Show(
                this,
                "The AI theme generation prompt has been copied to your clipboard.\n\nPaste it into your AI assistant, replace the [DESCRIBE YOUR DESIRED THEME HERE] section with your desired movie, game, or app aesthetic, then paste the returned color list into Step 2.",
                "Prompt Copied to Clipboard",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Could not copy to clipboard: {ex.Message}",
                "Clipboard Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var theme = _viewModel.TryBuildFinalTheme();
        if (theme is null)
        {
            return;
        }

        SavedTheme = theme;
        _saved = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_saved)
        {
            _viewModel.RevertLivePreviewIfActive();
        }
    }
}
