using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using Xtray.Models;
using Xtray.Services;

namespace Xtray.ViewModels
{
    /// <summary>
    /// Coordinates search input, result selection, usage-ranked results, and launch execution for the launcher window.
    /// </summary>
    public sealed class MainViewModel : ViewModelBase
    {
        private readonly AppIndexerService _indexerService;
        private readonly SearchEngineService _searchEngine;
        private readonly StatsService _statsService;
        private readonly ExecutionService _executionService;
        private readonly AppConfig _config;

        private string _searchText = string.Empty;
        private SearchResultItem? _selectedResult;
        private int _selectedIndex = -1;
        private bool _isIndexing;
        private string _statusText = "Инициализация...";

        public MainViewModel(
            AppIndexerService indexerService,
            SearchEngineService searchEngine,
            StatsService statsService,
            ExecutionService executionService,
            AppConfig config)
        {
            _indexerService = indexerService;
            _searchEngine = searchEngine;
            _statsService = statsService;
            _executionService = executionService;
            _config = config;

            Results = new ObservableCollection<SearchResultItem>();
            _indexerService.IndexUpdated += OnIndexUpdated;

            RefreshResults();
        }

        public event Action? RequestHide;
        public event Action<string, string>? RequestNotification;

        public ObservableCollection<SearchResultItem> Results { get; }

        public string HotkeyHint => _config.LauncherHotkey;

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value ?? string.Empty))
                {
                    RefreshResults();
                    OnPropertyChanged(nameof(ShowEmptyState));
                    OnPropertyChanged(nameof(ShowDivider));
                }
            }
        }

        public SearchResultItem? SelectedResult
        {
            get => _selectedResult;
            set => SetProperty(ref _selectedResult, value);
        }

        public int SelectedIndex
        {
            get => _selectedIndex;
            set => SetProperty(ref _selectedIndex, value);
        }

        public bool HasResults => Results.Count > 0;

        public bool ShowEmptyState => !HasResults && !string.IsNullOrWhiteSpace(SearchText) && !IsIndexing;

        public bool ShowDivider => HasResults || ShowEmptyState;

        public bool IsIndexing
        {
            get => _isIndexing;
            private set
            {
                if (SetProperty(ref _isIndexing, value))
                {
                    OnPropertyChanged(nameof(ShowEmptyState));
                    OnPropertyChanged(nameof(ShowDivider));
                }
            }
        }

        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        public void MoveSelectionDown()
        {
            if (Results.Count == 0)
            {
                SelectedIndex = -1;
                SelectedResult = null;
                return;
            }

            int nextIndex = SelectedIndex < 0 ? 0 : (SelectedIndex + 1) % Results.Count;
            SelectedIndex = nextIndex;
            SelectedResult = Results[nextIndex];
        }

        public void MoveSelectionUp()
        {
            if (Results.Count == 0)
            {
                SelectedIndex = -1;
                SelectedResult = null;
                return;
            }

            int prevIndex = SelectedIndex <= 0 ? Results.Count - 1 : SelectedIndex - 1;
            SelectedIndex = prevIndex;
            SelectedResult = Results[prevIndex];
        }

        public void LaunchSelected()
        {
            SearchResultItem? target = SelectedResult ?? (Results.Count > 0 ? Results[0] : null);
            LaunchItem(target);
        }

        public async void LaunchItem(SearchResultItem? item)
        {
            if (item is null)
            {
                return;
            }

            RequestHide?.Invoke();
            _statsService.RecordLaunch(item.Entry.Id);

            (bool success, string? errorMessage) = await _executionService.ExecuteAsync(item.Entry);
            if (!success && !string.IsNullOrWhiteSpace(errorMessage))
            {
                RequestNotification?.Invoke("Ошибка запуска", errorMessage);
            }
        }

        public void ToggleHideItem(SearchResultItem? item)
        {
            if (item is null)
            {
                return;
            }

            int previousIndex = SelectedIndex;
            _statsService.SetHidden(item.Entry.Id, !item.IsHidden);
            RefreshResults();

            if (Results.Count > 0 && previousIndex >= 0)
            {
                int clamped = Math.Min(previousIndex, Results.Count - 1);
                SelectedIndex = clamped;
                SelectedResult = Results[clamped];
            }
        }

        public void ResetSearch()
        {
            _searchText = string.Empty;
            OnPropertyChanged(nameof(SearchText));
            RefreshResults();
        }

        public async Task ReindexAsync(bool notifyUser = false)
        {
            IsIndexing = true;
            StatusText = "Индексация приложений...";

            try
            {
                IReadOnlyList<AppEntry> entries = await _indexerService.ScanAsync();
                StatusText = $"Проиндексировано: {entries.Count}";

                if (notifyUser)
                {
                    RequestNotification?.Invoke("Xtray", $"Индексация завершена: найдено {entries.Count} элементов.");
                }
            }
            catch (Exception ex)
            {
                StatusText = "Ошибка индексации";
                RequestNotification?.Invoke("Ошибка индексации", ex.Message);
            }
            finally
            {
                IsIndexing = false;
                RefreshResults();
            }
        }

        private void RefreshResults()
        {
            IReadOnlyList<SearchResultItem> matches = _searchEngine.Search(
                SearchText,
                _indexerService.Entries,
                _config.MaxResults);

            Results.Clear();
            foreach (SearchResultItem item in matches)
            {
                Results.Add(item);
            }

            if (Results.Count > 0)
            {
                SelectedIndex = 0;
                SelectedResult = Results[0];
            }
            else
            {
                SelectedIndex = -1;
                SelectedResult = null;
            }

            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowDivider));
            UpdateStatusSummary();
        }

        private void UpdateStatusSummary()
        {
            if (IsIndexing)
            {
                StatusText = "Индексация приложений...";
                return;
            }

            int total = _indexerService.Entries.Count;
            StatusText = string.IsNullOrWhiteSpace(SearchText)
                ? $"Частые запуски • всего в индексе: {total}"
                : $"Найдено: {Results.Count} из {total}";
        }

        private void OnIndexUpdated(object? sender, EventArgs e)
        {
            Application? app = Application.Current;
            if (app is null)
            {
                return;
            }

            app.Dispatcher.BeginInvoke(new Action(RefreshResults));
        }
    }
}
