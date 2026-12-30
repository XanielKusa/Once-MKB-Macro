using System.Windows;
using System.Windows.Controls;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class ManageProfilesWindow : Window
{
    private readonly MainViewModel _viewModel;
    private IReadOnlyList<SavedProfileOverviewItem> _allProfiles = Array.Empty<SavedProfileOverviewItem>();

    public ManageProfilesWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        RefreshList();
    }

    private void RefreshList()
    {
        _allProfiles = _viewModel.GetAllSavedProfilesOverview();
        CountSummaryText.Text = _viewModel.SavedFocusedProfilesSummary;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = FilterTextBox.Text?.Trim() ?? string.Empty;
        FilterPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;

        var filtered = string.IsNullOrEmpty(query)
            ? _allProfiles
            : _allProfiles
                .Where(p => p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            p.LinkedPlatformsSummary.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();

        ProfilesList.ItemsSource = filtered;

        if (filtered.Count == 0)
        {
            ProfilesScroll.Visibility = Visibility.Collapsed;
            EmptyStateCard.Visibility = Visibility.Visible;
            if (_allProfiles.Count == 0)
            {
                EmptyTitleText.Text = "No saved focused app profiles";
                EmptySubtitleText.Text = "Create a profile in Focused Apps to keep game-specific keyboard, mouse, and macro setups.";
            }
            else
            {
                EmptyTitleText.Text = "No matching profiles";
                EmptySubtitleText.Text = $"No saved profiles match \"{query}\".";
            }
        }
        else
        {
            EmptyStateCard.Visibility = Visibility.Collapsed;
            ProfilesScroll.Visibility = Visibility.Visible;
        }
    }

    private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void OpenProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SavedProfileOverviewItem item })
        {
            _viewModel.SelectProfileById(item.ProfileId);
            Close();
        }
    }

    private void RemoveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SavedProfileOverviewItem item })
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Remove the saved profile \"{item.Name}\"?\n\nThis permanently deletes its keyboard, mouse, macro, and favourite settings along with all app/platform links.",
            "Remove Saved Profile",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _viewModel.DeleteProfileById(item.ProfileId);
        RefreshList();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
