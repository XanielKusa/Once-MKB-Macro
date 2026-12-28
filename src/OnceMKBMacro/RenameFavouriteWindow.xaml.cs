using System.Windows;
using System.Windows.Media;
using OnceMKBMacro.Models;

namespace OnceMKBMacro;

public partial class RenameFavouriteWindow : Window
{
    public string NewName { get; private set; } = string.Empty;

    public RenameFavouriteWindow(FavouriteItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        InitializeComponent();

        BadgeText.Text = item.KindBadge;
        BadgeBorder.Background = new SolidColorBrush(item.Kind switch
        {
            FavouriteKind.SpamPreset => Color.FromRgb(0x11, 0x5E, 0x59),
            FavouriteKind.MousePreset => Color.FromRgb(0xB4, 0x53, 0x09),
            FavouriteKind.Macro => Color.FromRgb(0x6D, 0x28, 0xD9),
            _ => Color.FromRgb(0x1E, 0x3A, 0x8A)
        });

        NameTextBox.Text = item.Name;
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var trimmed = NameTextBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ErrorText.Text = "Preset name cannot be empty.";
            ErrorText.Visibility = Visibility.Visible;
            NameTextBox.Focus();
            return;
        }

        NewName = trimmed;
        DialogResult = true;
    }
}
