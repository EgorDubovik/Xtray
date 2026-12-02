using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Xtray.Native
{
    /// <summary>
    /// Resolved target and icon metadata for a Windows shortcut (.lnk).
    /// </summary>
    internal sealed record ShortcutInfo(string? TargetPath, string? IconLocation, int IconIndex);

    /// <summary>
    /// Resolves Windows shortcut (.lnk) target paths using pure COM interop without external dependencies.
    /// </summary>
    internal static class ShellLinkResolver
    {
        private const uint StgmRead = 0x00000000;
        private const int MaxPathCapacity = 1024;

        /// <summary>
        /// Attempts to read the target path of a .lnk shortcut. Returns null if the shortcut is protected, virtual, or invalid.
        /// </summary>
        public static string? TryGetTargetPath(string lnkPath)
        {
            return TryResolveShortcut(lnkPath).TargetPath;
        }

        /// <summary>
        /// Attempts to read the target path and explicit icon location of a .lnk shortcut.
        /// </summary>
        public static ShortcutInfo TryResolveShortcut(string lnkPath)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath))
            {
                return new ShortcutInfo(null, null, 0);
            }

            object? comObject = null;
            try
            {
                comObject = new ShellLink();
                if (comObject is not IPersistFile persistFile || comObject is not IShellLinkW shellLink)
                {
                    return new ShortcutInfo(null, null, 0);
                }

                persistFile.Load(lnkPath, StgmRead);

                string? targetPath = null;
                var pathBuffer = new StringBuilder(MaxPathCapacity);
                int hrPath = shellLink.GetPath(pathBuffer, pathBuffer.Capacity, IntPtr.Zero, 0);
                if (hrPath == 0)
                {
                    string resolved = pathBuffer.ToString().Trim();
                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        targetPath = Environment.ExpandEnvironmentVariables(resolved);
                    }
                }

                string? iconLocation = null;
                int iconIndex = 0;
                var iconBuffer = new StringBuilder(MaxPathCapacity);
                int hrIcon = shellLink.GetIconLocation(iconBuffer, iconBuffer.Capacity, out int parsedIconIndex);
                if (hrIcon == 0)
                {
                    string rawIcon = iconBuffer.ToString().Trim();
                    if (!string.IsNullOrWhiteSpace(rawIcon))
                    {
                        iconLocation = Environment.ExpandEnvironmentVariables(rawIcon);
                        iconIndex = parsedIconIndex;
                    }
                }

                return new ShortcutInfo(targetPath, iconLocation, iconIndex);
            }
            catch
            {
                return new ShortcutInfo(null, null, 0);
            }
            finally
            {
                if (comObject is not null && Marshal.IsComObject(comObject))
                {
                    try
                    {
                        Marshal.FinalReleaseComObject(comObject);
                    }
                    catch
                    {
                        // Ignore COM release errors during shutdown or protected objects.
                    }
                }
            }
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);

            [PreserveSig]
            int IsDirty();

            void Load([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);

            void Save([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [In, MarshalAs(UnmanagedType.Bool)] bool fRemember);

            void SaveCompleted([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName);

            void GetCurFile([Out, MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            [PreserveSig]
            int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);

            void GetIDList(out IntPtr ppidl);

            void SetIDList(IntPtr pidl);

            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);

            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);

            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);

            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

            void GetHotkey(out short pwHotkey);

            void SetHotkey(short wHotkey);

            void GetShowCmd(out int piShowCmd);

            void SetShowCmd(int iShowCmd);

            [PreserveSig]
            int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);

            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

            void Resolve(IntPtr hwnd, uint fFlags);

            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
