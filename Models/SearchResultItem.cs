using System;
using System.Windows.Media;

namespace Xtray.Models
{
    /// <summary>
    /// Scored search result item bound directly by the launcher results list.
    /// </summary>
    public sealed class SearchResultItem
    {
        public SearchResultItem(
            AppEntry entry,
            double score,
            int launchCount,
            DateTime? lastUsed,
            bool isHidden = false)
        {
            Entry = entry;
            Score = score;
            LaunchCount = launchCount;
            LastUsed = lastUsed;
            IsHidden = isHidden;
        }

        public AppEntry Entry { get; }
        public double Score { get; }
        public int LaunchCount { get; }
        public DateTime? LastUsed { get; }
        public bool IsHidden { get; }

        public string Name => Entry.Name;
        public string Subtitle => Entry.Subtitle;
        public ImageSource? Icon => Entry.Icon;

        public string HideButtonTooltip => IsHidden
            ? "Вернуть в список по умолчанию"
            : "Убрать из списка по умолчанию";

        public string BadgeText => Entry.EntryType switch
        {
            AppEntryType.SystemAction => "Система",
            AppEntryType.CustomCommand => "Команда",
            _ => string.Empty
        };

        public bool HasBadge => !string.IsNullOrEmpty(BadgeText);
    }
}
