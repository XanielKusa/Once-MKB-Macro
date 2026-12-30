using System.ComponentModel;
using System.Windows;
using OnceMKBMacro.Models;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class ImportFromGeneralWindow : Window
{
    private sealed class SelectablePresetRow : INotifyPropertyChanged
    {
        private bool _isSelected = true;
        private readonly Action _onChanged;

        public FavouriteItem Item { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                    _onChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public SelectablePresetRow(FavouriteItem item, Action onChanged)
        {
            Item = item;
            _onChanged = onChanged;
        }
    }

    private readonly List<SelectablePresetRow> _rows;

    public IReadOnlyList<string> SelectedFavouriteIds { get; private set; } = Array.Empty<string>();
    public bool MoveFromGeneral { get; private set; }

    public ImportFromGeneralWindow(string targetProfileName, IReadOnlyList<FavouriteItem> generalFavourites)
    {
        InitializeComponent();
        SubtitleText.Text = $"Copy or move saved presets & linked macros into \"{targetProfileName}\"";

        _rows = (generalFavourites ?? Array.Empty<FavouriteItem>())
            .Select(f => new SelectablePresetRow(f, UpdateSelectionSummary))
            .ToList();

        if (_rows.Count == 0)
        {
            PresetsScroll.Visibility = Visibility.Collapsed;
            EmptyStateCard.Visibility = Visibility.Visible;
        }
        else
        {
            PresetsList.ItemsSource = _rows;
        }

        UpdateSelectionSummary();
    }

    private void UpdateSelectionSummary()
    {
        var count = _rows.Count(r => r.IsSelected);
        SelectionCountText.Text = _rows.Count == 0
            ? "0 presets available"
            : $"{count} of {_rows.Count} selected";
        CopyButton.IsEnabled = count > 0;
        MoveButton.IsEnabled = count > 0;
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
        {
            row.IsSelected = true;
        }
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
        {
            row.IsSelected = false;
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        SelectedFavouriteIds = _rows.Where(r => r.IsSelected).Select(r => r.Item.Id).ToList();
        MoveFromGeneral = false;
        DialogResult = true;
    }

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        SelectedFavouriteIds = _rows.Where(r => r.IsSelected).Select(r => r.Item.Id).ToList();
        MoveFromGeneral = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
