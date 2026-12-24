using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Xtray.Models
{
    /// <summary>
    /// Horizontal placement of a custom profile relative to the built-in Base profile.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ProfileSide
    {
        Left,
        Right
    }

    /// <summary>
    /// Reference to either an indexed application entry or a manually selected executable/shortcut file.
    /// </summary>
    public sealed class ProfileEntryRef
    {
        public string? EntryId { get; set; }
        public string? CustomPath { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Persisted configuration for a user-defined launcher profile.
    /// </summary>
    public sealed class ProfileConfig
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        public ProfileSide Side { get; set; } = ProfileSide.Right;
        public int Order { get; set; }
        public bool UseCustomOrder { get; set; }
        public List<ProfileEntryRef> Items { get; set; } = new List<ProfileEntryRef>();
    }

    /// <summary>
    /// Runtime representation of an item in the horizontal launcher profile gallery.
    /// </summary>
    public sealed class LauncherProfile
    {
        public const string BaseProfileId = "__base__";

        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public bool IsBase { get; init; }
        public ProfileConfig? Config { get; init; }
    }
}
