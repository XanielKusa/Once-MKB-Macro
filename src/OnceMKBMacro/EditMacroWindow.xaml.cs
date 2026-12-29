using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class EditMacroWindow : Window
{
    private static readonly Regex DigitsOnlyRegex = new("^[0-9]+$", RegexOptions.Compiled);
    private static readonly Regex SignedDigitsRegex = new("^[0-9-]+$", RegexOptions.Compiled);
    private readonly EditMacroViewModel _viewModel;

    public List<MacroEvent> EditedEvents { get; private set; } = new();

    public EditMacroWindow(EditMacroViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        Closed += (_, _) => _viewModel.Dispose();
    }

    private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !DigitsOnlyRegex.IsMatch(e.Text);
    }

    private void SignedNumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !SignedDigitsRegex.IsMatch(e.Text);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var (isValid, events, _) = _viewModel.ValidateAndBuildEvents();
        if (!isValid)
        {
            return;
        }

        EditedEvents = events;
        DialogResult = true;
    }
}
