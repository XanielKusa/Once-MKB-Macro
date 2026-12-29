using System.Windows;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        Closed += OnSettingsWindowClosed;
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
