using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Xtray.Models;
using Xtray.Services;

namespace Xtray.ViewModels
{
    /// <summary>
    /// Represents a clickable tab chip in the launcher's horizontal profile strip.
    /// </summary>
    public sealed class ProfileTabViewModel : ViewModelBase
    {
        private bool _isActive;

        public ProfileTabViewModel(string id, string name, bool isBase, bool isActive)
        {
            Id = id;
            Name = name;
            IsBase = isBase;
            _isActive = isActive;
        }

        public string Id { get; }
        public string Name { get; }
        public bool IsBase { get; }

        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }
    }

    /// <summary>
    /// Coordinates search input, profile gallery navigation, result selection, usage-ranked results, and launch execution for the launcher window.
    /// </summary>
    public sealed class MainViewModel : ViewModelBase
    {
        private readonly AppIndexerService _indexerService;
        private readonly SearchEngineService _searchEngine;
        private readonly StatsService _statsService;
        private readonly ExecutionService _executionService;
        private readonly ProfileService _profileService;
        private readonly AppConfig _config;

        private IReadOnlyList<LauncherProfile> _orderedProfiles = Array.Empty<LauncherProfile>();
        private ProfileTabViewModel _baseProfileDot = new ProfileTabViewModel(LauncherProfile.BaseProfileId, "Базовый", isBase: true, isActive: true);
        private int _activeProfileIndex;
        private int _activeProfileTotalCount;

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
            ProfileService profileService,
            AppConfig config)
        {
            _indexerService = indexerService;
            _searchEngine = searchEngine;
            _statsService = statsService;
            _executionService = executionService;
            _profileService = profileService;
            _config = config;

            Results = new ObservableCollection<SearchResultItem>();
            ProfileTabs = new ObservableCollection<ProfileTabViewModel>();
            LeftProfileDots = new ObservableCollection<ProfileTabViewModel>();
            RightProfileDots = new ObservableCollection<ProfileTabViewModel>();
            _indexerService.IndexUpdated += OnIndexUpdated;

            RefreshProfiles(resetToBase: true);
        }

        public event Action? RequestHide;
        public event Action? RequestOpenSettings;
        public event Action<string, string>? RequestNotification;

        public ObservableCollection<SearchResultItem> Results { get; }

        public ObservableCollection<ProfileTabViewModel> ProfileTabs { get; }

        public ObservableCollection<ProfileTabViewModel> LeftProfileDots { get; }

        public ObservableCollection<ProfileTabViewModel> RightProfileDots { get; }

        public ProfileTabViewModel BaseProfileDot
        {
            get => _baseProfileDot;
            private set => SetProperty(ref _baseProfileDot, value);
        }

        private LauncherProfile ActiveProfile
        {
            get
            {
                if (_orderedProfiles.Count == 0)
                {
                    return new LauncherProfile
                    {
                        Id = LauncherProfile.BaseProfileId,
                        Name = "Базовый",
                        IsBase = true
                    };
                }

                int clamped = Math.Clamp(_activeProfileIndex, 0, _orderedProfiles.Count - 1);
                return _orderedProfiles[clamped];
            }
        }

        public bool HasCustomProfiles => _orderedProfiles.Count > 1;

        public bool IsBaseProfileActive => ActiveProfile.IsBase;

        public string ActiveProfileName => ActiveProfile.Name;

        public string SearchPlaceholder => IsBaseProfileActive
            ? "Поиск приложений и системных команд..."
            : $"Поиск в профиле «{ActiveProfileName}»...";

        public string FooterShortcutsHint => HasCustomProfiles
            ? "↑↓ навигация  •  Ctrl+←→ профиль  •  Enter запуск  •  Esc скрыть"
            : "↑↓ навигация  •  Enter запуск  •  Esc скрыть";

        public string EmptyStateText => IsBaseProfileActive || !string.IsNullOrWhiteSpace(SearchText)
            ? "Ничего не найдено"
            : $"В профиле «{ActiveProfileName}» пока нет приложений.\nДобавьте их в настройках.";

        public string HotkeyHint => _config.LauncherHotkey;

        public double WindowWidth => _config.Appearance.WindowWidth;

        public double ListMaxHeight => _config.Appearance.ListMaxHeight;

        private double ListScale => _config.Appearance.ListScalePercent / 100.0;

        public double ListFontSize => Math.Round(14.5 * ListScale * 2.0) / 2.0;

        public double ListSubtitleFontSize => Math.Round(11.5 * ListScale * 2.0) / 2.0;

        public double ListIconSize => Math.Round(32.0 * ListScale);

        public double SelectionIndicatorHeight => Math.Round(Math.Clamp(22.0 * ListScale, 16.0, 34.0));

        public CornerRadius WindowCornerRadius => new CornerRadius(_config.Appearance.WindowCornerRadius);

        public CornerRadius FooterCornerRadius => new CornerRadius(
            0,
            0,
            _config.Appearance.WindowCornerRadius,
            _config.Appearance.WindowCornerRadius);

        public CornerRadius ItemCornerRadius => new CornerRadius(Math.Min(_config.Appearance.WindowCornerRadius, 4.0));

        public Brush CardBackgroundBrush
        {
            get
            {
                byte alpha = (byte)Math.Round(Math.Clamp(_config.Appearance.BackgroundOpacity, 0.50, 1.0) * 255.0);
                var brush = new SolidColorBrush(Color.FromArgb(alpha, 30, 30, 30));
                brush.Freeze();
                return brush;
            }
        }

        public Brush FooterBackgroundBrush
        {
            get
            {
                double footerOpacity = Math.Max(0.4, _config.Appearance.BackgroundOpacity * 0.85);
                byte alpha = (byte)Math.Round(Math.Clamp(footerOpacity, 0.40, 1.0) * 255.0);
                var brush = new SolidColorBrush(Color.FromArgb(alpha, 22, 22, 22));
                brush.Freeze();
                return brush;
            }
        }

        public bool EnableWaveAnimation => _config.Appearance.EnableWaveAnimation;

        public Thickness SelectionIndicatorMargin => EnableWaveAnimation
            ? new Thickness(13, 0, 0, 0)
            : new Thickness(10, 0, 0, 0);

        public void OpenSettings() => RequestOpenSettings?.Invoke();

        public void RefreshAppearance()
        {
            OnPropertyChanged(nameof(HotkeyHint));
            OnPropertyChanged(nameof(WindowWidth));
            OnPropertyChanged(nameof(ListMaxHeight));
            OnPropertyChanged(nameof(ListFontSize));
            OnPropertyChanged(nameof(ListSubtitleFontSize));
            OnPropertyChanged(nameof(ListIconSize));
            OnPropertyChanged(nameof(SelectionIndicatorHeight));
            OnPropertyChanged(nameof(WindowCornerRadius));
            OnPropertyChanged(nameof(FooterCornerRadius));
            OnPropertyChanged(nameof(ItemCornerRadius));
            OnPropertyChanged(nameof(CardBackgroundBrush));
            OnPropertyChanged(nameof(FooterBackgroundBrush));
            OnPropertyChanged(nameof(EnableWaveAnimation));
            OnPropertyChanged(nameof(SelectionIndicatorMargin));
            RefreshResults();
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value ?? string.Empty))
                {
                    RefreshResults();
                    OnPropertyChanged(nameof(ShowEmptyState));
                    OnPropertyChanged(nameof(ShowGalleryArea));
                    OnPropertyChanged(nameof(ShowDivider));
                    OnPropertyChanged(nameof(EmptyStateText));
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

        public bool ShowEmptyState => !HasResults && !IsIndexing && (!IsBaseProfileActive || !string.IsNullOrWhiteSpace(SearchText));

        public bool ShowGalleryArea => HasResults || ShowEmptyState;

        public bool ShowDivider => HasResults || ShowEmptyState;

        public bool IsIndexing
        {
            get => _isIndexing;
            private set
            {
                if (SetProperty(ref _isIndexing, value))
                {
                    OnPropertyChanged(nameof(ShowEmptyState));
                    OnPropertyChanged(nameof(ShowGalleryArea));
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

            if (item.Entry.EntryType == AppEntryType.SystemAction &&
                string.Equals(item.Entry.SystemActionKey, "xtray_settings", StringComparison.OrdinalIgnoreCase))
            {
                RequestHide?.Invoke();
                RequestOpenSettings?.Invoke();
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
            if (item is null || !IsBaseProfileActive)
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

        public void RefreshProfiles(bool resetToBase = true)
        {
            string? previousProfileId = _orderedProfiles.Count > 0 ? ActiveProfile.Id : null;

            _profileService.ClearCache();
            _orderedProfiles = _profileService.GetOrderedProfiles();

            int targetIndex = _profileService.GetBaseProfileIndex(_orderedProfiles);
            if (!resetToBase && !string.IsNullOrWhiteSpace(previousProfileId))
            {
                for (int i = 0; i < _orderedProfiles.Count; i++)
                {
                    if (string.Equals(_orderedProfiles[i].Id, previousProfileId, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }

            _activeProfileIndex = Math.Clamp(targetIndex, 0, Math.Max(0, _orderedProfiles.Count - 1));

            ProfileTabs.Clear();
            LeftProfileDots.Clear();
            RightProfileDots.Clear();

            int baseIndex = _profileService.GetBaseProfileIndex(_orderedProfiles);
            for (int i = 0; i < _orderedProfiles.Count; i++)
            {
                LauncherProfile profile = _orderedProfiles[i];
                var tab = new ProfileTabViewModel(
                    profile.Id,
                    profile.Name,
                    profile.IsBase,
                    i == _activeProfileIndex);

                ProfileTabs.Add(tab);

                if (i < baseIndex)
                {
                    LeftProfileDots.Add(tab);
                }
                else if (i == baseIndex)
                {
                    BaseProfileDot = tab;
                }
                else
                {
                    RightProfileDots.Add(tab);
                }
            }

            NotifyProfileStateChanged();
            RefreshResults();
        }

        public void ResetToBaseProfile()
        {
            int baseIndex = _profileService.GetBaseProfileIndex(_orderedProfiles);
            if (_activeProfileIndex == baseIndex)
            {
                return;
            }

            _activeProfileIndex = baseIndex;
            UpdateActiveProfileTabs();
            NotifyProfileStateChanged();
        }

        public bool TrySwitchProfileByOffset(int delta, out int direction)
        {
            direction = 0;
            if (!HasCustomProfiles || delta == 0)
            {
                return false;
            }

            int targetIndex = _activeProfileIndex + Math.Sign(delta);
            if (targetIndex < 0 || targetIndex >= _orderedProfiles.Count)
            {
                return false;
            }

            direction = Math.Sign(delta);
            SwitchToProfileIndex(targetIndex);
            return true;
        }

        public bool TrySwitchToProfile(string? profileId, out int direction)
        {
            direction = 0;
            if (!HasCustomProfiles || string.IsNullOrWhiteSpace(profileId))
            {
                return false;
            }

            int targetIndex = -1;
            for (int i = 0; i < _orderedProfiles.Count; i++)
            {
                if (string.Equals(_orderedProfiles[i].Id, profileId, StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0 || targetIndex == _activeProfileIndex)
            {
                return false;
            }

            direction = targetIndex > _activeProfileIndex ? 1 : -1;
            SwitchToProfileIndex(targetIndex);
            return true;
        }

        private void SwitchToProfileIndex(int targetIndex)
        {
            _activeProfileIndex = targetIndex;
            UpdateActiveProfileTabs();

            _searchText = string.Empty;
            OnPropertyChanged(nameof(SearchText));
            NotifyProfileStateChanged();
            RefreshResults();
        }

        private void UpdateActiveProfileTabs()
        {
            for (int i = 0; i < ProfileTabs.Count; i++)
            {
                ProfileTabs[i].IsActive = i == _activeProfileIndex;
            }
        }

        private void NotifyProfileStateChanged()
        {
            OnPropertyChanged(nameof(HasCustomProfiles));
            OnPropertyChanged(nameof(IsBaseProfileActive));
            OnPropertyChanged(nameof(ActiveProfileName));
            OnPropertyChanged(nameof(SearchPlaceholder));
            OnPropertyChanged(nameof(FooterShortcutsHint));
            OnPropertyChanged(nameof(EmptyStateText));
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
            IReadOnlyList<AppEntry> activeEntries = _profileService.ResolveEntriesForProfile(
                ActiveProfile,
                _indexerService.Entries);
            _activeProfileTotalCount = activeEntries.Count;

            bool preserveOrder = !IsBaseProfileActive && (ActiveProfile.Config?.UseCustomOrder == true);

            IReadOnlyList<SearchResultItem> matches = _searchEngine.Search(
                SearchText,
                activeEntries,
                maxResults: null,
                includeHiddenInSearch: _config.Features.ShowHiddenInSearch,
                ignoreHidden: !IsBaseProfileActive,
                preserveOrder: preserveOrder);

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
            OnPropertyChanged(nameof(ShowGalleryArea));
            OnPropertyChanged(nameof(ShowDivider));
            OnPropertyChanged(nameof(EmptyStateText));
            UpdateStatusSummary();
        }

        private void UpdateStatusSummary()
        {
            if (IsIndexing)
            {
                StatusText = "Индексация приложений...";
                return;
            }

            if (!IsBaseProfileActive)
            {
                if (string.IsNullOrWhiteSpace(SearchText))
                {
                    StatusText = $"Профиль «{ActiveProfileName}»: {Results.Count}";
                }
                else
                {
                    StatusText = $"Профиль «{ActiveProfileName}» • найдено: {Results.Count} из {_activeProfileTotalCount}";
                }

                return;
            }

            int total = _indexerService.Entries.Count;
            if (string.IsNullOrWhiteSpace(SearchText))
            {
                StatusText = Results.Count == total
                    ? $"Все приложения: {total}"
                    : $"Показано: {Results.Count} из {total}";
            }
            else
            {
                StatusText = $"Найдено: {Results.Count} из {total}";
            }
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
