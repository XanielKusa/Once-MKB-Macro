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
        var brushKey = item.Kind switch
        {
            FavouriteKind.SpamPreset => "KindKeyboardBgBrush",
            FavouriteKind.MousePreset => "KindMouseBgBrush",
            FavouriteKind.Macro => "KindMacroBgBrush",
            _ => "KindKeyBgBrush"
        };
        BadgeBorder.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, brushKey);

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
