using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Media;
using Xtray.Models;

namespace Xtray.ViewModels
{
    /// <summary>
    /// Distinguishes gallery card slots inside Settings -> Profiles.
    /// </summary>
    public enum GalleryCardKind
    {
        AddLeft,
        AddRight,
        Base,
        CustomProfile
    }

    /// <summary>
    /// Compact icon + name preview row rendered inside a square profile gallery card.
    /// </summary>
    public sealed class MiniAppPreviewItem
    {
        public MiniAppPreviewItem(string name, ImageSource? icon)
        {
            Name = name;
            Icon = icon;
        }

        public string Name { get; }
        public ImageSource? Icon { get; }
    }

    /// <summary>
    /// Editable item inside a profile in the Settings UI.
    /// </summary>
    public sealed class EditableProfileItemViewModel : ViewModelBase
    {
        private bool _isDragging;
        private bool _isDropTargetBefore;
        private bool _isDropTargetAfter;

        public EditableProfileItemViewModel(
            string? entryId,
            string? customPath,
            string displayName,
            string subtitle,
            ImageSource? icon)
        {
            EntryId = entryId;
            CustomPath = customPath;
            DisplayName = displayName;
            Subtitle = subtitle;
            Icon = icon;
        }

        public string? EntryId { get; }
        public string? CustomPath { get; }
        public string DisplayName { get; }
        public string Subtitle { get; }
        public ImageSource? Icon { get; }

        public bool IsDragging
        {
            get => _isDragging;
            set => SetProperty(ref _isDragging, value);
        }

        public bool IsDropTargetBefore
        {
            get => _isDropTargetBefore;
            set => SetProperty(ref _isDropTargetBefore, value);
        }

        public bool IsDropTargetAfter
        {
            get => _isDropTargetAfter;
            set => SetProperty(ref _isDropTargetAfter, value);
        }
    }

    /// <summary>
    /// Editable profile draft in the Settings window.
    /// </summary>
    public sealed class EditableProfileViewModel : ViewModelBase
    {
        private readonly Action? _onMetadataChanged;
        private string _name;
        private ProfileSide _side;
        private int _order;
        private bool _useCustomOrder;
        private bool _isSelected;

        public EditableProfileViewModel(
            string id,
            string name,
            ProfileSide side,
            int order,
            bool useCustomOrder = false,
            Action? onMetadataChanged = null)
        {
            Id = id;
            _name = name;
            _side = side;
            _order = order;
            _useCustomOrder = useCustomOrder;
            _onMetadataChanged = onMetadataChanged;

            Items = new ObservableCollection<EditableProfileItemViewModel>();
            Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ItemCountText));
        }

        public string Id { get; }

        public string Name
        {
            get => _name;
            set
            {
                if (SetProperty(ref _name, value ?? string.Empty))
                {
                    _onMetadataChanged?.Invoke();
                }
            }
        }

        public ProfileSide Side
        {
            get => _side;
            set
            {
                if (SetProperty(ref _side, value))
                {
                    OnPropertyChanged(nameof(IsLeftSide));
                    OnPropertyChanged(nameof(IsRightSide));
                    _onMetadataChanged?.Invoke();
                }
            }
        }

        public int Order
        {
            get => _order;
            set => SetProperty(ref _order, value);
        }

        public bool UseCustomOrder
        {
            get => _useCustomOrder;
            set => SetProperty(ref _useCustomOrder, value);
        }

        public bool IsLeftSide
        {
            get => Side == ProfileSide.Left;
            set
            {
                if (value)
                {
                    Side = ProfileSide.Left;
                }
            }
        }

        public bool IsRightSide
        {
            get => Side == ProfileSide.Right;
            set
            {
                if (value)
                {
                    Side = ProfileSide.Right;
                }
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public ObservableCollection<EditableProfileItemViewModel> Items { get; }

        public bool HasItems => Items.Count > 0;

        public string ItemCountText => $"{Items.Count} шт.";

        public void NotifyItemsState()
        {
            OnPropertyChanged(nameof(HasItems));
            OnPropertyChanged(nameof(ItemCountText));
        }
    }

    /// <summary>
    /// Square gallery card rendered inside Settings -> Profiles (Base preview, custom profile preview, or "+" add slot).
    /// </summary>
    public sealed class GalleryCardViewModel : ViewModelBase
    {
        public GalleryCardViewModel(
            GalleryCardKind kind,
            string id,
            string title,
            string badgeText = "",
            bool isSelected = false,
            IReadOnlyList<MiniAppPreviewItem>? previewItems = null,
            string moreCountText = "",
            string tooltipText = "",
            EditableProfileViewModel? profile = null)
        {
            Kind = kind;
            Id = id;
            Title = title;
            BadgeText = badgeText;
            IsSelected = isSelected;
            PreviewItems = previewItems ?? Array.Empty<MiniAppPreviewItem>();
            MoreCountText = moreCountText;
            TooltipText = tooltipText;
            Profile = profile;
        }

        public GalleryCardKind Kind { get; }
        public string Id { get; }
        public string Title { get; }
        public string BadgeText { get; }
        public bool IsSelected { get; }
        public IReadOnlyList<MiniAppPreviewItem> PreviewItems { get; }
        public string MoreCountText { get; }
        public string TooltipText { get; }
        public EditableProfileViewModel? Profile { get; }

        public bool IsBase => Kind == GalleryCardKind.Base;
        public bool IsCustom => Kind == GalleryCardKind.CustomProfile;
        public bool IsAddSlot => Kind == GalleryCardKind.AddLeft || Kind == GalleryCardKind.AddRight;
        public bool HasPreviewItems => PreviewItems.Count > 0;
        public bool HasMoreItems => !string.IsNullOrEmpty(MoreCountText);
        public bool HasBadge => !string.IsNullOrEmpty(BadgeText);
    }

    /// <summary>
    /// Indexed application item shown in the profile app picker list.
    /// </summary>
    public sealed class AvailableAppPickerItemViewModel : ViewModelBase
    {
        private bool _isAdded;

        public AvailableAppPickerItemViewModel(AppEntry entry, bool isAdded)
        {
            Entry = entry;
            _isAdded = isAdded;
        }

        public AppEntry Entry { get; }
        public string Name => Entry.Name;
        public string Subtitle => Entry.Subtitle;
        public ImageSource? Icon => Entry.Icon;

        public bool IsAdded
        {
            get => _isAdded;
            set
            {
                if (SetProperty(ref _isAdded, value))
                {
                    OnPropertyChanged(nameof(ActionButtonText));
                }
            }
        }

        public string ActionButtonText => IsAdded ? "✓ Добавлено" : "+ Добавить";
    }
}
