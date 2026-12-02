using System;
using System.Text.Json.Serialization;

namespace Xtray.Models
{
    /// <summary>
    /// Persisted launch frequency, recency, and default-list visibility state for an indexed entry.
    /// </summary>
    public sealed class UsageStat
    {
        public string Id { get; set; } = string.Empty;
        public int LaunchCount { get; set; }
        public DateTime LastUsed { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsHidden { get; set; }
    }
}
