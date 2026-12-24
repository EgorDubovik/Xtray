using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Xtray.Models;
using Xtray.Native;

namespace Xtray.Services
{
    /// <summary>
    /// Builds the ordered horizontal profile gallery and resolves profile entries (indexed or custom file paths).
    /// </summary>
    public sealed class ProfileService
    {
        private readonly AppConfig _config;
        private readonly IconService _iconService;
        private readonly Dictionary<string, AppEntry> _customEntryCache =
            new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);

        public ProfileService(AppConfig config, IconService iconService)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        }

        public void ClearCache()
        {
            _customEntryCache.Clear();
        }

        public IReadOnlyList<LauncherProfile> GetOrderedProfiles()
        {
            var ordered = new List<LauncherProfile>();

            if (_config.Profiles is not null)
            {
                IEnumerable<ProfileConfig> leftProfiles = _config.Profiles
                    .Where(p => p.Side == ProfileSide.Left)
                    .OrderByDescending(p => p.Order);

                foreach (ProfileConfig profile in leftProfiles)
                {
                    ordered.Add(new LauncherProfile
                    {
                        Id = profile.Id,
                        Name = profile.Name,
                        IsBase = false,
                        Config = profile
                    });
                }
            }

            ordered.Add(new LauncherProfile
            {
                Id = LauncherProfile.BaseProfileId,
                Name = "Базовый",
                IsBase = true,
                Config = null
            });

            if (_config.Profiles is not null)
            {
                IEnumerable<ProfileConfig> rightProfiles = _config.Profiles
                    .Where(p => p.Side == ProfileSide.Right)
                    .OrderBy(p => p.Order);

                foreach (ProfileConfig profile in rightProfiles)
                {
                    ordered.Add(new LauncherProfile
                    {
                        Id = profile.Id,
                        Name = profile.Name,
                        IsBase = false,
                        Config = profile
                    });
                }
            }

            return ordered;
        }

        public int GetBaseProfileIndex(IReadOnlyList<LauncherProfile> orderedProfiles)
        {
            for (int i = 0; i < orderedProfiles.Count; i++)
            {
                if (orderedProfiles[i].IsBase)
                {
                    return i;
                }
            }

            return 0;
        }

        public IReadOnlyList<AppEntry> ResolveEntriesForProfile(
            LauncherProfile profile,
            IReadOnlyList<AppEntry> allIndexedEntries)
        {
            if (profile.IsBase || profile.Config is null)
            {
                return allIndexedEntries;
            }

            var lookup = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (AppEntry entry in allIndexedEntries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Id) && !lookup.ContainsKey(entry.Id))
                {
                    lookup[entry.Id] = entry;
                }
            }

            var resolved = new List<AppEntry>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (ProfileEntryRef item in profile.Config.Items)
            {
                if (!string.IsNullOrWhiteSpace(item.EntryId) &&
                    lookup.TryGetValue(item.EntryId, out AppEntry? indexed))
                {
                    if (seenIds.Add(indexed.Id))
                    {
                        resolved.Add(indexed);
                    }

                    continue;
                }

                string? candidatePath = !string.IsNullOrWhiteSpace(item.CustomPath)
                    ? item.CustomPath
                    : item.EntryId;

                if (string.IsNullOrWhiteSpace(candidatePath))
                {
                    continue;
                }

                AppEntry? customEntry = GetOrCreateCustomFileEntry(candidatePath, item.DisplayName);
                if (customEntry is not null && seenIds.Add(customEntry.Id))
                {
                    resolved.Add(customEntry);
                }
            }

            return resolved;
        }

        public AppEntry? CreateCustomFileEntry(string rawPath, string? displayNameOverride = null)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return null;
            }

            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                string fullPath = Path.GetFullPath(expanded);
                if (!File.Exists(fullPath))
                {
                    return null;
                }

                string ext = Path.GetExtension(fullPath);
                string? resolvedTarget = null;
                string? iconLocation = null;
                int iconIndex = 0;
                string subtitle;

                if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    ShortcutInfo shortcut = ShellLinkResolver.TryResolveShortcut(fullPath);
                    resolvedTarget = shortcut.TargetPath;
                    iconLocation = shortcut.IconLocation;
                    iconIndex = shortcut.IconIndex;
                    subtitle = !string.IsNullOrWhiteSpace(resolvedTarget)
                        ? resolvedTarget
                        : Path.GetDirectoryName(fullPath) ?? fullPath;
                }
                else if (ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                {
                    (string? urlTarget, string? urlIconFile, int urlIconIndex) = ParseInternetShortcut(fullPath);
                    iconLocation = urlIconFile;
                    iconIndex = urlIconIndex;
                    subtitle = !string.IsNullOrWhiteSpace(urlTarget)
                        ? (urlTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                           urlTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                            ? urlTarget
                            : "Ярлык игры / URL")
                        : "Ярлык игры / URL";
                }
                else
                {
                    subtitle = Path.GetDirectoryName(fullPath) ?? fullPath;
                }

                ImageSource icon = _iconService.ExtractFileIcon(
                                       fullPath,
                                       resolvedTarget,
                                       iconLocation,
                                       iconIndex)
                                   ?? _iconService.CreateSystemActionIcon("default_app");

                string name = !string.IsNullOrWhiteSpace(displayNameOverride)
                    ? displayNameOverride.Trim()
                    : Path.GetFileNameWithoutExtension(fullPath);

                if (string.IsNullOrWhiteSpace(name))
                {
                    name = Path.GetFileName(fullPath);
                }

                var aliases = new List<string>();
                if (!string.IsNullOrWhiteSpace(resolvedTarget))
                {
                    string targetName = Path.GetFileNameWithoutExtension(resolvedTarget);
                    if (!string.IsNullOrWhiteSpace(targetName) &&
                        !targetName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        aliases.Add(targetName);
                    }
                }

                return new AppEntry
                {
                    Id = $"profilefile:{fullPath.ToLowerInvariant()}",
                    Name = name,
                    Subtitle = subtitle,
                    ExecutablePath = fullPath,
                    WorkingDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty,
                    EntryType = AppEntryType.Application,
                    SearchAliases = aliases,
                    Icon = icon
                };
            }
            catch
            {
                return null;
            }
        }

        private AppEntry? GetOrCreateCustomFileEntry(string rawPath, string? displayNameOverride)
        {
            string expanded;
            string fullPath;
            try
            {
                expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                fullPath = Path.GetFullPath(expanded);
            }
            catch
            {
                return null;
            }

            if (!File.Exists(fullPath))
            {
                return null;
            }

            string cacheKey = $"{fullPath}|{displayNameOverride?.Trim() ?? string.Empty}";
            if (_customEntryCache.TryGetValue(cacheKey, out AppEntry? cached))
            {
                return cached;
            }

            AppEntry? created = CreateCustomFileEntry(fullPath, displayNameOverride);
            if (created is not null)
            {
                _customEntryCache[cacheKey] = created;
            }

            return created;
        }

        private static (string? Url, string? IconFile, int IconIndex) ParseInternetShortcut(string urlFilePath)
        {
            string? url = null;
            string? iconFile = null;
            int iconIndex = 0;

            try
            {
                foreach (string rawLine in File.ReadLines(urlFilePath))
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    {
                        url = line.Substring(4).Trim();
                    }
                    else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    {
                        string rawIcon = line.Substring(9).Trim().Trim('"');
                        if (!string.IsNullOrWhiteSpace(rawIcon))
                        {
                            iconFile = Environment.ExpandEnvironmentVariables(rawIcon);
                        }
                    }
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(line.Substring(10).Trim(), out int parsed))
                        {
                            iconIndex = parsed;
                        }
                    }
                }
            }
            catch
            {
                // Ignore unreadable .url shortcut content.
            }

            return (url, iconFile, iconIndex);
        }
    }
}
