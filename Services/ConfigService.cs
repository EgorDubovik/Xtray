using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Xtray.Models;

namespace Xtray.Services
{
    /// <summary>
    /// Loads, normalizes, and persists config.json alongside the executable.
    /// </summary>
    public sealed class ConfigService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly string _configPath;

        public ConfigService()
            : this(Path.Combine(AppContext.BaseDirectory, "config.json"))
        {
        }

        public ConfigService(string configPath)
        {
            _configPath = configPath;
        }

        public string ConfigPath => _configPath;

        public AppConfig LoadOrCreate()
        {
            try
            {
                if (!File.Exists(_configPath))
                {
                    AppConfig defaults = CreateDefaultConfig();
                    Save(defaults);
                    return defaults;
                }

                string json = File.ReadAllText(_configPath);
                AppConfig? parsed = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (parsed is null)
                {
                    return CreateDefaultConfig();
                }

                NormalizeConfig(parsed);
                return parsed;
            }
            catch
            {
                return CreateDefaultConfig();
            }
        }

        public void Save(AppConfig config)
        {
            try
            {
                NormalizeConfig(config);
                string? directory = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string tempPath = _configPath + ".tmp";
                string json = JsonSerializer.Serialize(config, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _configPath, overwrite: true);
            }
            catch
            {
                // Keep running with in-memory configuration if disk write is blocked.
            }
        }

        private static AppConfig CreateDefaultConfig()
        {
            return new AppConfig
            {
                LauncherHotkey = "Alt+Space",
                ScreenshotHotkey = "Alt+S",
                CustomAppsFolder = string.Empty,
                AdditionalFolders = new List<string>(),
                MaxResults = 7,
                CustomCommands = new List<CustomCommandConfig>(),
                Appearance = new AppearanceConfig(),
                Features = new FeaturesConfig()
            };
        }

        private static void NormalizeConfig(AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(config.LauncherHotkey))
            {
                config.LauncherHotkey = "Alt+Space";
            }

            if (config.ScreenshotHotkey is null)
            {
                config.ScreenshotHotkey = "Alt+S";
            }

            config.CustomAppsFolder ??= string.Empty;
            config.AdditionalFolders ??= new List<string>();
            config.CustomCommands ??= new List<CustomCommandConfig>();
            config.MaxResults = Math.Clamp(config.MaxResults <= 0 ? 7 : config.MaxResults, 1, 20);

            config.Appearance ??= new AppearanceConfig();
            config.Appearance.WindowCornerRadius = Math.Clamp(config.Appearance.WindowCornerRadius, 0.0, 20.0);
            config.Appearance.BackgroundOpacity = Math.Clamp(config.Appearance.BackgroundOpacity, 0.50, 1.0);
            config.Appearance.ListMaxHeight = Math.Clamp(config.Appearance.ListMaxHeight, 220.0, 700.0);
            config.Appearance.WindowWidth = Math.Clamp(config.Appearance.WindowWidth, 560.0, 920.0);
            config.Appearance.ListFontSize = Math.Clamp(
                config.Appearance.ListFontSize <= 0 ? 14.5 : config.Appearance.ListFontSize,
                11.0,
                22.0);
            config.Appearance.ListIconSize = Math.Clamp(
                config.Appearance.ListIconSize <= 0 ? 32.0 : config.Appearance.ListIconSize,
                20.0,
                48.0);

            config.Features ??= new FeaturesConfig();

            foreach (CustomCommandConfig cmd in config.CustomCommands)
            {
                cmd.Aliases ??= new List<string>();
            }
        }
    }
}
