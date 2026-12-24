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
    /// Visual customization settings for the launcher window.
    /// </summary>
    public sealed class AppearanceConfig
    {
        public double WindowCornerRadius { get; set; } = 8.0;
        public double BackgroundOpacity { get; set; } = 0.95;
        public double ListMaxHeight { get; set; } = 420.0;
        public double WindowWidth { get; set; } = 708.0;
        public double ListScalePercent { get; set; } = 100.0;
        public bool EnableWaveAnimation { get; set; } = true;
    }

    /// <summary>
    /// Feature and indexing behavior toggles.
    /// </summary>
    public sealed class FeaturesConfig
    {
        public bool IndexAppsFolder { get; set; } = true;
        public bool IndexSteamGames { get; set; } = true;
        public bool FilterSystemUtilities { get; set; } = true;
        public bool ShowHiddenInSearch { get; set; } = true;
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
        public List<ProfileConfig> Profiles { get; set; } = new List<ProfileConfig>();
        public AppearanceConfig Appearance { get; set; } = new AppearanceConfig();
        public FeaturesConfig Features { get; set; } = new FeaturesConfig();
    }
}
