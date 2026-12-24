using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;
using Microsoft.Win32;
using Xtray.Models;
using Xtray.Services;
using Forms = System.Windows.Forms;

namespace Xtray.ViewModels
{
    /// <summary>
    /// ViewModel for the Xtray Settings window covering live visual customization and feature/indexing toggles.
    /// </summary>
    public sealed class SettingsViewModel : ViewModelBase
    {
        private readonly AppConfig _config;
        private readonly IReadOnlyList<AppEntry> _indexedEntries;
        private readonly IReadOnlyList<AppEntry> _basePreviewEntries;
        private readonly ProfileService _profileService;
        private readonly Action _onLiveAppearanceChanged;
        private readonly Action<bool, bool> _onSaved;
        private readonly Action _onReindexRequested;

        private readonly AppearanceConfig _initialAppearance;
        private readonly string _initialLauncherHotkey;
        private readonly string _initialScreenshotHotkey;
        private readonly string _initialCustomAppsFolder;
        private readonly bool _initialIndexAppsFolder;
        private readonly bool _initialIndexSteamGames;
        private readonly bool _initialFilterSystemUtilities;

        private int _selectedSectionIndex;
        private double _windowCornerRadius;
        private double _backgroundOpacityPercent;
        private double _listMaxHeight;
        private double _windowWidth;
        private double _listScalePercent;
        private bool _enableWaveAnimation;

        private bool _indexAppsFolder;
        private bool _indexSteamGames;
        private bool _filterSystemUtilities;
        private bool _showHiddenInSearch;
        private string _launcherHotkey;
        private string _screenshotHotkey;
        private string _customAppsFolder;
        private string _appPickerSearchText = string.Empty;
        private EditableProfileViewModel? _selectedProfile;
        private bool _isSaved;

        public SettingsViewModel(
            AppConfig config,
            IReadOnlyList<AppEntry> indexedEntries,
            IReadOnlyList<AppEntry> basePreviewEntries,
            ProfileService profileService,
            Action onLiveAppearanceChanged,
            Action<bool, bool> onSaved,
            Action onReindexRequested)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _indexedEntries = indexedEntries ?? Array.Empty<AppEntry>();
            _basePreviewEntries = basePreviewEntries ?? Array.Empty<AppEntry>();
            _profileService = profileService ?? throw new ArgumentNullException(nameof(profileService));
            _onLiveAppearanceChanged = onLiveAppearanceChanged ?? throw new ArgumentNullException(nameof(onLiveAppearanceChanged));
            _onSaved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
            _onReindexRequested = onReindexRequested ?? throw new ArgumentNullException(nameof(onReindexRequested));

            _config.Appearance ??= new AppearanceConfig();
            _config.Features ??= new FeaturesConfig();
            _config.Profiles ??= new List<ProfileConfig>();

            _initialAppearance = new AppearanceConfig
            {
                WindowCornerRadius = _config.Appearance.WindowCornerRadius,
                BackgroundOpacity = _config.Appearance.BackgroundOpacity,
                ListMaxHeight = _config.Appearance.ListMaxHeight,
                WindowWidth = _config.Appearance.WindowWidth,
                ListScalePercent = _config.Appearance.ListScalePercent,
                EnableWaveAnimation = _config.Appearance.EnableWaveAnimation
            };

            _initialLauncherHotkey = _config.LauncherHotkey;
            _initialScreenshotHotkey = _config.ScreenshotHotkey;
            _initialCustomAppsFolder = _config.CustomAppsFolder;
            _initialIndexAppsFolder = _config.Features.IndexAppsFolder;
            _initialIndexSteamGames = _config.Features.IndexSteamGames;
            _initialFilterSystemUtilities = _config.Features.FilterSystemUtilities;

            _windowCornerRadius = _config.Appearance.WindowCornerRadius;
            _backgroundOpacityPercent = Math.Round(_config.Appearance.BackgroundOpacity * 100.0);
            _listMaxHeight = _config.Appearance.ListMaxHeight;
            _windowWidth = _config.Appearance.WindowWidth;
            _listScalePercent = _config.Appearance.ListScalePercent;
            _enableWaveAnimation = _config.Appearance.EnableWaveAnimation;

            _indexAppsFolder = _config.Features.IndexAppsFolder;
            _indexSteamGames = _config.Features.IndexSteamGames;
            _filterSystemUtilities = _config.Features.FilterSystemUtilities;
            _showHiddenInSearch = _config.Features.ShowHiddenInSearch;
            _launcherHotkey = _config.LauncherHotkey;
            _screenshotHotkey = _config.ScreenshotHotkey;
            _customAppsFolder = _config.CustomAppsFolder;

            SelectAppearanceCommand = new RelayCommand(() => SelectedSectionIndex = 0);
            SelectHotkeysCommand = new RelayCommand(() => SelectedSectionIndex = 1);
            SelectIndexingCommand = new RelayCommand(() => SelectedSectionIndex = 2);
            SelectProfilesCommand = new RelayCommand(() => SelectedSectionIndex = 3);
            ResetAppearanceCommand = new RelayCommand(ResetAppearance);
            BrowseCustomFolderCommand = new RelayCommand(BrowseCustomFolder);
            ReindexNowCommand = new RelayCommand(ReindexNow);

            GalleryCardClickCommand = new RelayCommand<GalleryCardViewModel>(OnGalleryCardClick);
            DeleteSelectedProfileCommand = new RelayCommand(DeleteSelectedProfile, () => SelectedProfile is not null);
            MoveProfileLeftCommand = new RelayCommand(() => MoveSelectedProfile(-1), () => CanMoveProfileLeft);
            MoveProfileRightCommand = new RelayCommand(() => MoveSelectedProfile(1), () => CanMoveProfileRight);
            ToggleAppInProfileCommand = new RelayCommand<AvailableAppPickerItemViewModel>(ToggleAppInProfile);
            RemoveProfileItemCommand = new RelayCommand<EditableProfileItemViewModel>(RemoveProfileItem);
            BrowseAndAddFileCommand = new RelayCommand(BrowseAndAddFile);

            SaveCommand = new RelayCommand(Save);
            CancelCommand = new RelayCommand(Cancel);

            Profiles = new ObservableCollection<EditableProfileViewModel>();
            GalleryCards = new ObservableCollection<GalleryCardViewModel>();
            FilteredAvailableApps = new ObservableCollection<AvailableAppPickerItemViewModel>();

            LoadProfilesFromConfig();
        }

        public event Action? RequestClose;

        public ICommand SelectAppearanceCommand { get; }
        public ICommand SelectHotkeysCommand { get; }
        public ICommand SelectIndexingCommand { get; }
        public ICommand SelectProfilesCommand { get; }
        public ICommand ResetAppearanceCommand { get; }
        public ICommand BrowseCustomFolderCommand { get; }
        public ICommand ReindexNowCommand { get; }

        public ICommand GalleryCardClickCommand { get; }
        public ICommand DeleteSelectedProfileCommand { get; }
        public ICommand MoveProfileLeftCommand { get; }
        public ICommand MoveProfileRightCommand { get; }
        public ICommand ToggleAppInProfileCommand { get; }
        public ICommand RemoveProfileItemCommand { get; }
        public ICommand BrowseAndAddFileCommand { get; }

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        public ObservableCollection<EditableProfileViewModel> Profiles { get; }
        public ObservableCollection<GalleryCardViewModel> GalleryCards { get; }
        public ObservableCollection<AvailableAppPickerItemViewModel> FilteredAvailableApps { get; }

        public int SelectedSectionIndex
        {
            get => _selectedSectionIndex;
            set
            {
                if (SetProperty(ref _selectedSectionIndex, value))
                {
                    OnPropertyChanged(nameof(IsAppearanceSection));
                    OnPropertyChanged(nameof(IsHotkeysSection));
                    OnPropertyChanged(nameof(IsIndexingSection));
                    OnPropertyChanged(nameof(IsProfilesSection));
                }
            }
        }

        public bool IsAppearanceSection => SelectedSectionIndex == 0;
        public bool IsHotkeysSection => SelectedSectionIndex == 1;
        public bool IsIndexingSection => SelectedSectionIndex == 2;
        public bool IsProfilesSection => SelectedSectionIndex == 3;

        public EditableProfileViewModel? SelectedProfile
        {
            get => _selectedProfile;
            set
            {
                if (SetProperty(ref _selectedProfile, value))
                {
                    foreach (EditableProfileViewModel profile in Profiles)
                    {
                        profile.IsSelected = ReferenceEquals(profile, value);
                    }

                    OnPropertyChanged(nameof(HasSelectedProfile));
                    OnPropertyChanged(nameof(CanMoveProfileLeft));
                    OnPropertyChanged(nameof(CanMoveProfileRight));
                    RebuildGalleryCards();
                    RefreshAvailableApps();
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public bool HasSelectedProfile => SelectedProfile is not null;

        public bool HasNoProfiles => Profiles.Count == 0;

        public bool CanMoveProfileLeft => CanMoveSelectedProfile(-1);

        public bool CanMoveProfileRight => CanMoveSelectedProfile(1);

        public string AppPickerSearchText
        {
            get => _appPickerSearchText;
            set
            {
                if (SetProperty(ref _appPickerSearchText, value ?? string.Empty))
                {
                    RefreshAvailableApps();
                }
            }
        }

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

        public double ListScalePercent
        {
            get => _listScalePercent;
            set
            {
                double clamped = Math.Clamp(Math.Round(value / 10.0) * 10.0, 70.0, 150.0);
                if (SetProperty(ref _listScalePercent, clamped))
                {
                    _config.Appearance.ListScalePercent = clamped;
                    OnPropertyChanged(nameof(ListScaleText));
                    _onLiveAppearanceChanged();
                }
            }
        }

        public string ListScaleText => $"{ListScalePercent:0}%";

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

        public bool IndexSteamGames
        {
            get => _indexSteamGames;
            set => SetProperty(ref _indexSteamGames, value);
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
            _config.Appearance.ListScalePercent = _initialAppearance.ListScalePercent;
            _config.Appearance.EnableWaveAnimation = _initialAppearance.EnableWaveAnimation;

            _onLiveAppearanceChanged();
        }

        private void ResetAppearance()
        {
            WindowCornerRadius = 8.0;
            BackgroundOpacityPercent = 95.0;
            ListMaxHeight = 420.0;
            WindowWidth = 708.0;
            ListScalePercent = 100.0;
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
            _config.Features.IndexSteamGames = IndexSteamGames;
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
            _config.Features.IndexSteamGames = IndexSteamGames;
            _config.Features.FilterSystemUtilities = FilterSystemUtilities;
            _config.Features.ShowHiddenInSearch = ShowHiddenInSearch;

            SaveProfilesToConfig();

            bool hotkeysChanged =
                !string.Equals(_initialLauncherHotkey, _config.LauncherHotkey, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(_initialScreenshotHotkey, _config.ScreenshotHotkey, StringComparison.OrdinalIgnoreCase);

            bool reindexNeeded =
                _initialIndexAppsFolder != _config.Features.IndexAppsFolder ||
                _initialIndexSteamGames != _config.Features.IndexSteamGames ||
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

        private void LoadProfilesFromConfig()
        {
            Profiles.Clear();

            var lookup = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (AppEntry entry in _indexedEntries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Id) && !lookup.ContainsKey(entry.Id))
                {
                    lookup[entry.Id] = entry;
                }
            }

            foreach (ProfileConfig cfg in _config.Profiles)
            {
                var vm = new EditableProfileViewModel(
                    cfg.Id,
                    cfg.Name,
                    cfg.Side,
                    cfg.Order,
                    cfg.UseCustomOrder,
                    onMetadataChanged: OnProfileMetadataChanged);

                foreach (ProfileEntryRef item in cfg.Items)
                {
                    if (!string.IsNullOrWhiteSpace(item.EntryId) &&
                        lookup.TryGetValue(item.EntryId, out AppEntry? indexed))
                    {
                        vm.Items.Add(new EditableProfileItemViewModel(
                            indexed.Id,
                            item.CustomPath,
                            string.IsNullOrWhiteSpace(item.DisplayName) ? indexed.Name : item.DisplayName,
                            indexed.Subtitle,
                            indexed.Icon));
                        continue;
                    }

                    string? candidatePath = !string.IsNullOrWhiteSpace(item.CustomPath)
                        ? item.CustomPath
                        : item.EntryId;

                    if (string.IsNullOrWhiteSpace(candidatePath))
                    {
                        continue;
                    }

                    AppEntry? customEntry = _profileService.CreateCustomFileEntry(candidatePath, item.DisplayName);
                    if (customEntry is not null)
                    {
                        vm.Items.Add(new EditableProfileItemViewModel(
                            null,
                            candidatePath,
                            customEntry.Name,
                            customEntry.Subtitle,
                            customEntry.Icon));
                    }
                    else
                    {
                        string fallbackName = !string.IsNullOrWhiteSpace(item.DisplayName)
                            ? item.DisplayName
                            : Path.GetFileNameWithoutExtension(candidatePath);

                        vm.Items.Add(new EditableProfileItemViewModel(
                            item.EntryId,
                            item.CustomPath,
                            string.IsNullOrWhiteSpace(fallbackName) ? candidatePath : fallbackName,
                            candidatePath,
                            null));
                    }
                }

                vm.NotifyItemsState();
                Profiles.Add(vm);
            }

            NormalizeSideOrders(ProfileSide.Left);
            NormalizeSideOrders(ProfileSide.Right);
            OnPropertyChanged(nameof(HasNoProfiles));

            List<EditableProfileViewModel> ordered = GetOrderedEditableProfiles();
            SelectedProfile = ordered.FirstOrDefault();
            RebuildGalleryCards();
            RefreshAvailableApps();
        }

        private void SaveProfilesToConfig()
        {
            NormalizeSideOrders(ProfileSide.Left);
            NormalizeSideOrders(ProfileSide.Right);

            var savedProfiles = new List<ProfileConfig>();
            for (int i = 0; i < Profiles.Count; i++)
            {
                EditableProfileViewModel vm = Profiles[i];
                string name = string.IsNullOrWhiteSpace(vm.Name) ? $"Профиль {i + 1}" : vm.Name.Trim();

                var config = new ProfileConfig
                {
                    Id = vm.Id,
                    Name = name,
                    Side = vm.Side,
                    Order = vm.Order,
                    UseCustomOrder = vm.UseCustomOrder,
                    Items = vm.Items.Select(item => new ProfileEntryRef
                    {
                        EntryId = item.EntryId,
                        CustomPath = item.CustomPath,
                        DisplayName = item.DisplayName
                    }).ToList()
                };

                savedProfiles.Add(config);
            }

            _config.Profiles = savedProfiles;
        }

        private void OnGalleryCardClick(GalleryCardViewModel? card)
        {
            if (card is null)
            {
                return;
            }

            switch (card.Kind)
            {
                case GalleryCardKind.AddLeft:
                    AddProfileOnSide(ProfileSide.Left);
                    break;

                case GalleryCardKind.AddRight:
                    AddProfileOnSide(ProfileSide.Right);
                    break;

                case GalleryCardKind.CustomProfile:
                    if (card.Profile is not null)
                    {
                        SelectedProfile = card.Profile;
                    }

                    break;
            }
        }

        private void AddProfileOnSide(ProfileSide side)
        {
            string name = GenerateDefaultProfileName(side);
            int nextOrder = Profiles.Count(p => p.Side == side);

            var created = new EditableProfileViewModel(
                Guid.NewGuid().ToString("N"),
                name,
                side,
                nextOrder,
                useCustomOrder: false,
                onMetadataChanged: OnProfileMetadataChanged);

            Profiles.Add(created);
            NormalizeSideOrders(side);
            OnPropertyChanged(nameof(HasNoProfiles));
            SelectedProfile = created;
        }

        private string GenerateDefaultProfileName(ProfileSide side)
        {
            if (side == ProfileSide.Right &&
                !Profiles.Any(p => p.Side == ProfileSide.Right) &&
                !Profiles.Any(p => string.Equals(p.Name.Trim(), "Work", StringComparison.OrdinalIgnoreCase)))
            {
                return "Work";
            }

            if (side == ProfileSide.Left &&
                !Profiles.Any(p => p.Side == ProfileSide.Left) &&
                !Profiles.Any(p => string.Equals(p.Name.Trim(), "Игры", StringComparison.OrdinalIgnoreCase)))
            {
                return "Игры";
            }

            return $"Профиль {Profiles.Count + 1}";
        }

        private void DeleteSelectedProfile()
        {
            if (SelectedProfile is null)
            {
                return;
            }

            EditableProfileViewModel toRemove = SelectedProfile;
            ProfileSide removedSide = toRemove.Side;

            Profiles.Remove(toRemove);
            NormalizeSideOrders(removedSide);
            OnPropertyChanged(nameof(HasNoProfiles));

            SelectedProfile = GetOrderedEditableProfiles().FirstOrDefault();
            RebuildGalleryCards();
        }

        private bool CanMoveSelectedProfile(int visualDirection)
        {
            if (SelectedProfile is null)
            {
                return false;
            }

            if (visualDirection < 0)
            {
                if (SelectedProfile.Side == ProfileSide.Right)
                {
                    return true;
                }

                List<EditableProfileViewModel> leftVisual = GetVisualSideOrder(ProfileSide.Left);
                return leftVisual.IndexOf(SelectedProfile) > 0;
            }

            if (visualDirection > 0)
            {
                if (SelectedProfile.Side == ProfileSide.Left)
                {
                    return true;
                }

                List<EditableProfileViewModel> rightVisual = GetVisualSideOrder(ProfileSide.Right);
                int idx = rightVisual.IndexOf(SelectedProfile);
                return idx >= 0 && idx < rightVisual.Count - 1;
            }

            return false;
        }

        private void MoveSelectedProfile(int visualDirection)
        {
            if (SelectedProfile is null || visualDirection == 0)
            {
                return;
            }

            List<EditableProfileViewModel> leftVisual = GetVisualSideOrder(ProfileSide.Left);
            List<EditableProfileViewModel> rightVisual = GetVisualSideOrder(ProfileSide.Right);

            if (visualDirection < 0)
            {
                if (SelectedProfile.Side == ProfileSide.Right)
                {
                    int idx = rightVisual.IndexOf(SelectedProfile);
                    if (idx < 0)
                    {
                        return;
                    }

                    if (idx == 0)
                    {
                        rightVisual.RemoveAt(0);
                        leftVisual.Add(SelectedProfile);
                        SelectedProfile.Side = ProfileSide.Left;
                    }
                    else
                    {
                        (rightVisual[idx], rightVisual[idx - 1]) = (rightVisual[idx - 1], rightVisual[idx]);
                    }
                }
                else
                {
                    int idx = leftVisual.IndexOf(SelectedProfile);
                    if (idx <= 0)
                    {
                        return;
                    }

                    (leftVisual[idx], leftVisual[idx - 1]) = (leftVisual[idx - 1], leftVisual[idx]);
                }
            }
            else
            {
                if (SelectedProfile.Side == ProfileSide.Left)
                {
                    int idx = leftVisual.IndexOf(SelectedProfile);
                    if (idx < 0)
                    {
                        return;
                    }

                    if (idx == leftVisual.Count - 1)
                    {
                        leftVisual.RemoveAt(idx);
                        rightVisual.Insert(0, SelectedProfile);
                        SelectedProfile.Side = ProfileSide.Right;
                    }
                    else
                    {
                        (leftVisual[idx], leftVisual[idx + 1]) = (leftVisual[idx + 1], leftVisual[idx]);
                    }
                }
                else
                {
                    int idx = rightVisual.IndexOf(SelectedProfile);
                    if (idx < 0 || idx >= rightVisual.Count - 1)
                    {
                        return;
                    }

                    (rightVisual[idx], rightVisual[idx + 1]) = (rightVisual[idx + 1], rightVisual[idx]);
                }
            }

            for (int i = 0; i < leftVisual.Count; i++)
            {
                leftVisual[i].Order = leftVisual.Count - 1 - i;
            }

            for (int i = 0; i < rightVisual.Count; i++)
            {
                rightVisual[i].Order = i;
            }

            OnPropertyChanged(nameof(CanMoveProfileLeft));
            OnPropertyChanged(nameof(CanMoveProfileRight));
            RebuildGalleryCards();
            CommandManager.InvalidateRequerySuggested();
        }

        private List<EditableProfileViewModel> GetVisualSideOrder(ProfileSide side)
        {
            return side == ProfileSide.Left
                ? Profiles.Where(p => p.Side == ProfileSide.Left).OrderByDescending(p => p.Order).ToList()
                : Profiles.Where(p => p.Side == ProfileSide.Right).OrderBy(p => p.Order).ToList();
        }

        private List<EditableProfileViewModel> GetOrderedEditableProfiles()
        {
            var ordered = new List<EditableProfileViewModel>();
            ordered.AddRange(GetVisualSideOrder(ProfileSide.Left));
            ordered.AddRange(GetVisualSideOrder(ProfileSide.Right));
            return ordered;
        }

        private void NormalizeSideOrders(ProfileSide side)
        {
            List<EditableProfileViewModel> sideList = Profiles
                .Where(p => p.Side == side)
                .OrderBy(p => p.Order)
                .ToList();

            for (int i = 0; i < sideList.Count; i++)
            {
                sideList[i].Order = i;
            }
        }

        private void OnProfileMetadataChanged()
        {
            RebuildGalleryCards();
        }

        private void RebuildGalleryCards()
        {
            GalleryCards.Clear();

            GalleryCards.Add(new GalleryCardViewModel(
                GalleryCardKind.AddLeft,
                id: "__add_left__",
                title: "Слева",
                tooltipText: "Добавить профиль слева"));

            foreach (EditableProfileViewModel left in GetVisualSideOrder(ProfileSide.Left))
            {
                GalleryCards.Add(BuildCustomProfileCard(left));
            }

            List<MiniAppPreviewItem> basePreview = _basePreviewEntries
                .Take(3)
                .Select(e => new MiniAppPreviewItem(e.Name, e.Icon))
                .ToList();

            string baseMore = _indexedEntries.Count > 3
                ? $"всего {_indexedEntries.Count}"
                : string.Empty;

            GalleryCards.Add(new GalleryCardViewModel(
                GalleryCardKind.Base,
                id: LauncherProfile.BaseProfileId,
                title: "Базовый",
                badgeText: "Центр",
                isSelected: false,
                previewItems: basePreview,
                moreCountText: baseMore,
                tooltipText: "Базовый профиль (все приложения, не изменяется)"));

            foreach (EditableProfileViewModel right in GetVisualSideOrder(ProfileSide.Right))
            {
                GalleryCards.Add(BuildCustomProfileCard(right));
            }

            GalleryCards.Add(new GalleryCardViewModel(
                GalleryCardKind.AddRight,
                id: "__add_right__",
                title: "Справа",
                tooltipText: "Добавить профиль справа"));
        }

        private GalleryCardViewModel BuildCustomProfileCard(EditableProfileViewModel profile)
        {
            string displayName = string.IsNullOrWhiteSpace(profile.Name) ? "Без названия" : profile.Name.Trim();
            List<MiniAppPreviewItem> preview = profile.Items
                .Take(3)
                .Select(item => new MiniAppPreviewItem(item.DisplayName, item.Icon))
                .ToList();

            string moreText = profile.Items.Count > 3
                ? $"+ ещё {profile.Items.Count - 3}"
                : string.Empty;

            string badge = profile.Items.Count > 0 ? profile.Items.Count.ToString() : string.Empty;

            return new GalleryCardViewModel(
                GalleryCardKind.CustomProfile,
                id: profile.Id,
                title: displayName,
                badgeText: badge,
                isSelected: ReferenceEquals(profile, SelectedProfile),
                previewItems: preview,
                moreCountText: moreText,
                tooltipText: $"Редактировать профиль «{displayName}»",
                profile: profile);
        }

        private void RefreshAvailableApps()
        {
            FilteredAvailableApps.Clear();

            string query = _appPickerSearchText.Trim();
            var addedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (SelectedProfile is not null)
            {
                foreach (EditableProfileItemViewModel item in SelectedProfile.Items)
                {
                    if (!string.IsNullOrWhiteSpace(item.EntryId))
                    {
                        addedIds.Add(item.EntryId);
                    }
                }
            }

            IEnumerable<AppEntry> candidates = _indexedEntries
                .OrderBy(e => e.EntryType == AppEntryType.Application ? 0 : 1)
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);

            if (!string.IsNullOrEmpty(query))
            {
                candidates = candidates.Where(e =>
                    e.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    e.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    e.SearchAliases.Any(a => a.Contains(query, StringComparison.OrdinalIgnoreCase)));
            }

            foreach (AppEntry entry in candidates)
            {
                bool isAdded = addedIds.Contains(entry.Id);
                FilteredAvailableApps.Add(new AvailableAppPickerItemViewModel(entry, isAdded));
            }
        }

        private void ToggleAppInProfile(AvailableAppPickerItemViewModel? pickerItem)
        {
            if (SelectedProfile is null || pickerItem is null)
            {
                return;
            }

            EditableProfileItemViewModel? existing = SelectedProfile.Items.FirstOrDefault(
                i => !string.IsNullOrWhiteSpace(i.EntryId) &&
                     string.Equals(i.EntryId, pickerItem.Entry.Id, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                SelectedProfile.Items.Remove(existing);
                pickerItem.IsAdded = false;
            }
            else
            {
                SelectedProfile.Items.Add(new EditableProfileItemViewModel(
                    pickerItem.Entry.Id,
                    null,
                    pickerItem.Entry.Name,
                    pickerItem.Entry.Subtitle,
                    pickerItem.Entry.Icon));
                pickerItem.IsAdded = true;
            }

            SelectedProfile.NotifyItemsState();
            RebuildGalleryCards();
        }

        private void RemoveProfileItem(EditableProfileItemViewModel? item)
        {
            if (SelectedProfile is null || item is null)
            {
                return;
            }

            SelectedProfile.Items.Remove(item);
            SelectedProfile.NotifyItemsState();

            if (!string.IsNullOrWhiteSpace(item.EntryId))
            {
                AvailableAppPickerItemViewModel? match = FilteredAvailableApps.FirstOrDefault(
                    a => string.Equals(a.Entry.Id, item.EntryId, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    match.IsAdded = false;
                }
            }

            RebuildGalleryCards();
        }

        public void ReorderProfileItem(EditableProfileItemViewModel sourceItem, int targetIndex)
        {
            if (SelectedProfile is null || sourceItem is null || !SelectedProfile.UseCustomOrder)
            {
                return;
            }

            int sourceIndex = SelectedProfile.Items.IndexOf(sourceItem);
            if (sourceIndex < 0)
            {
                return;
            }

            int clampedTarget = Math.Clamp(targetIndex, 0, SelectedProfile.Items.Count - 1);
            if (sourceIndex == clampedTarget)
            {
                return;
            }

            SelectedProfile.Items.Move(sourceIndex, clampedTarget);
            SelectedProfile.NotifyItemsState();
            RebuildGalleryCards();
        }

        public void ClearProfileItemDragState()
        {
            if (SelectedProfile is null)
            {
                return;
            }

            foreach (EditableProfileItemViewModel item in SelectedProfile.Items)
            {
                item.IsDragging = false;
                item.IsDropTargetBefore = false;
                item.IsDropTargetAfter = false;
            }
        }

        public void ClearProfileItemDropIndicators()
        {
            if (SelectedProfile is null)
            {
                return;
            }

            foreach (EditableProfileItemViewModel item in SelectedProfile.Items)
            {
                item.IsDropTargetBefore = false;
                item.IsDropTargetAfter = false;
            }
        }

        private void BrowseAndAddFile()
        {
            if (SelectedProfile is null)
            {
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = "Выберите приложения или ярлыки",
                Filter = "Приложения и ярлыки (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|Все файлы (*.*)|*.*",
                DereferenceLinks = false,
                Multiselect = true,
                CheckFileExists = true
            };

            if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0)
            {
                return;
            }

            var existingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EditableProfileItemViewModel existing in SelectedProfile.Items)
            {
                if (!string.IsNullOrWhiteSpace(existing.CustomPath))
                {
                    existingPaths.Add(NormalizePath(existing.CustomPath));
                }
            }

            foreach (string fileName in dialog.FileNames)
            {
                string normalized = NormalizePath(fileName);
                if (!existingPaths.Add(normalized))
                {
                    continue;
                }

                AppEntry? entry = _profileService.CreateCustomFileEntry(fileName);
                if (entry is not null)
                {
                    SelectedProfile.Items.Add(new EditableProfileItemViewModel(
                        null,
                        fileName,
                        entry.Name,
                        entry.Subtitle,
                        entry.Icon));
                }
            }

            SelectedProfile.NotifyItemsState();
            RebuildGalleryCards();
        }

        private static string NormalizePath(string path)
        {
            try
            {
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path)).ToLowerInvariant();
            }
            catch
            {
                return path.ToLowerInvariant();
            }
        }
    }
}
