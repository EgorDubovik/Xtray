using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Xtray.Models
{
    /// <summary>
    /// Represents a launchable item in the search index (application shortcut, executable, system action, or custom command).
    /// </summary>
    public sealed class AppEntry
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public string ExecutablePath { get; init; } = string.Empty;
        public string Arguments { get; init; } = string.Empty;
        public string WorkingDirectory { get; init; } = string.Empty;
        public AppEntryType EntryType { get; init; } = AppEntryType.Application;
        public string? SystemActionKey { get; init; }
        public bool RunAsAdmin { get; init; }
        public IReadOnlyList<string> SearchAliases { get; init; } = Array.Empty<string>();
        public ImageSource? Icon { get; init; }
    }
}
