using System.Windows;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class ChangelogWindow : Window
{
    private readonly ChangelogViewModel _viewModel;

    public ChangelogWindow()
    {
        InitializeComponent();

        _viewModel = new ChangelogViewModel(new ChangelogService());
        DataContext = _viewModel;

        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.LoadAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        Loaded -= OnWindowLoaded;
        Closed -= OnWindowClosed;
        _viewModel.Dispose();
    }
}
