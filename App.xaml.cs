using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Xtray.Models;
using Xtray.Services;
using Xtray.ViewModels;
using Xtray.Views;

namespace Xtray
{
    /// <summary>
    /// Application entry point managing single-instance lock, background tray lifecycle, global hotkeys, and startup indexing.
    /// </summary>
    public partial class App : Application
    {
        private Mutex? _singleInstanceMutex;
        private ConfigService? _configService;
        private AppConfig? _config;
        private HotkeyService? _hotkeyService;
        private TrayIconService? _trayIconService;
        private LauncherWindow? _launcherWindow;
        private SettingsWindow? _settingsWindow;
        private MainViewModel? _mainViewModel;
        private ExecutionService? _executionService;
        private AppIndexerService? _indexerService;
        private IconService? _iconService;
        private ProfileService? _profileService;
        private SearchEngineService? _searchEngine;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _singleInstanceMutex = new Mutex(initiallyOwned: true, name: "Local\\Xtray_Launcher_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                Shutdown();
                return;
            }

            RegisterGlobalExceptionHandlers();

            _configService = new ConfigService();
            _config = _configService.LoadOrCreate();

            var statsService = new StatsService();
            _iconService = new IconService();
            _searchEngine = new SearchEngineService(statsService);
            _executionService = new ExecutionService();
            _profileService = new ProfileService(_config, _iconService);

            _indexerService = new AppIndexerService(_config, _iconService);
            _mainViewModel = new MainViewModel(_indexerService, _searchEngine, statsService, _executionService, _profileService, _config);

            _launcherWindow = new LauncherWindow(_mainViewModel);

            _trayIconService = new TrayIconService(
                _config.LauncherHotkey,
                onOpen: () => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _hotkeyService?.RetryPendingRegistrations();
                    _launcherWindow.ShowLauncher();
                })),
                onSettings: () => Dispatcher.BeginInvoke(new Action(OpenSettings)),
                onReindex: () =>
                {
                    _hotkeyService?.RetryPendingRegistrations();
                    _ = _mainViewModel.ReindexAsync(notifyUser: true);
                },
                onExit: ExitApplication);

            _mainViewModel.RequestOpenSettings += () =>
            {
                Dispatcher.BeginInvoke(new Action(OpenSettings));
            };

            _mainViewModel.RequestNotification += (title, message) =>
            {
                Dispatcher.BeginInvoke(new Action(() => _trayIconService?.ShowNotification(title, message)));
            };

            _hotkeyService = new HotkeyService();
            RegisterConfiguredHotkeys(_config);
            SystemEvents.SessionSwitch += OnSessionSwitch;

            _ = _mainViewModel.ReindexAsync();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _hotkeyService?.Dispose();
            _trayIconService?.Dispose();

            if (_singleInstanceMutex is not null)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch
                {
                    // Mutex may not be owned if secondary instance exited early.
                }

                _singleInstanceMutex.Dispose();
            }

            base.OnExit(e);
        }

        private void RegisterConfiguredHotkeys(AppConfig config)
        {
            if (_hotkeyService is null || _launcherWindow is null || _executionService is null)
            {
                return;
            }

            var registrationErrors = new List<string>();

            if (!_hotkeyService.TryRegister(config.LauncherHotkey, () => _launcherWindow.ToggleLauncher(), out string? launcherErr))
            {
                if (!string.IsNullOrWhiteSpace(launcherErr))
                {
                    registrationErrors.Add(launcherErr);
                }
            }

            if (!string.IsNullOrWhiteSpace(config.ScreenshotHotkey))
            {
                if (!_hotkeyService.TryRegister(config.ScreenshotHotkey, TriggerScreenshotFromHotkey, out string? shotErr))
                {
                    if (!string.IsNullOrWhiteSpace(shotErr))
                    {
                        registrationErrors.Add(shotErr);
                    }
                }
            }

            if (config.CustomCommands is not null)
            {
                foreach (CustomCommandConfig cmd in config.CustomCommands)
                {
                    if (string.IsNullOrWhiteSpace(cmd.Hotkey) || string.IsNullOrWhiteSpace(cmd.Command))
                    {
                        continue;
                    }

                    CustomCommandConfig captured = cmd;
                    if (!_hotkeyService.TryRegister(captured.Hotkey, () => ExecuteCustomCommandHotkey(captured), out string? cmdErr))
                    {
                        if (!string.IsNullOrWhiteSpace(cmdErr))
                        {
                            registrationErrors.Add(cmdErr);
                        }
                    }
                }
            }

            if (registrationErrors.Count > 0)
            {
                string joined = string.Join(" | ", registrationErrors);
                LogMessage("HotkeyRegistration", joined);

                if (!_hotkeyService.FallbackHookActive)
                {
                    _trayIconService?.ShowNotification("Xtray: горячие клавиши", string.Join("\n", registrationErrors));
                }
            }
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                Dispatcher.BeginInvoke(new Action(() => _hotkeyService?.RetryPendingRegistrations()));
            }
        }

        private async void TriggerScreenshotFromHotkey()
        {
            if (_executionService is null)
            {
                return;
            }

            if (_launcherWindow is not null && _launcherWindow.IsVisible)
            {
                _launcherWindow.HideLauncher();
            }

            (bool success, string? error) = await _executionService.TriggerScreenshotAsync();
            if (!success && !string.IsNullOrWhiteSpace(error))
            {
                _trayIconService?.ShowNotification("Ошибка скриншота", error);
            }
        }

        private async void ExecuteCustomCommandHotkey(CustomCommandConfig cmd)
        {
            if (_executionService is null)
            {
                return;
            }

            var entry = new AppEntry
            {
                Id = $"custom:{cmd.Name.Trim().ToLowerInvariant()}",
                Name = cmd.Name,
                ExecutablePath = Environment.ExpandEnvironmentVariables(cmd.Command.Trim()),
                Arguments = cmd.Arguments ?? string.Empty,
                WorkingDirectory = string.IsNullOrWhiteSpace(cmd.WorkingDirectory)
                    ? string.Empty
                    : Environment.ExpandEnvironmentVariables(cmd.WorkingDirectory.Trim()),
                EntryType = AppEntryType.CustomCommand,
                RunAsAdmin = cmd.RunAsAdmin
            };

            (bool success, string? error) = await _executionService.ExecuteAsync(entry);
            if (!success && !string.IsNullOrWhiteSpace(error))
            {
                _trayIconService?.ShowNotification("Ошибка команды", error);
            }
        }

        private void OpenSettings()
        {
            if (_config is null || _configService is null || _mainViewModel is null || _indexerService is null || _profileService is null || _searchEngine is null)
            {
                return;
            }

            if (_settingsWindow is not null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                {
                    _settingsWindow.WindowState = WindowState.Normal;
                }

                _settingsWindow.Activate();
                return;
            }

            if (_launcherWindow is not null && _launcherWindow.IsVisible)
            {
                _launcherWindow.HideLauncher();
            }

            IReadOnlyList<AppEntry> basePreviewEntries = _searchEngine
                .Search(string.Empty, _indexerService.Entries, maxResults: 4)
                .Select(r => r.Entry)
                .ToList();

            var settingsViewModel = new SettingsViewModel(
                _config,
                _indexerService.Entries,
                basePreviewEntries,
                _profileService,
                onLiveAppearanceChanged: () =>
                {
                    _mainViewModel.RefreshAppearance();
                    _launcherWindow?.RefreshIndicatorPosition();
                },
                onSaved: (hotkeysChanged, reindexNeeded) =>
                {
                    _configService.Save(_config);
                    _mainViewModel.RefreshProfiles(resetToBase: true);
                    _mainViewModel.RefreshAppearance();

                    if (hotkeysChanged)
                    {
                        _hotkeyService?.UnregisterAll();
                        RegisterConfiguredHotkeys(_config);
                        _trayIconService?.UpdateHotkeyTooltip(_config.LauncherHotkey);
                    }

                    if (reindexNeeded)
                    {
                        _ = _mainViewModel.ReindexAsync(notifyUser: false);
                    }
                },
                onReindexRequested: () =>
                {
                    _ = _mainViewModel.ReindexAsync(notifyUser: true);
                });

            _settingsWindow = new SettingsWindow(settingsViewModel);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        private void ExitApplication()
        {
            _settingsWindow?.Close();
            _launcherWindow?.AllowShutdown();
            _launcherWindow?.Close();
            Shutdown();
        }

        private void RegisterGlobalExceptionHandlers()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledDomainException;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogException("DispatcherUnhandledException", e.Exception);
            _trayIconService?.ShowNotification("Xtray: внутренняя ошибка", e.Exception.Message);
            e.Handled = true;
        }

        private static void OnUnhandledDomainException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                LogException("UnhandledDomainException", ex);
            }
        }

        private static void LogException(string source, Exception ex)
        {
            LogMessage(source, ex.ToString());
        }

        private static void LogMessage(string source, string message)
        {
            try
            {
                string logPath = Path.Combine(AppContext.BaseDirectory, "xtray_error.log");
                string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {message}{Environment.NewLine}";
                File.AppendAllText(logPath, entry);
            }
            catch
            {
                // Ignore logging failures.
            }
        }
    }
}
