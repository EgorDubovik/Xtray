using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xtray.Native
{
    /// <summary>
    /// Represents an application entry discovered via Windows shell:AppsFolder.
    /// </summary>
    internal sealed record AppsFolderItem(string Name, string Aumid, ImageSource? Icon);

    /// <summary>
    /// Enumerates installed applications (UWP/MSIX, Store apps, and desktop entries) from shell:AppsFolder via COM.
    /// </summary>
    internal static class AppsFolderEnumerator
    {
        private static readonly Guid FolderIdAppsFolder = new Guid("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
        private static readonly Guid IidIShellItem = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        private static readonly Guid BhidEnumItems = new Guid("94F60519-2850-4924-AA5A-D15E84868039");
        private static readonly Guid IidIEnumShellItems = new Guid("70629033-E363-4A28-A567-0DB78006E6D7");

        private const uint SigdnNormalDisplay = 0x00000000;
        private const uint SigdnParentRelativeParsing = 0x80018001;
        private const uint SiigbfResizeToFit = 0x00000000;
        private const int PreferredIconSize = 48;

        public static IReadOnlyList<AppsFolderItem> Enumerate(CancellationToken cancellationToken = default)
        {
            var results = new List<AppsFolderItem>();

            var staThread = new Thread(() =>
            {
                try
                {
                    EnumerateOnSta(results, cancellationToken);
                }
                catch
                {
                    // Ignore shell enumeration failures so indexing remains resilient.
                }
            })
            {
                IsBackground = true,
                Name = "XtrayAppsFolderEnumerator"
            };

            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            staThread.Join();

            return results;
        }

        private static void EnumerateOnSta(List<AppsFolderItem> results, CancellationToken cancellationToken)
        {
            Guid folderId = FolderIdAppsFolder;
            Guid shellItemIid = IidIShellItem;
            IShellItem? appsFolder = null;
            IntPtr enumPtr = IntPtr.Zero;
            IEnumShellItems? enumShellItems = null;

            try
            {
                int hrFolder = SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref shellItemIid, out appsFolder);
                if (hrFolder != 0 || appsFolder is null)
                {
                    return;
                }

                Guid bhid = BhidEnumItems;
                Guid enumIid = IidIEnumShellItems;
                int hrBind = appsFolder.BindToHandler(IntPtr.Zero, ref bhid, ref enumIid, out enumPtr);
                if (hrBind != 0 || enumPtr == IntPtr.Zero)
                {
                    return;
                }

                enumShellItems = Marshal.GetObjectForIUnknown(enumPtr) as IEnumShellItems;
                Marshal.Release(enumPtr);
                enumPtr = IntPtr.Zero;

                if (enumShellItems is null)
                {
                    return;
                }

                while (!cancellationToken.IsCancellationRequested)
                {
                    int hrNext = enumShellItems.Next(1, out IShellItem? item, out uint fetched);
                    if (hrNext != 0 || fetched == 0 || item is null)
                    {
                        break;
                    }

                    try
                    {
                        string? name = GetDisplayNameSafe(item, SigdnNormalDisplay);
                        string? aumid = GetDisplayNameSafe(item, SigdnParentRelativeParsing);

                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(aumid))
                        {
                            continue;
                        }

                        ImageSource? icon = ExtractImageSafe(item);
                        results.Add(new AppsFolderItem(name.Trim(), aumid.Trim(), icon));
                    }
                    finally
                    {
                        if (Marshal.IsComObject(item))
                        {
                            Marshal.ReleaseComObject(item);
                        }
                    }
                }
            }
            finally
            {
                if (enumPtr != IntPtr.Zero)
                {
                    Marshal.Release(enumPtr);
                }

                if (enumShellItems is not null && Marshal.IsComObject(enumShellItems))
                {
                    Marshal.ReleaseComObject(enumShellItems);
                }

                if (appsFolder is not null && Marshal.IsComObject(appsFolder))
                {
                    Marshal.ReleaseComObject(appsFolder);
                }
            }
        }

        private static string? GetDisplayNameSafe(IShellItem item, uint sigdnName)
        {
            IntPtr ptr = IntPtr.Zero;
            try
            {
                int hr = item.GetDisplayName(sigdnName, out ptr);
                if (hr == 0 && ptr != IntPtr.Zero)
                {
                    return Marshal.PtrToStringUni(ptr);
                }
            }
            catch
            {
                // Ignore display name retrieval failures for virtual items.
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(ptr);
                }
            }

            return null;
        }

        private static ImageSource? ExtractImageSafe(IShellItem item)
        {
            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                if (item is not IShellItemImageFactory imageFactory)
                {
                    return null;
                }

                int hr = imageFactory.GetImage(
                    new SIZE(PreferredIconSize, PreferredIconSize),
                    SiigbfResizeToFit,
                    out hBitmap);

                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    return null;
                }

                BitmapSource bitmap = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    NativeMethods.DeleteObject(hBitmap);
                }
            }
        }

        [DllImport("shell32.dll", PreserveSig = true)]
        private static extern int SHGetKnownFolderItem(
            [In] ref Guid rfid,
            uint flags,
            IntPtr hToken,
            [In] ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem? ppv);

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;

            public SIZE(int cx, int cy)
            {
                this.cx = cx;
                this.cy = cy;
            }
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig]
            int BindToHandler(IntPtr pbc, [In] ref Guid bhid, [In] ref Guid riid, out IntPtr ppv);

            [PreserveSig]
            int GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);

            [PreserveSig]
            int GetDisplayName(uint sigdnName, out IntPtr ppszName);

            [PreserveSig]
            int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

            [PreserveSig]
            int Compare([MarshalAs(UnmanagedType.Interface)] IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport]
        [Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumShellItems
        {
            [PreserveSig]
            int Next(uint celt, [MarshalAs(UnmanagedType.Interface)] out IShellItem? rgelt, out uint pceltFetched);

            [PreserveSig]
            int Skip(uint celt);

            [PreserveSig]
            int Reset();

            [PreserveSig]
            int Clone([MarshalAs(UnmanagedType.Interface)] out IEnumShellItems ppenum);
        }

        [ComImport]
        [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, uint flags, out IntPtr phbm);
        }
    }
}
