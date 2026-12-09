using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

/// <summary>
/// ViewModel backing the dynamic GitHub-powered Changelog window.
/// </summary>
public sealed class ChangelogViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IChangelogService _changelogService;
    private CancellationTokenSource? _activeFetchCts;

    private bool _isLoading;
    private string? _errorMessage;
    private bool _hasLoadedOnce;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ChangelogViewModel(IChangelogService changelogService)
    {
        _changelogService = changelogService ?? throw new ArgumentNullException(nameof(changelogService));

        Releases = new ObservableCollection<ChangelogRelease>();
        RefreshCommand = new RelayCommand(() => _ = LoadAsync());
        OpenGitHubReleasesCommand = new RelayCommand(() => OpenUrl(_changelogService.ReleasesWebUrl));
        OpenReleaseUrlCommand = new RelayCommand<string>(url => OpenUrl(string.IsNullOrWhiteSpace(url) ? _changelogService.ReleasesWebUrl : url));
    }

    public ObservableCollection<ChangelogRelease> Releases { get; }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenGitHubReleasesCommand { get; }
    public RelayCommand<string> OpenReleaseUrlCommand { get; }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetField(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(HasReleases));
                OnPropertyChanged(nameof(StatusSummary));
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
                OnPropertyChanged(nameof(HasReleases));
                OnPropertyChanged(nameof(StatusSummary));
            }
        }
    }

    public bool HasError => !IsLoading && !string.IsNullOrWhiteSpace(_errorMessage);
    public bool IsEmpty => !IsLoading && !HasError && _hasLoadedOnce && Releases.Count == 0;
    public bool HasReleases => !IsLoading && !HasError && Releases.Count > 0;

    public string StatusSummary
    {
        get
        {
            if (IsLoading) return "Checking GitHub Releases…";
            if (HasError) return "Unable to reach GitHub";
            if (Releases.Count == 0) return "No releases published yet";
            return Releases.Count == 1 ? "1 release loaded from GitHub" : $"{Releases.Count} releases loaded from GitHub";
        }
    }

    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }

        _activeFetchCts?.Cancel();
        _activeFetchCts?.Dispose();
        _activeFetchCts = new CancellationTokenSource();
        var token = _activeFetchCts.Token;

        ErrorMessage = null;
        IsLoading = true;

        try
        {
            var result = await _changelogService.FetchReleasesAsync(token);
            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            _hasLoadedOnce = true;

            if (!result.IsSuccess)
            {
                Releases.Clear();
                ErrorMessage = result.ErrorMessage ?? "Failed to load changelog from GitHub.";
                return;
            }

            Releases.Clear();
            foreach (var release in result.Releases)
            {
                Releases.Add(release);
            }

            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasReleases));
            OnPropertyChanged(nameof(StatusSummary));
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer refresh or window close.
        }
        finally
        {
            if (!token.IsCancellationRequested && !_disposed)
            {
                IsLoading = false;
            }
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            ErrorMessage = $"Open in browser: {url}";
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
        _activeFetchCts?.Cancel();
        _activeFetchCts?.Dispose();
        _activeFetchCts = null;
    }
}
