using System.Windows;
using Microsoft.Win32;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class CreateEditProfileWindow : Window
{
    private readonly ProfileEditorViewModel _viewModel;

    public ProfileIconInfo ChosenIcon { get; private set; } = new();
    public bool AcceptedLinkExisting { get; private set; }
    public bool CopyFromGeneral => _viewModel.CopyFromGeneral;

    public CreateEditProfileWindow(ProfileEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        Closed += (_, _) => _viewModel.Dispose();
    }

    private void BrowseIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Custom Game or App Icon",
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.ico;*.bmp)|*.png;*.jpg;*.jpeg;*.ico;*.bmp|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.ImportCustomImage(dialog.FileName);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.ValidateBeforeAccept())
        {
            return;
        }

        if (_viewModel.IsLinkExistingMode)
        {
            AcceptedLinkExisting = true;
            DialogResult = true;
            return;
        }

        var (ok, icon) = await _viewModel.PrepareChosenIconAsync();
        if (!ok)
        {
            return;
        }

        ChosenIcon = icon;
        AcceptedLinkExisting = false;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
