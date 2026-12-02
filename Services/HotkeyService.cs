using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xtray.Native;

namespace Xtray.Services
{
    /// <summary>
    /// Manages global system-wide hotkeys via Win32 RegisterHotKey with automatic retry
    /// and a WH_KEYBOARD_LL fallback hook if RegisterHotKey is temporarily blocked at startup.
    /// </summary>
    public sealed class HotkeyService : IDisposable
    {
        private sealed class HotkeyBinding
        {
            public HotkeyBinding(int id, string hotkeyString, uint modifiers, uint virtualKey, Action callback)
            {
                Id = id;
                HotkeyString = hotkeyString;
                Modifiers = modifiers;
                VirtualKey = virtualKey;
                Callback = callback;
            }

            public int Id { get; }
            public string HotkeyString { get; }
            public uint Modifiers { get; }
            public uint VirtualKey { get; }
            public Action Callback { get; }
            public bool IsRegistered { get; set; }
        }

        private readonly HwndSource _hwndSource;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _retryTimer;
        private readonly List<HotkeyBinding> _bindings = new List<HotkeyBinding>();
        private readonly HashSet<uint> _suppressedKeys = new HashSet<uint>();
        private NativeMethods.LowLevelKeyboardProc? _hookDelegate;
        private IntPtr _keyboardHook = IntPtr.Zero;
        private int _nextId = 1;
        private bool _disposed;

        public HotkeyService()
        {
            _dispatcher = Dispatcher.CurrentDispatcher;

            var parameters = new HwndSourceParameters("XtrayHotkeySink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ParentWindow = NativeMethods.HWND_MESSAGE
            };

            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(WndProc);

            _retryTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _retryTimer.Tick += (_, _) => RetryPendingRegistrations();
        }

        public bool FallbackHookActive => _keyboardHook != IntPtr.Zero;

        public bool TryRegister(string hotkeyString, Action callback, out string? error)
        {
            error = null;
            if (_disposed)
            {
                error = "Сервис горячих клавиш уже освобожден.";
                return false;
            }

            if (callback is null)
            {
                error = "Обработчик горячей клавиши не задан.";
                return false;
            }

            if (!TryParseHotkey(hotkeyString, out uint modifiers, out uint virtualKey, out string? parseError))
            {
                error = parseError;
                return false;
            }

            int id = _nextId++;
            var binding = new HotkeyBinding(id, hotkeyString, modifiers, virtualKey, callback);
            _bindings.Add(binding);

            uint effectiveModifiers = modifiers | NativeMethods.MOD_NOREPEAT;
            if (NativeMethods.RegisterHotKey(_hwndSource.Handle, id, effectiveModifiers, virtualKey))
            {
                binding.IsRegistered = true;
                return true;
            }

            int win32Error = Marshal.GetLastWin32Error();
            EnsureRetryAndFallbackState();

            string fallbackNote = FallbackHookActive
                ? "Активирован резервный перехват клавиш и автоповтор регистрации."
                : "Запущен автоповтор регистрации.";
            error = $"Не удалось сразу зарегистрировать '{hotkeyString}' через RegisterHotKey (Win32 error {win32Error}). {fallbackNote}";
            return false;
        }

        public void RetryPendingRegistrations()
        {
            if (_disposed || _bindings.Count == 0)
            {
                return;
            }

            foreach (HotkeyBinding binding in _bindings)
            {
                if (binding.IsRegistered)
                {
                    continue;
                }

                uint effectiveModifiers = binding.Modifiers | NativeMethods.MOD_NOREPEAT;
                if (NativeMethods.RegisterHotKey(_hwndSource.Handle, binding.Id, effectiveModifiers, binding.VirtualKey))
                {
                    binding.IsRegistered = true;
                }
            }

            EnsureRetryAndFallbackState();
        }

        public void UnregisterAll()
        {
            if (_disposed)
            {
                return;
            }

            _retryTimer.Stop();
            UnhookFallbackKeyboard();

            foreach (HotkeyBinding binding in _bindings)
            {
                if (binding.IsRegistered)
                {
                    NativeMethods.UnregisterHotKey(_hwndSource.Handle, binding.Id);
                }
            }

            _bindings.Clear();
            _suppressedKeys.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            UnregisterAll();
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _disposed = true;
        }

        private void EnsureRetryAndFallbackState()
        {
            bool hasPending = false;
            foreach (HotkeyBinding binding in _bindings)
            {
                if (!binding.IsRegistered)
                {
                    hasPending = true;
                    break;
                }
            }

            if (hasPending)
            {
                if (!_retryTimer.IsEnabled)
                {
                    _retryTimer.Start();
                }

                if (_keyboardHook == IntPtr.Zero)
                {
                    _hookDelegate ??= LowLevelKeyboardCallback;
                    IntPtr hModule = NativeMethods.GetModuleHandle(null);
                    _keyboardHook = NativeMethods.SetWindowsHookEx(
                        NativeMethods.WH_KEYBOARD_LL,
                        _hookDelegate,
                        hModule,
                        0);
                }
            }
            else
            {
                if (_retryTimer.IsEnabled)
                {
                    _retryTimer.Stop();
                }

                UnhookFallbackKeyboard();
                _suppressedKeys.Clear();
            }
        }

        private void UnhookFallbackKeyboard()
        {
            if (_keyboardHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                foreach (HotkeyBinding binding in _bindings)
                {
                    if (binding.Id == id)
                    {
                        handled = true;
                        binding.Callback();
                        break;
                    }
                }
            }

            return IntPtr.Zero;
        }

        private IntPtr LowLevelKeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                uint vk = (uint)Marshal.ReadInt32(lParam);

                if (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP)
                {
                    _suppressedKeys.Remove(vk);
                    return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
                }

                if (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN)
                {
                    uint currentModifiers = GetCurrentModifiers();
                    foreach (HotkeyBinding binding in _bindings)
                    {
                        if (!binding.IsRegistered &&
                            binding.VirtualKey == vk &&
                            binding.Modifiers == currentModifiers)
                        {
                            if (_suppressedKeys.Add(vk))
                            {
                                Action callback = binding.Callback;
                                _dispatcher.BeginInvoke(callback);
                            }

                            return (IntPtr)1;
                        }
                    }
                }
            }

            return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        private static uint GetCurrentModifiers()
        {
            uint mods = NativeMethods.MOD_NONE;
            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0)
            {
                mods |= NativeMethods.MOD_ALT;
            }

            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0)
            {
                mods |= NativeMethods.MOD_CONTROL;
            }

            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0)
            {
                mods |= NativeMethods.MOD_SHIFT;
            }

            if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) & 0x8000) != 0)
            {
                mods |= NativeMethods.MOD_WIN;
            }

            return mods;
        }

        private static bool TryParseHotkey(string hotkeyString, out uint modifiers, out uint virtualKey, out string? error)
        {
            modifiers = NativeMethods.MOD_NONE;
            virtualKey = 0;
            error = null;

            if (string.IsNullOrWhiteSpace(hotkeyString))
            {
                error = "Пустая строка горячей клавиши.";
                return false;
            }

            string[] tokens = hotkeyString.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Key? parsedKey = null;

            foreach (string rawToken in tokens)
            {
                string token = rawToken.Trim();
                switch (token.ToLowerInvariant())
                {
                    case "alt":
                        modifiers |= NativeMethods.MOD_ALT;
                        break;
                    case "ctrl":
                    case "control":
                        modifiers |= NativeMethods.MOD_CONTROL;
                        break;
                    case "shift":
                        modifiers |= NativeMethods.MOD_SHIFT;
                        break;
                    case "win":
                    case "windows":
                    case "super":
                        modifiers |= NativeMethods.MOD_WIN;
                        break;
                    default:
                        if (!TryParseKeyToken(token, out Key key))
                        {
                            error = $"Неизвестная клавиша '{token}' в '{hotkeyString}'.";
                            return false;
                        }

                        parsedKey = key;
                        break;
                }
            }

            if (!parsedKey.HasValue)
            {
                error = $"Не указана основная клавиша в '{hotkeyString}'.";
                return false;
            }

            int vk = KeyInterop.VirtualKeyFromKey(parsedKey.Value);
            if (vk <= 0)
            {
                error = $"Не удалось сопоставить виртуальный код для клавиши '{parsedKey.Value}'.";
                return false;
            }

            virtualKey = (uint)vk;
            return true;
        }

        private static bool TryParseKeyToken(string token, out Key key)
        {
            if (token.Length == 1 && char.IsDigit(token[0]))
            {
                token = "D" + token;
            }
            else if (token.Equals("esc", StringComparison.OrdinalIgnoreCase))
            {
                token = "Escape";
            }
            else if (token.Equals("printscreen", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("prtsc", StringComparison.OrdinalIgnoreCase))
            {
                token = "Snapshot";
            }

            return Enum.TryParse(token, ignoreCase: true, out key) && key != Key.None;
        }
    }
}
