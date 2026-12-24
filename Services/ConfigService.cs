using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
                Profiles = new List<ProfileConfig>(),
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
            config.Profiles ??= new List<ProfileConfig>();
            config.MaxResults = Math.Clamp(config.MaxResults <= 0 ? 7 : config.MaxResults, 1, 20);

            config.Appearance ??= new AppearanceConfig();
            config.Appearance.WindowCornerRadius = Math.Clamp(config.Appearance.WindowCornerRadius, 0.0, 20.0);
            config.Appearance.BackgroundOpacity = Math.Clamp(config.Appearance.BackgroundOpacity, 0.50, 1.0);
            config.Appearance.ListMaxHeight = Math.Clamp(config.Appearance.ListMaxHeight, 220.0, 700.0);
            config.Appearance.WindowWidth = Math.Clamp(config.Appearance.WindowWidth, 560.0, 920.0);
            double rawScale = config.Appearance.ListScalePercent <= 0 ? 100.0 : config.Appearance.ListScalePercent;
            config.Appearance.ListScalePercent = Math.Clamp(Math.Round(rawScale / 10.0) * 10.0, 70.0, 150.0);

            config.Features ??= new FeaturesConfig();

            foreach (CustomCommandConfig cmd in config.CustomCommands)
            {
                cmd.Aliases ??= new List<string>();
            }

            NormalizeProfiles(config.Profiles);
        }

        private static void NormalizeProfiles(List<ProfileConfig> profiles)
        {
            var seenProfileIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < profiles.Count; i++)
            {
                ProfileConfig profile = profiles[i];
                if (string.IsNullOrWhiteSpace(profile.Id) ||
                    string.Equals(profile.Id, LauncherProfile.BaseProfileId, StringComparison.OrdinalIgnoreCase) ||
                    !seenProfileIds.Add(profile.Id))
                {
                    string newId;
                    do
                    {
                        newId = Guid.NewGuid().ToString("N");
                    }
                    while (!seenProfileIds.Add(newId));

                    profile.Id = newId;
                }

                profile.Name = string.IsNullOrWhiteSpace(profile.Name)
                    ? $"Профиль {i + 1}"
                    : profile.Name.Trim();

                if (!Enum.IsDefined(typeof(ProfileSide), profile.Side))
                {
                    profile.Side = ProfileSide.Right;
                }

                profile.Items ??= new List<ProfileEntryRef>();
                var seenItemKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var cleanedItems = new List<ProfileEntryRef>();

                foreach (ProfileEntryRef item in profile.Items)
                {
                    if (item is null)
                    {
                        continue;
                    }

                    string? entryId = string.IsNullOrWhiteSpace(item.EntryId) ? null : item.EntryId.Trim();
                    string? customPath = string.IsNullOrWhiteSpace(item.CustomPath) ? null : item.CustomPath.Trim();

                    if (entryId is null && customPath is null)
                    {
                        continue;
                    }

                    string dedupeKey = entryId is not null
                        ? $"id:{entryId}"
                        : $"path:{NormalizePathKey(customPath!)}";

                    if (!seenItemKeys.Add(dedupeKey))
                    {
                        continue;
                    }

                    cleanedItems.Add(new ProfileEntryRef
                    {
                        EntryId = entryId,
                        CustomPath = customPath,
                        DisplayName = item.DisplayName?.Trim() ?? string.Empty
                    });
                }

                profile.Items = cleanedItems;
            }

            NormalizeSideOrder(profiles, ProfileSide.Left);
            NormalizeSideOrder(profiles, ProfileSide.Right);
        }

        private static void NormalizeSideOrder(List<ProfileConfig> profiles, ProfileSide side)
        {
            List<ProfileConfig> sideProfiles = profiles
                .Where(p => p.Side == side)
                .OrderBy(p => p.Order)
                .ToList();

            for (int i = 0; i < sideProfiles.Count; i++)
            {
                sideProfiles[i].Order = i;
            }
        }

        private static string NormalizePathKey(string rawPath)
        {
            try
            {
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(rawPath)).ToLowerInvariant();
            }
            catch
            {
                return rawPath.ToLowerInvariant();
            }
        }
    }
}
