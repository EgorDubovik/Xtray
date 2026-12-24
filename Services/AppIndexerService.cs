using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using Microsoft.Win32;
using Xtray.Models;
using Xtray.Native;

namespace Xtray.Services
{
    /// <summary>
    /// Asynchronously indexes Start Menu shortcuts, executables, configured custom folders, custom commands, and system actions.
    /// </summary>
    public sealed class AppIndexerService
    {
        private static readonly HashSet<string> ExcludedStartMenuFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Administrative Tools",
            "Windows Administrative Tools",
            "Администрирование",
            "System Tools",
            "Windows System",
            "Служебные — Windows",
            "Средства Windows",
            "Accessories",
            "Windows Accessories",
            "Стандартные — Windows",
            "Accessibility",
            "Windows Ease of Access",
            "Специальные возможности",
            "Windows PowerShell",
            "Maintenance",
            "Обслуживание",
            "Windows Kits"
        };

        private static readonly HashSet<string> ExcludedStartMenuShellNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "File Explorer",
            "Control Panel",
            "Run",
            "Administrative Tools",
            "Command Prompt",
            "Task Manager",
            "Проводник",
            "Панель управления",
            "Выполнить",
            "Командная строка",
            "Диспетчер задач"
        };

        private static readonly HashSet<string> ExcludedTargetExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".msc", ".cpl", ".chm", ".hlp", ".pdf", ".txt", ".html", ".htm",
            ".url", ".rtf", ".doc", ".docx", ".bat", ".cmd", ".vbs", ".ps1", ".inf"
        };

        private static readonly string[] ExcludedDocNameSuffixes =
        {
            " Help",
            " Help Guide",
            " Manual",
            " Documentation",
            " Documentation (Dark)",
            " FAQ",
            " Release Notes",
            " Revision History",
            " Example Scripts",
            " Readme"
        };

        private static readonly string[] ExcludedAppsFolderAumidPrefixes =
        {
            // System32 / SysWOW64 / Windows Known Folder GUIDs
            "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\\",
            "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}\\",
            "{F38BF404-1D43-42F2-9305-67DE0B28FC23}\\",

            // Built-in Windows service UWP apps
            "MicrosoftWindows.Client.CBS_",
            "MicrosoftWindows.Client.CoreAI_",
            "Microsoft.WindowsFeedbackHub_",
            "Microsoft.GetHelp_",
            "Microsoft.Getstarted_",
            "MicrosoftCorporationII.QuickAssist_",
            "Microsoft.SecHealthUI_"
        };

        private static readonly HashSet<string> ExcludedSteamAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "228980" // Steamworks Common Redistributables
        };

        private static readonly Regex SteamPathRegex = new Regex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SteamAppIdRegex = new Regex("\"appid\"\\s+\"(\\d+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SteamNameRegex = new Regex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SteamInstallDirRegex = new Regex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SteamStateFlagsRegex = new Regex("\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Sha1HexRegex = new Regex("^[0-9a-fA-F]{40}$", RegexOptions.Compiled);

        private readonly AppConfig _config;
        private readonly IconService _iconService;
        private readonly SemaphoreSlim _scanLock = new SemaphoreSlim(1, 1);
        private volatile IReadOnlyList<AppEntry> _entries = Array.Empty<AppEntry>();

        public AppIndexerService(AppConfig config, IconService iconService)
        {
            _config = config;
            _iconService = iconService;
        }

        public IReadOnlyList<AppEntry> Entries => _entries;

        public event EventHandler? IndexUpdated;

        public async Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
        {
            await _scanLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                IReadOnlyList<AppEntry> scanned = await Task.Run(() => BuildIndex(cancellationToken), cancellationToken)
                    .ConfigureAwait(false);

                _entries = scanned;
                IndexUpdated?.Invoke(this, EventArgs.Empty);
                return scanned;
            }
            finally
            {
                _scanLock.Release();
            }
        }

        private IReadOnlyList<AppEntry> BuildIndex(CancellationToken cancellationToken)
        {
            var results = new List<AppEntry>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenNameTargetPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenAppNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddSystemActions(results, seenIds);
            AddCustomCommands(results, seenIds);

            foreach ((string root, bool isStartMenu) in GetScanRoots())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ScanDirectorySafe(root, isStartMenu, results, seenIds, seenNameTargetPairs, seenAppNames, cancellationToken);
            }

            if (_config.Features.IndexAppsFolder)
            {
                AddAppsFolderEntries(results, seenIds, seenAppNames, cancellationToken);
            }

            if (_config.Features.IndexSteamGames)
            {
                AddSteamGameEntries(results, seenIds, seenAppNames, cancellationToken);
            }

            return results;
        }

        private void AddSystemActions(List<AppEntry> results, HashSet<string> seenIds)
        {
            AddSystemAction(
                results,
                seenIds,
                key: "xtray_settings",
                name: "Настройки Xtray",
                subtitle: "Настройки • Внешний вид, функции и индексация",
                aliases: new[] { "settings", "config", "preferences", "настройки", "параметры", "оформление", "конфиг" });
            AddSystemAction(
                results,
                seenIds,
                key: "screenshot",
                name: "Скриншот области экрана",
                subtitle: "Системное действие • Ножницы (ms-screenclip:)",
                aliases: new[] { "screenshot", "snip", "screenclip", "capture", "скриншот", "снимок экрана", "ножницы", "экран" });

            AddSystemAction(
                results,
                seenIds,
                key: "restart",
                name: "Перезагрузка ПК",
                subtitle: "Системное действие • Перезагрузить компьютер",
                aliases: new[] { "restart", "reboot", "перезагрузка", "перезагрузить", "рестарт" });

            AddSystemAction(
                results,
                seenIds,
                key: "sleep",
                name: "Сон",
                subtitle: "Системное действие • Перевести ПК в спящий режим",
                aliases: new[] { "sleep", "suspend", "standby", "спящий режим", "сон", "усыпить" });

            AddSystemAction(
                results,
                seenIds,
                key: "empty_recycle_bin",
                name: "Очистить корзину",
                subtitle: "Системное действие • Удалить все файлы из корзины",
                aliases: new[] { "empty recycle bin", "recycle bin", "trash", "clean", "очистить корзину", "корзина" });
        }

        private void AddSystemAction(
            List<AppEntry> results,
            HashSet<string> seenIds,
            string key,
            string name,
            string subtitle,
            string[] aliases)
        {
            string id = $"system:{key}";
            if (!seenIds.Add(id))
            {
                return;
            }

            results.Add(new AppEntry
            {
                Id = id,
                Name = name,
                Subtitle = subtitle,
                ExecutablePath = key,
                EntryType = AppEntryType.SystemAction,
                SystemActionKey = key,
                SearchAliases = aliases,
                Icon = _iconService.CreateSystemActionIcon(key)
            });
        }

        private void AddCustomCommands(List<AppEntry> results, HashSet<string> seenIds)
        {
            if (_config.CustomCommands is null)
            {
                return;
            }

            foreach (CustomCommandConfig cmd in _config.CustomCommands)
            {
                if (string.IsNullOrWhiteSpace(cmd.Name) || string.IsNullOrWhiteSpace(cmd.Command))
                {
                    continue;
                }

                string expandedCommand = Environment.ExpandEnvironmentVariables(cmd.Command.Trim());
                string id = $"custom:{cmd.Name.Trim().ToLowerInvariant()}";
                if (!seenIds.Add(id))
                {
                    continue;
                }

                ImageSource? icon = File.Exists(expandedCommand)
                    ? _iconService.ExtractFileIcon(expandedCommand)
                    : null;

                icon ??= _iconService.CreateSystemActionIcon("custom");

                string subtitle = string.IsNullOrWhiteSpace(cmd.Arguments)
                    ? expandedCommand
                    : $"{expandedCommand} {cmd.Arguments}";

                results.Add(new AppEntry
                {
                    Id = id,
                    Name = cmd.Name.Trim(),
                    Subtitle = subtitle,
                    ExecutablePath = expandedCommand,
                    Arguments = cmd.Arguments ?? string.Empty,
                    WorkingDirectory = string.IsNullOrWhiteSpace(cmd.WorkingDirectory)
                        ? string.Empty
                        : Environment.ExpandEnvironmentVariables(cmd.WorkingDirectory.Trim()),
                    EntryType = AppEntryType.CustomCommand,
                    RunAsAdmin = cmd.RunAsAdmin,
                    SearchAliases = cmd.Aliases?.ToArray() ?? Array.Empty<string>(),
                    Icon = icon
                });
            }
        }

        private IEnumerable<(string Path, bool IsStartMenu)> GetScanRoots()
        {
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roots = new List<(string Path, bool IsStartMenu)>();

            void TryAddRoot(string? rawPath, bool isStartMenu)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    return;
                }

                try
                {
                    string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                    string fullPath = Path.GetFullPath(expanded);
                    if (Directory.Exists(fullPath) && seenPaths.Add(fullPath))
                    {
                        roots.Add((fullPath, isStartMenu));
                    }
                }
                catch
                {
                    // Ignore malformed or inaccessible root paths.
                }
            }

            TryAddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), isStartMenu: true);
            TryAddRoot(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), isStartMenu: true);
            TryAddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), isStartMenu: true);
            TryAddRoot(Environment.GetFolderPath(Environment.SpecialFolder.Programs), isStartMenu: true);
            TryAddRoot(_config.CustomAppsFolder, isStartMenu: false);

            if (_config.AdditionalFolders is not null)
            {
                foreach (string folder in _config.AdditionalFolders)
                {
                    TryAddRoot(folder, isStartMenu: false);
                }
            }

            return roots;
        }

        private void ScanDirectorySafe(
            string rootDirectory,
            bool isStartMenu,
            List<AppEntry> results,
            HashSet<string> seenIds,
            HashSet<string> seenNameTargetPairs,
            HashSet<string> seenAppNames,
            CancellationToken cancellationToken)
        {
            var pending = new Stack<string>();
            var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            pending.Push(rootDirectory);

            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string currentDir = pending.Pop();

                if (!visitedDirs.Add(currentDir))
                {
                    continue;
                }

                IEnumerable<string> subDirs;
                try
                {
                    subDirs = Directory.EnumerateDirectories(currentDir);
                    foreach (string subDir in subDirs)
                    {
                        try
                        {
                            FileAttributes attrs = File.GetAttributes(subDir);
                            if ((attrs & FileAttributes.ReparsePoint) != 0)
                            {
                                continue;
                            }

                            if (isStartMenu)
                            {
                                string folderName = Path.GetFileName(subDir);
                                if (ExcludedStartMenuFolders.Contains(folderName))
                                {
                                    continue;
                                }
                            }

                            pending.Push(subDir);
                        }
                        catch
                        {
                            // Skip inaccessible subdirectories.
                        }
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException
                                           or DirectoryNotFoundException
                                           or PathTooLongException
                                           or IOException
                                           or SecurityException)
                {
                    continue;
                }

                IEnumerable<string> files;
                try
                {
                    files = Directory.EnumerateFiles(currentDir);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException
                                           or DirectoryNotFoundException
                                           or PathTooLongException
                                           or IOException
                                           or SecurityException)
                {
                    continue;
                }

                foreach (string filePath in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string ext = Path.GetExtension(filePath);
                    bool isShortcut = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase);
                    bool isExecutable = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase);

                    if (!isShortcut && !isExecutable)
                    {
                        continue;
                    }

                    AppEntry? entry = TryCreateAppEntry(filePath, isShortcut, isStartMenu, seenIds, seenNameTargetPairs, seenAppNames);
                    if (entry is not null)
                    {
                        results.Add(entry);
                    }
                }
            }
        }

        private AppEntry? TryCreateAppEntry(
            string filePath,
            bool isShortcut,
            bool isFromStartMenu,
            HashSet<string> seenIds,
            HashSet<string> seenNameTargetPairs,
            HashSet<string> seenAppNames)
        {
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                string normalizedId = fullPath.ToLowerInvariant();
                if (!seenIds.Add(normalizedId))
                {
                    return null;
                }

                string name = Path.GetFileNameWithoutExtension(fullPath);
                if (string.IsNullOrWhiteSpace(name))
                {
                    return null;
                }

                ShortcutInfo? shortcut = isShortcut ? ShellLinkResolver.TryResolveShortcut(fullPath) : null;
                string? resolvedTarget = shortcut?.TargetPath;

                if (IsExcludedSystemOrNoiseEntry(name, resolvedTarget, isFromStartMenu))
                {
                    return null;
                }

                if (!string.IsNullOrWhiteSpace(resolvedTarget))
                {
                    string pairKey = $"{name}|{resolvedTarget}";
                    if (!seenNameTargetPairs.Add(pairKey))
                    {
                        return null;
                    }
                }

                seenAppNames.Add(name);

                string subtitle = !string.IsNullOrWhiteSpace(resolvedTarget)
                    ? resolvedTarget
                    : Path.GetDirectoryName(fullPath) ?? fullPath;

                ImageSource icon = _iconService.ExtractFileIcon(
                                       fullPath,
                                       resolvedTarget,
                                       shortcut?.IconLocation,
                                       shortcut?.IconIndex ?? 0)
                                   ?? _iconService.CreateSystemActionIcon("default_app");

                var aliases = new List<string>();
                if (!string.IsNullOrWhiteSpace(resolvedTarget))
                {
                    string targetFileName = Path.GetFileNameWithoutExtension(resolvedTarget);
                    if (!string.IsNullOrWhiteSpace(targetFileName) &&
                        !targetFileName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        aliases.Add(targetFileName);
                    }
                }

                return new AppEntry
                {
                    Id = normalizedId,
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

        private void AddAppsFolderEntries(
            List<AppEntry> results,
            HashSet<string> seenIds,
            HashSet<string> seenAppNames,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<AppsFolderItem> items = AppsFolderEnumerator.Enumerate(cancellationToken);
            foreach (AppsFolderItem item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Aumid))
                {
                    continue;
                }

                if (seenAppNames.Contains(item.Name))
                {
                    continue;
                }

                if (item.Aumid.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    item.Aumid.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (_config.Features.FilterSystemUtilities && IsExcludedAppsFolderAumid(item.Aumid))
                {
                    continue;
                }

                string aumidExt = Path.GetExtension(item.Aumid);
                if (!string.IsNullOrEmpty(aumidExt) && ExcludedTargetExtensions.Contains(aumidExt))
                {
                    continue;
                }

                if (IsExcludedSystemOrNoiseEntry(item.Name, resolvedTarget: null, isFromStartMenu: true))
                {
                    continue;
                }

                string id = $"appsfolder:{item.Aumid.ToLowerInvariant()}";
                if (!seenIds.Add(id))
                {
                    continue;
                }

                seenAppNames.Add(item.Name);

                results.Add(new AppEntry
                {
                    Id = id,
                    Name = item.Name,
                    Subtitle = item.Aumid.Contains('!') ? "Приложение Windows" : item.Aumid,
                    ExecutablePath = "explorer.exe",
                    Arguments = $"\"shell:AppsFolder\\{item.Aumid}\"",
                    EntryType = AppEntryType.Application,
                    Icon = item.Icon ?? _iconService.CreateSystemActionIcon("default_app")
                });
            }
        }

        private static bool IsExcludedAppsFolderAumid(string aumid)
        {
            foreach (string prefix in ExcludedAppsFolderAumidPrefixes)
            {
                if (aumid.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void AddSteamGameEntries(
            List<AppEntry> results,
            HashSet<string> seenIds,
            HashSet<string> seenAppNames,
            CancellationToken cancellationToken)
        {
            string? steamRoot = TryFindSteamRoot();
            if (string.IsNullOrWhiteSpace(steamRoot))
            {
                return;
            }

            foreach (string libraryFolder in GetSteamLibraryFolders(steamRoot))
            {
                cancellationToken.ThrowIfCancellationRequested();

                string steamAppsDir = Path.Combine(libraryFolder, "steamapps");
                if (!Directory.Exists(steamAppsDir))
                {
                    continue;
                }

                IEnumerable<string> manifestFiles;
                try
                {
                    manifestFiles = Directory.EnumerateFiles(steamAppsDir, "appmanifest_*.acf");
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException
                                           or DirectoryNotFoundException
                                           or PathTooLongException
                                           or IOException
                                           or SecurityException)
                {
                    continue;
                }

                foreach (string manifestPath in manifestFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        string content = File.ReadAllText(manifestPath, Encoding.UTF8);

                        string appId = MatchGroup(SteamAppIdRegex, content);
                        string name = MatchGroup(SteamNameRegex, content).Trim();
                        string installDir = MatchGroup(SteamInstallDirRegex, content).Trim();
                        string stateFlagsRaw = MatchGroup(SteamStateFlagsRegex, content);

                        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name))
                        {
                            continue;
                        }

                        if (int.TryParse(stateFlagsRaw, out int stateFlags) && (stateFlags & 4) == 0)
                        {
                            continue;
                        }

                        if (IsExcludedSteamApp(appId, name) || seenAppNames.Contains(name))
                        {
                            continue;
                        }

                        string id = $"steam:{appId}";
                        if (!seenIds.Add(id))
                        {
                            continue;
                        }

                        seenAppNames.Add(name);

                        var aliases = new List<string>();
                        if (!string.IsNullOrWhiteSpace(installDir) &&
                            !installDir.Equals(name, StringComparison.OrdinalIgnoreCase))
                        {
                            aliases.Add(installDir);
                        }

                        string cleanedName = name.Replace("™", string.Empty).Replace("®", string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(cleanedName) &&
                            !cleanedName.Equals(name, StringComparison.OrdinalIgnoreCase))
                        {
                            aliases.Add(cleanedName);
                        }

                        ImageSource icon = TryResolveSteamGameIcon(steamRoot, appId)
                                           ?? _iconService.CreateSystemActionIcon("steam_game");

                        results.Add(new AppEntry
                        {
                            Id = id,
                            Name = name,
                            Subtitle = "Игра Steam",
                            ExecutablePath = $"steam://rungameid/{appId}",
                            Arguments = string.Empty,
                            WorkingDirectory = string.Empty,
                            EntryType = AppEntryType.Application,
                            SearchAliases = aliases,
                            Icon = icon
                        });
                    }
                    catch
                    {
                        // Ignore malformed or inaccessible appmanifest files.
                    }
                }
            }
        }

        private static string? TryFindSteamRoot()
        {
            string?[] candidates =
            {
                ReadRegistryString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
            };

            foreach (string? raw in candidates)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                try
                {
                    string normalized = Path.GetFullPath(raw.Trim().Replace('/', Path.DirectorySeparatorChar));
                    if (Directory.Exists(normalized))
                    {
                        return normalized;
                    }
                }
                catch
                {
                    // Try next candidate path.
                }
            }

            return null;
        }

        private static string? ReadRegistryString(RegistryKey root, string subKey, string valueName)
        {
            try
            {
                using RegistryKey? key = root.OpenSubKey(subKey);
                return key?.GetValue(valueName) as string;
            }
            catch
            {
                return null;
            }
        }

        private static IReadOnlyList<string> GetSteamLibraryFolders(string steamRoot)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var folders = new List<string>();

            void TryAddFolder(string? rawPath)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    return;
                }

                try
                {
                    string unescaped = rawPath.Replace(@"\\", @"\").Replace('/', Path.DirectorySeparatorChar).Trim();
                    string fullPath = Path.GetFullPath(unescaped);
                    if (Directory.Exists(Path.Combine(fullPath, "steamapps")) && seen.Add(fullPath))
                    {
                        folders.Add(fullPath);
                    }
                }
                catch
                {
                    // Skip invalid library folder paths.
                }
            }

            TryAddFolder(steamRoot);

            string vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                try
                {
                    string vdfContent = File.ReadAllText(vdfPath, Encoding.UTF8);
                    foreach (Match match in SteamPathRegex.Matches(vdfContent))
                    {
                        if (match.Groups.Count > 1)
                        {
                            TryAddFolder(match.Groups[1].Value);
                        }
                    }
                }
                catch
                {
                    // Ignore unreadable VDF files and rely on steamRoot.
                }
            }

            return folders;
        }

        private ImageSource? TryResolveSteamGameIcon(string steamRoot, string appId)
        {
            string appCacheDir = Path.Combine(steamRoot, "appcache", "librarycache", appId);
            if (Directory.Exists(appCacheDir))
            {
                try
                {
                    foreach (string jpgPath in Directory.EnumerateFiles(appCacheDir, "*.jpg"))
                    {
                        string hash = Path.GetFileNameWithoutExtension(jpgPath);
                        if (!Sha1HexRegex.IsMatch(hash))
                        {
                            continue;
                        }

                        string icoPath = Path.Combine(steamRoot, "steam", "games", $"{hash}.ico");
                        if (File.Exists(icoPath))
                        {
                            ImageSource? icoIcon = _iconService.LoadImageFileIcon(icoPath);
                            if (icoIcon is not null)
                            {
                                return icoIcon;
                            }
                        }

                        ImageSource? jpgIcon = _iconService.LoadImageFileIcon(jpgPath);
                        if (jpgIcon is not null)
                        {
                            return jpgIcon;
                        }
                    }
                }
                catch
                {
                    // Fall through to legacy icon path.
                }
            }

            string legacyIconPath = Path.Combine(steamRoot, "appcache", "librarycache", $"{appId}_icon.jpg");
            return _iconService.LoadImageFileIcon(legacyIconPath);
        }

        private static bool IsExcludedSteamApp(string appId, string name)
        {
            if (ExcludedSteamAppIds.Contains(appId))
            {
                return true;
            }

            return name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Redistributables", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Dedicated Server", StringComparison.OrdinalIgnoreCase);
        }

        private static string MatchGroup(Regex regex, string input)
        {
            Match match = regex.Match(input);
            return match.Success && match.Groups.Count > 1 ? match.Groups[1].Value : string.Empty;
        }

        private static bool IsExcludedSystemOrNoiseEntry(string name, string? resolvedTarget, bool isFromStartMenu)
        {
            // Self-exclusion: never list Xtray inside itself.
            if (name.Equals("Xtray", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(resolvedTarget))
            {
                string targetFile = Path.GetFileName(resolvedTarget);
                if (targetFile.Equals("Xtray.exe", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string targetExt = Path.GetExtension(resolvedTarget);
                if (ExcludedTargetExtensions.Contains(targetExt))
                {
                    return true;
                }

                string windowsDir = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows))
                    .TrimEnd(Path.DirectorySeparatorChar);

                string fullTarget;
                try
                {
                    fullTarget = Path.GetFullPath(resolvedTarget);
                }
                catch
                {
                    fullTarget = resolvedTarget;
                }

                string system32Dir = windowsDir + Path.DirectorySeparatorChar + "System32" + Path.DirectorySeparatorChar;
                string sysWow64Dir = windowsDir + Path.DirectorySeparatorChar + "SysWOW64" + Path.DirectorySeparatorChar;

                if (fullTarget.StartsWith(system32Dir, StringComparison.OrdinalIgnoreCase) ||
                    fullTarget.StartsWith(sysWow64Dir, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string? targetDir = Path.GetDirectoryName(fullTarget)?.TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(targetDir, windowsDir, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (isFromStartMenu)
            {
                if (ExcludedStartMenuShellNames.Contains(name))
                {
                    return true;
                }

                if (name.Equals("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Uninstall ", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Удалить ", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Деинсталлировать ", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains(" uninstall", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("uninstaller", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                foreach (string suffix in ExcludedDocNameSuffixes)
                {
                    if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
