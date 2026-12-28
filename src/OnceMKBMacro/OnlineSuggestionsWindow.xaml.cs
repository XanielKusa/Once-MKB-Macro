using System.Windows;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class OnlineSuggestionsWindow : Window
{
    private readonly OnlineSuggestionsViewModel _viewModel;
    private readonly Action<OnlinePresetSuggestion> _onApplySuggestion;

    public OnlineSuggestionsWindow(
        OnlineSuggestionsViewModel viewModel,
        Action<OnlinePresetSuggestion> onApplySuggestion)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _onApplySuggestion = onApplySuggestion ?? throw new ArgumentNullException(nameof(onApplySuggestion));
        DataContext = _viewModel;

        _viewModel.ApplyConfirmedRequested += OnApplyRequested;
        Loaded += async (_, _) => await _viewModel.LoadSuggestionsAsync();
        Closed += (_, _) =>
        {
            _viewModel.ApplyConfirmedRequested -= OnApplyRequested;
            _viewModel.Dispose();
        };
    }

    private void OnApplyRequested(OnlinePresetSuggestion suggestion)
    {
        var result = MessageBox.Show(
            this,
            $"Apply settings from \"{suggestion.Title}\" to the active profile?\n\n{suggestion.Disclaimer}\n\nThis will overwrite the current keyboard/mouse interval fields on the active profile.",
            "Confirm Apply Suggestion",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            _onApplySuggestion(suggestion);
            Close();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
