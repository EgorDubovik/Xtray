using System;
using System.Windows.Input;
using Xtray.Models;
using Forms = System.Windows.Forms;

namespace Xtray.ViewModels
{
    /// <summary>
    /// ViewModel for the Xtray Settings window covering live visual customization and feature/indexing toggles.
    /// </summary>
    public sealed class SettingsViewModel : ViewModelBase
    {
        private readonly AppConfig _config;
        private readonly Action _onLiveAppearanceChanged;
        private readonly Action<bool, bool> _onSaved;
        private readonly Action _onReindexRequested;

        private readonly AppearanceConfig _initialAppearance;
        private readonly string _initialLauncherHotkey;
        private readonly string _initialScreenshotHotkey;
        private readonly string _initialCustomAppsFolder;
        private readonly bool _initialIndexAppsFolder;
        private readonly bool _initialFilterSystemUtilities;

        private int _selectedSectionIndex;
        private double _windowCornerRadius;
        private double _backgroundOpacityPercent;
        private double _listMaxHeight;
        private double _windowWidth;
        private double _listFontSize;
        private double _listIconSize;
        private bool _enableWaveAnimation;

        private bool _indexAppsFolder;
        private bool _filterSystemUtilities;
        private bool _showHiddenInSearch;
        private string _launcherHotkey;
        private string _screenshotHotkey;
        private string _customAppsFolder;
        private bool _isSaved;

        public SettingsViewModel(
            AppConfig config,
            Action onLiveAppearanceChanged,
            Action<bool, bool> onSaved,
            Action onReindexRequested)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _onLiveAppearanceChanged = onLiveAppearanceChanged ?? throw new ArgumentNullException(nameof(onLiveAppearanceChanged));
            _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
            _onReindexRequested = onReindexRequested ?? throw new ArgumentNullException(nameof(onReindexRequested));

            _config.Appearance ??= new AppearanceConfig();
            _config.Features ??= new FeaturesConfig();

            _initialAppearance = new AppearanceConfig
            {
                WindowCornerRadius = _config.Appearance.WindowCornerRadius,
                BackgroundOpacity = _config.Appearance.BackgroundOpacity,
                ListMaxHeight = _config.Appearance.ListMaxHeight,
                WindowWidth = _config.Appearance.WindowWidth,
                ListFontSize = _config.Appearance.ListFontSize,
                ListIconSize = _config.Appearance.ListIconSize,
                EnableWaveAnimation = _config.Appearance.EnableWaveAnimation
            };

            _initialLauncherHotkey = _config.LauncherHotkey;
            _initialScreenshotHotkey = _config.ScreenshotHotkey;
            _initialCustomAppsFolder = _config.CustomAppsFolder;
            _initialIndexAppsFolder = _config.Features.IndexAppsFolder;
            _initialFilterSystemUtilities = _config.Features.FilterSystemUtilities;

            _windowCornerRadius = _config.Appearance.WindowCornerRadius;
            _backgroundOpacityPercent = Math.Round(_config.Appearance.BackgroundOpacity * 100.0);
            _listMaxHeight = _config.Appearance.ListMaxHeight;
            _windowWidth = _config.Appearance.WindowWidth;
            _listFontSize = _config.Appearance.ListFontSize;
            _listIconSize = _config.Appearance.ListIconSize;
            _enableWaveAnimation = _config.Appearance.EnableWaveAnimation;

            _indexAppsFolder = _config.Features.IndexAppsFolder;
            _filterSystemUtilities = _config.Features.FilterSystemUtilities;
            _showHiddenInSearch = _config.Features.ShowHiddenInSearch;
            _launcherHotkey = _config.LauncherHotkey;
            _screenshotHotkey = _config.ScreenshotHotkey;
            _customAppsFolder = _config.CustomAppsFolder;

            SelectAppearanceCommand = new RelayCommand(() => SelectedSectionIndex = 0);
            SelectFeaturesCommand = new RelayCommand(() => SelectedSectionIndex = 1);
            ResetAppearanceCommand = new RelayCommand(ResetAppearance);
            BrowseCustomFolderCommand = new RelayCommand(BrowseCustomFolder);
            ReindexNowCommand = new RelayCommand(ReindexNow);
            SaveCommand = new RelayCommand(Save);
            CancelCommand = new RelayCommand(Cancel);
        }

        public event Action? RequestClose;

        public ICommand SelectAppearanceCommand { get; }
        public ICommand SelectFeaturesCommand { get; }
        public ICommand ResetAppearanceCommand { get; }
        public ICommand BrowseCustomFolderCommand { get; }
        public ICommand ReindexNowCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        public int SelectedSectionIndex
        {
            get => _selectedSectionIndex;
            set
            {
                if (SetProperty(ref _selectedSectionIndex, value))
                {
                    OnPropertyChanged(nameof(IsAppearanceSection));
                    OnPropertyChanged(nameof(IsFeaturesSection));
                }
            }
        }

        public bool IsAppearanceSection => SelectedSectionIndex == 0;
        public bool IsFeaturesSection => SelectedSectionIndex == 1;

        public double WindowCornerRadius
        {
            get => _windowCornerRadius;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 0.0, 20.0));
                if (SetProperty(ref _windowCornerRadius, clamped))
                {
                    _config.Appearance.WindowCornerRadius = clamped;
                    OnPropertyChanged(nameof(WindowCornerRadiusText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string WindowCornerRadiusText => $"{WindowCornerRadius:0} px";

        public double BackgroundOpacityPercent
        {
            get => _backgroundOpacityPercent;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 50.0, 100.0));
                if (SetProperty(ref _backgroundOpacityPercent, clamped))
                {
                    _config.Appearance.BackgroundOpacity = clamped / 100.0;
                    OnPropertyChanged(nameof(BackgroundOpacityText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string BackgroundOpacityText => $"{BackgroundOpacityPercent:0}%";

        public double ListMaxHeight
        {
            get => _listMaxHeight;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 220.0, 700.0));
                if (SetProperty(ref _listMaxHeight, clamped))
                {
                    _config.Appearance.ListMaxHeight = clamped;
                    OnPropertyChanged(nameof(ListMaxHeightText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string ListMaxHeightText => $"{ListMaxHeight:0} px";

        public double WindowWidth
        {
            get => _windowWidth;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 560.0, 920.0));
                if (SetProperty(ref _windowWidth, clamped))
                {
                    _config.Appearance.WindowWidth = clamped;
                    OnPropertyChanged(nameof(WindowWidthText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string WindowWidthText => $"{WindowWidth:0} px";

        public double ListFontSize
        {
            get => _listFontSize;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 11.0, 22.0) * 2.0) / 2.0;
                if (SetProperty(ref _listFontSize, clamped))
                {
                    _config.Appearance.ListFontSize = clamped;
                    OnPropertyChanged(nameof(ListFontSizeText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string ListFontSizeText => $"{ListFontSize:0.#} px";

        public double ListIconSize
        {
            get => _listIconSize;
            set
            {
                double clamped = Math.Round(Math.Clamp(value, 20.0, 48.0));
                if (SetProperty(ref _listIconSize, clamped))
                {
                    _config.Appearance.ListIconSize = clamped;
                    OnPropertyChanged(nameof(ListIconSizeText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string ListIconSizeText => $"{ListIconSize:0} px";

        public bool EnableWaveAnimation
        {
            get => _enableWaveAnimation;
            set
            {
                if (SetProperty(ref _enableWaveAnimation, value))
                {
                    _config.Appearance.EnableWaveAnimation = value;
                    _onLiveAppearanceChanged();
                }
            }
        }

        public bool IndexAppsFolder
        {
            get => _indexAppsFolder;
            set => SetProperty(ref _indexAppsFolder, value);
        }

        public bool FilterSystemUtilities
        {
            get => _filterSystemUtilities;
            set => SetProperty(ref _filterSystemUtilities, value);
        }

        public bool ShowHiddenInSearch
        {
            get => _showHiddenInSearch;
            set => SetProperty(ref _showHiddenInSearch, value);
        }

        public string LauncherHotkey
        {
            get => _launcherHotkey;
            set => SetProperty(ref _launcherHotkey, value ?? string.Empty);
        }

        public string ScreenshotHotkey
        {
            get => _screenshotHotkey;
            set => SetProperty(ref _screenshotHotkey, value ?? string.Empty);
        }

        public string CustomAppsFolder
        {
            get => _customAppsFolder;
            set => SetProperty(ref _customAppsFolder, value ?? string.Empty);
        }

        public void RevertIfNotSaved()
        {
            if (_isSaved)
            {
                return;
            }

            _config.Appearance.WindowCornerRadius = _initialAppearance.WindowCornerRadius;
            _config.Appearance.BackgroundOpacity = _initialAppearance.BackgroundOpacity;
            _config.Appearance.ListMaxHeight = _initialAppearance.ListMaxHeight;
            _config.Appearance.WindowWidth = _initialAppearance.WindowWidth;
            _config.Appearance.ListFontSize = _initialAppearance.ListFontSize;
            _config.Appearance.ListIconSize = _initialAppearance.ListIconSize;
            _config.Appearance.EnableWaveAnimation = _initialAppearance.EnableWaveAnimation;

            _onLiveAppearanceChanged();
        }

        private void ResetAppearance()
        {
            WindowCornerRadius = 8.0;
            BackgroundOpacityPercent = 95.0;
            ListMaxHeight = 420.0;
            WindowWidth = 708.0;
            ListFontSize = 14.5;
            ListIconSize = 32.0;
            EnableWaveAnimation = true;
        }

        private void BrowseCustomFolder()
        {
            using var dialog = new Forms.FolderBrowserDialog
            {
                Description = "Выберите папку с приложениями (.lnk / .exe)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (!string.IsNullOrWhiteSpace(CustomAppsFolder))
            {
                dialog.SelectedPath = Environment.ExpandEnvironmentVariables(CustomAppsFolder.Trim());
            }

            if (dialog.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            {
                CustomAppsFolder = dialog.SelectedPath;
            }
        }

        private void ReindexNow()
        {
            _config.Features.IndexAppsFolder = IndexAppsFolder;
            _config.Features.FilterSystemUtilities = FilterSystemUtilities;
            _config.CustomAppsFolder = CustomAppsFolder.Trim();
            _onReindexRequested();
        }

        private void Save()
        {
            string trimmedLauncherHotkey = string.IsNullOrWhiteSpace(LauncherHotkey)
                ? "Alt+Space"
                : LauncherHotkey.Trim();
            string trimmedScreenshotHotkey = ScreenshotHotkey.Trim();
            string trimmedCustomFolder = CustomAppsFolder.Trim();

            _config.LauncherHotkey = trimmedLauncherHotkey;
            _config.ScreenshotHotkey = trimmedScreenshotHotkey;
            _config.CustomAppsFolder = trimmedCustomFolder;

            _config.Features.IndexAppsFolder = IndexAppsFolder;
            _config.Features.FilterSystemUtilities = FilterSystemUtilities;
            _config.Features.ShowHiddenInSearch = ShowHiddenInSearch;

            bool hotkeysChanged =
                !string.Equals(_initialLauncherHotkey, _config.LauncherHotkey, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(_initialScreenshotHotkey, _config.ScreenshotHotkey, StringComparison.OrdinalIgnoreCase);

            bool reindexNeeded =
                _initialIndexAppsFolder != _config.Features.IndexAppsFolder ||
                _initialFilterSystemUtilities != _config.Features.FilterSystemUtilities ||
                !string.Equals(_initialCustomAppsFolder, _config.CustomAppsFolder, StringComparison.OrdinalIgnoreCase);

            _isSaved = true;
            _onSaved(hotkeysChanged, reindexNeeded);
            RequestClose?.Invoke();
        }

        private void Cancel()
        {
            RevertIfNotSaved();
            RequestClose?.Invoke();
        }
    }
}
