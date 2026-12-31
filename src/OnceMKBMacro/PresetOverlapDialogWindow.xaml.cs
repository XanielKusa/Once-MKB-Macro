using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OnceMKBMacro.Models;

namespace OnceMKBMacro;

public partial class PresetOverlapDialogWindow : Window
{
    public PresetOverlapChoice? SelectedChoice { get; private set; }

    public PresetOverlapDialogWindow(PresetOverlapConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        InitializeComponent();

        ContextText.Text = conflict.ContextDescription;

        var labelPrefix = conflict.OverlappingInputLabels.Count == 1
            ? "Overlapping input"
            : "Overlapping inputs";
        OverlapSummaryText.Text = $"{labelPrefix}: {string.Join(", ", conflict.OverlappingInputLabels)}";

        foreach (var existing in conflict.ExistingPresets)
        {
            ExistingPresetsPanel.Children.Add(BuildPresetCard(existing));
        }

        IncomingPresetPanel.Children.Add(BuildPresetCard(conflict.IncomingPreset));

        KeepExistingButton.Content = conflict.ExistingPresets.Count == 1
            ? $"Keep \"{TruncateName(conflict.ExistingPresets[0].Name)}\""
            : $"Keep Existing ({conflict.ExistingPresets.Count})";

        KeepIncomingButton.Content = $"Keep \"{TruncateName(conflict.IncomingPreset.Name)}\"";
    }

    private Border BuildPresetCard(FavouriteItem item)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 5)
        };
        card.SetResourceReference(Border.BackgroundProperty, "SubtleBgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftStack = new StackPanel();
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var badge = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var brushKey = item.Kind switch
        {
            FavouriteKind.SpamPreset => "KindKeyboardBgBrush",
            FavouriteKind.MousePreset => "KindMouseBgBrush",
            FavouriteKind.Macro => "KindMacroBgBrush",
            _ => "KindKeyBgBrush"
        };
        badge.SetResourceReference(Border.BackgroundProperty, brushKey);

        var badgeText = new TextBlock
        {
            Text = item.KindBadge,
            FontSize = 9,
            FontWeight = FontWeights.Bold
        };
        badgeText.SetResourceReference(TextBlock.ForegroundProperty, "OnAccentTextBrush");
        badge.Child = badgeText;
        topRow.Children.Add(badge);

        var nameText = new TextBlock
        {
            Text = item.Name,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        nameText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
        topRow.Children.Add(nameText);

        leftStack.Children.Add(topRow);

        var summaryText = new TextBlock
        {
            Text = item.Summary,
            FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        summaryText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
        leftStack.Children.Add(summaryText);

        Grid.SetColumn(leftStack, 0);
        grid.Children.Add(leftStack);

        var triggerBadge = new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 3, 7, 3),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        triggerBadge.SetResourceReference(Border.BackgroundProperty, "KeycapBgBrush");
        triggerBadge.SetResourceReference(Border.BorderBrushProperty, "StrongBorderBrush");

        var triggerText = new TextBlock
        {
            Text = item.TriggerBadgeText,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        triggerText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
        triggerBadge.Child = triggerText;

        Grid.SetColumn(triggerBadge, 1);
        grid.Children.Add(triggerBadge);

        card.Child = grid;
        return card;
    }

    private static string TruncateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Preset";
        }

        return name.Length <= 22 ? name : name[..21] + "…";
    }

    private void KeepExisting_Click(object sender, RoutedEventArgs e)
    {
        SelectedChoice = PresetOverlapChoice.KeepExisting;
        DialogResult = true;
    }

    private void KeepIncoming_Click(object sender, RoutedEventArgs e)
    {
        SelectedChoice = PresetOverlapChoice.KeepIncoming;
        DialogResult = true;
    }

    private void KeepNone_Click(object sender, RoutedEventArgs e)
    {
        SelectedChoice = PresetOverlapChoice.KeepNone;
        DialogResult = true;
    }
}
