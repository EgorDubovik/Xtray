using System.Collections.Generic;

namespace Xtray.Models
{
    /// <summary>
    /// Configuration for a user-defined command exposed in search and/or bound to a global hotkey.
    /// </summary>
    public sealed class CustomCommandConfig
    {
        public string Name { get; set; } = string.Empty;
        public string Command { get; set; } = string.Empty;
        public string Arguments { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = string.Empty;
        public string? Hotkey { get; set; }
        public bool RunAsAdmin { get; set; }
        public List<string> Aliases { get; set; } = new List<string>();
    }

    /// <summary>
    /// Root application settings persisted in config.json alongside the executable.
    /// </summary>
    public sealed class AppConfig
    {
        public string LauncherHotkey { get; set; } = "Alt+Space";
        public string ScreenshotHotkey { get; set; } = "Alt+S";
        public string CustomAppsFolder { get; set; } = string.Empty;
        public List<string> AdditionalFolders { get; set; } = new List<string>();
        public int MaxResults { get; set; } = 7;
        public List<CustomCommandConfig> CustomCommands { get; set; } = new List<CustomCommandConfig>();
    }
}
