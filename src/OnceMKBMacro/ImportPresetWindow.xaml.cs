using System.Windows;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class ImportPresetWindow : Window
{
    private readonly ImportPresetViewModel _viewModel;

    public GameProfile? ImportedProfile { get; private set; }
    public bool LinkToDetectedApp => _viewModel.LinkToDetectedApp;
    public string? WindowTitleRule => _viewModel.WindowTitleRule;

    public ImportPresetWindow(ImportPresetViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
    }

    private void ImportAndSave_Click(object sender, RoutedEventArgs e)
    {
        var profile = _viewModel.FinalizeProfileForImport(isSessionOnly: false);
        if (profile is null)
        {
            return;
        }

        ImportedProfile = profile;
        DialogResult = true;
    }

    private void ImportSessionOnly_Click(object sender, RoutedEventArgs e)
    {
        var profile = _viewModel.FinalizeProfileForImport(isSessionOnly: true);
        if (profile is null)
        {
            return;
        }

        ImportedProfile = profile;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
