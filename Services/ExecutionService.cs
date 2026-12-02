using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Xtray.Models;
using Xtray.Native;

namespace Xtray.Services
{
    /// <summary>
    /// Executes applications, custom commands, and built-in system actions with safe elevation and error handling.
    /// </summary>
    public sealed class ExecutionService
    {
        private const int ErrorCancelled = 1223;
        private const int ErrorElevationRequired = 740;
        private const int RecycleBinAlreadyEmptyHResult = unchecked((int)0x8000FFFF);

        public async Task<(bool Success, string? ErrorMessage)> ExecuteAsync(AppEntry entry)
        {
            if (entry is null)
            {
                return (false, "Элемент запуска не задан.");
            }

            if (entry.EntryType == AppEntryType.SystemAction)
            {
                return await ExecuteSystemActionAsync(entry.SystemActionKey).ConfigureAwait(false);
            }

            return StartProcessSafe(
                entry.ExecutablePath,
                entry.Arguments,
                entry.WorkingDirectory,
                entry.RunAsAdmin);
        }

        public async Task<(bool Success, string? ErrorMessage)> TriggerScreenshotAsync()
        {
            // Give the launcher window a brief moment to hide before Windows captures the screen.
            await Task.Delay(150).ConfigureAwait(false);

            try
            {
                Process.Start(new ProcessStartInfo("ms-screenclip:")
                {
                    UseShellExecute = true
                });
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, $"Не удалось запустить инструмент скриншота: {ex.Message}");
            }
        }

        private async Task<(bool Success, string? ErrorMessage)> ExecuteSystemActionAsync(string? actionKey)
        {
            switch (actionKey?.ToLowerInvariant())
            {
                case "screenshot":
                    return await TriggerScreenshotAsync().ConfigureAwait(false);

                case "restart":
                    try
                    {
                        Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                        return (true, null);
                    }
                    catch (Exception ex)
                    {
                        return (false, $"Не удалось выполнить перезагрузку: {ex.Message}");
                    }

                case "sleep":
                    try
                    {
                        bool ok = NativeMethods.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false);
                        return ok
                            ? (true, null)
                            : (false, "Система отклонила переход в спящий режим.");
                    }
                    catch (Exception ex)
                    {
                        return (false, $"Не удалось перевести ПК в сон: {ex.Message}");
                    }

                case "empty_recycle_bin":
                    try
                    {
                        int hr = await Task.Run(() =>
                            NativeMethods.SHEmptyRecycleBin(
                                IntPtr.Zero,
                                null,
                                NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI)).ConfigureAwait(false);

                        if (hr == 0 || hr == RecycleBinAlreadyEmptyHResult)
                        {
                            return (true, null);
                        }

                        return (false, $"Не удалось очистить корзину (код 0x{hr:X8}).");
                    }
                    catch (Exception ex)
                    {
                        return (false, $"Не удалось очистить корзину: {ex.Message}");
                    }

                default:
                    return (false, $"Неизвестное системное действие: {actionKey}");
            }
        }

        private static (bool Success, string? ErrorMessage) StartProcessSafe(
            string fileName,
            string arguments,
            string workingDirectory,
            bool runAsAdmin)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return (false, "Путь запуска пуст.");
            }

            try
            {
                ProcessStartInfo startInfo = BuildStartInfo(fileName, arguments, workingDirectory, runAsAdmin);
                Process.Start(startInfo);
                return (true, null);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                // User dismissed the UAC prompt; treat as intentional cancellation.
                return (true, null);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorElevationRequired && !runAsAdmin)
            {
                try
                {
                    ProcessStartInfo elevatedInfo = BuildStartInfo(fileName, arguments, workingDirectory, runAsAdmin: true);
                    Process.Start(elevatedInfo);
                    return (true, null);
                }
                catch (Win32Exception innerEx) when (innerEx.NativeErrorCode == ErrorCancelled)
                {
                    return (true, null);
                }
                catch (Exception innerEx)
                {
                    return (false, $"Требуются права администратора: {innerEx.Message}");
                }
            }
            catch (Exception ex)
            {
                return (false, $"Не удалось запустить '{fileName}': {ex.Message}");
            }
        }

        private static ProcessStartInfo BuildStartInfo(
            string fileName,
            string arguments,
            string workingDirectory,
            bool runAsAdmin)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? string.Empty,
                UseShellExecute = true
            };

            if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            {
                psi.WorkingDirectory = workingDirectory;
            }

            if (runAsAdmin)
            {
                psi.Verb = "runas";
            }

            return psi;
        }
    }
}
