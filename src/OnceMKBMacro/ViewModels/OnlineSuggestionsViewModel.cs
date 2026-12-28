using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

/// <summary>
/// ViewModel for discovering online game references and optional configuration suggestions
/// with explicit verification disclaimers and source links.
/// </summary>
public sealed class OnlineSuggestionsViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IOnlinePresetSuggestionService _suggestionService;
    private CancellationTokenSource? _cts;

    private string _gameQuery;
    private bool _isLoading;
    private string? _errorMessage;
    private string _disclaimerBanner = OnlinePresetSuggestionService.StandardDisclaimerBanner;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<OnlinePresetSuggestion>? ApplyConfirmedRequested;

    public ObservableCollection<OnlinePresetSuggestion> Suggestions { get; } = new();

    public RelayCommand SearchCommand { get; }
    public RelayCommand<string> OpenSourceUrlCommand { get; }
    public RelayCommand<OnlinePresetSuggestion> RequestApplySuggestionCommand { get; }

    public OnlineSuggestionsViewModel(
        IOnlinePresetSuggestionService suggestionService,
        string initialGameName)
    {
        _suggestionService = suggestionService ?? throw new ArgumentNullException(nameof(suggestionService));
        _gameQuery = initialGameName ?? string.Empty;

        SearchCommand = new RelayCommand(() => _ = LoadSuggestionsAsync());
        OpenSourceUrlCommand = new RelayCommand<string>(OpenUrl);
        RequestApplySuggestionCommand = new RelayCommand<OnlinePresetSuggestion>(s =>
        {
            if (s is not null && s.HasApplicablePreset)
            {
                ApplyConfirmedRequested?.Invoke(s);
            }
        });
    }

    public string GameQuery
    {
        get => _gameQuery;
        set => SetField(ref _gameQuery, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetField(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(HasSuggestions));
            }
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetField(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public string DisclaimerBanner
    {
        get => _disclaimerBanner;
        private set => SetField(ref _disclaimerBanner, value);
    }

    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);
    public bool HasSuggestions => !IsLoading && Suggestions.Count > 0;
    public bool IsEmpty => !IsLoading && !HasError && Suggestions.Count == 0;

    public async Task LoadSuggestionsAsync()
    {
        if (_disposed || string.IsNullOrWhiteSpace(_gameQuery))
        {
            return;
        }

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        IsLoading = true;
        ErrorMessage = null;
        Suggestions.Clear();

        try
        {
            var response = await _suggestionService.GetSuggestionsAsync(_gameQuery.Trim(), token);
            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            DisclaimerBanner = response.DisclaimerBanner;
            if (!response.Succeeded)
            {
                ErrorMessage = response.ErrorMessage;
                return;
            }

            foreach (var item in response.Suggestions)
            {
                Suggestions.Add(item);
            }

            OnPropertyChanged(nameof(HasSuggestions));
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (OperationCanceledException)
        {
            // Cancelled by newer search or close.
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasSuggestions));
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    private static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch failures.
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
