using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xtray.Native;

namespace Xtray.Services
{
    /// <summary>
    /// Extracts native Windows icons as frozen WPF ImageSource instances and builds vector icons for system actions.
    /// </summary>
    public sealed class IconService
    {
        private const int PreferredIconSize = 48;

        private readonly ConcurrentDictionary<string, ImageSource> _systemIconCache =
            new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public ImageSource? ExtractFileIcon(
            string filePath,
            string? resolvedTargetPath = null,
            string? iconLocation = null,
            int iconIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return null;
            }

            bool hasExistingTarget = !string.IsNullOrWhiteSpace(resolvedTargetPath) && File.Exists(resolvedTargetPath);

            // 1. Explicit icon location stored inside the .lnk shortcut (clean icon without shortcut arrow).
            if (!string.IsNullOrWhiteSpace(iconLocation) && File.Exists(iconLocation))
            {
                ImageSource? explicitIcon = TryPrivateExtractIcon(iconLocation, iconIndex);
                if (explicitIcon is not null)
                {
                    return explicitIcon;
                }
            }

            // 2. System Image List (SHIL_EXTRALARGE) without overlay flags — crisp 48x48 icon with no shortcut arrow.
            if (hasExistingTarget)
            {
                ImageSource? targetImageListIcon = TryExtractFromSystemImageList(resolvedTargetPath!);
                if (targetImageListIcon is not null)
                {
                    return targetImageListIcon;
                }
            }

            ImageSource? fileImageListIcon = TryExtractFromSystemImageList(filePath);
            if (fileImageListIcon is not null)
            {
                return fileImageListIcon;
            }

            // 3. Direct icon extraction from the resolved target executable.
            if (hasExistingTarget)
            {
                ImageSource? targetExtractedIcon = TryPrivateExtractIcon(resolvedTargetPath!, 0);
                if (targetExtractedIcon is not null)
                {
                    return targetExtractedIcon;
                }
            }

            // 4. Final fallback via SHGetFileInfo, preferring the target file over the .lnk file.
            if (hasExistingTarget)
            {
                ImageSource? targetFallback = TryExtractWithSHGetFileInfo(resolvedTargetPath!);
                if (targetFallback is not null)
                {
                    return targetFallback;
                }
            }

            return TryExtractWithSHGetFileInfo(filePath);
        }

        private static ImageSource? TryPrivateExtractIcon(string filePath, int iconIndex)
        {
            var hIcons = new IntPtr[1];
            var iconIds = new uint[1];

            try
            {
                uint extracted = NativeMethods.PrivateExtractIcons(
                    filePath,
                    iconIndex,
                    PreferredIconSize,
                    PreferredIconSize,
                    hIcons,
                    iconIds,
                    1,
                    0);

                if (extracted > 0 && hIcons[0] != IntPtr.Zero)
                {
                    return CreateFrozenBitmapFromHIcon(hIcons[0]);
                }
            }
            catch
            {
                // Ignore extraction failures and continue to fallback tiers.
            }
            finally
            {
                if (hIcons[0] != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(hIcons[0]);
                }
            }

            return null;
        }

        private static ImageSource? TryExtractFromSystemImageList(string filePath)
        {
            var shinfo = new NativeMethods.SHFILEINFO();
            NativeMethods.IImageList? imageList = null;
            IntPtr hIcon = IntPtr.Zero;

            try
            {
                IntPtr res = NativeMethods.SHGetFileInfo(
                    filePath,
                    0,
                    ref shinfo,
                    (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                    NativeMethods.SHGFI_SYSICONINDEX);

                if (res == IntPtr.Zero)
                {
                    return null;
                }

                Guid iid = NativeMethods.IID_IImageList;
                int hrList = NativeMethods.SHGetImageList(NativeMethods.SHIL_EXTRALARGE, ref iid, out imageList);
                if (hrList != 0 || imageList is null)
                {
                    return null;
                }

                int hrIcon = imageList.GetIcon(shinfo.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon);
                if (hrIcon != 0 || hIcon == IntPtr.Zero)
                {
                    return null;
                }

                return CreateFrozenBitmapFromHIcon(hIcon);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(hIcon);
                }

                if (imageList is not null && Marshal.IsComObject(imageList))
                {
                    try
                    {
                        Marshal.ReleaseComObject(imageList);
                    }
                    catch
                    {
                        // Ignore COM release errors.
                    }
                }
            }
        }

        private static ImageSource? TryExtractWithSHGetFileInfo(string filePath)
        {
            var shinfo = new NativeMethods.SHFILEINFO();

            try
            {
                IntPtr result = NativeMethods.SHGetFileInfo(
                    filePath,
                    0,
                    ref shinfo,
                    (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                    NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

                if (result == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
                {
                    return null;
                }

                return CreateFrozenBitmapFromHIcon(shinfo.hIcon);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shinfo.hIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(shinfo.hIcon);
                }
            }
        }

        private static BitmapSource CreateFrozenBitmapFromHIcon(IntPtr hIcon)
        {
            BitmapSource bitmap = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            bitmap.Freeze();
            return bitmap;
        }

        public ImageSource? LoadImageFileIcon(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            if (Path.GetExtension(filePath).Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                ImageSource? extracted = TryPrivateExtractIcon(filePath, 0);
                if (extracted is not null)
                {
                    return extracted;
                }
            }

            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = PreferredIconSize;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        public ImageSource CreateSystemActionIcon(string actionKey)
        {
            return _systemIconCache.GetOrAdd(actionKey, BuildVectorIcon);
        }

        private static ImageSource BuildVectorIcon(string actionKey)
        {
            Color bgColor;
            Color fgColor;
            string pathData;

            switch (actionKey.ToLowerInvariant())
            {
                case "screenshot":
                    bgColor = Color.FromRgb(23, 55, 77);
                    fgColor = Color.FromRgb(96, 205, 255);
                    pathData = "M7,9 H11 M7,9 V13 M25,9 H21 M25,9 V13 M7,23 H11 M7,23 V19 M25,23 H21 M25,23 V19 M12,13 H20 V19 H12 Z";
                    break;

                case "restart":
                    bgColor = Color.FromRgb(68, 45, 22);
                    fgColor = Color.FromRgb(255, 178, 71);
                    pathData = "M23,14 A7,7 0 1,0 21.5,20.5 M23,9 V14 H18";
                    break;

                case "sleep":
                    bgColor = Color.FromRgb(44, 38, 79);
                    fgColor = Color.FromRgb(168, 152, 255);
                    pathData = "M19,9.5 A7,7 0 1,0 22.5,19.5 A5.5,5.5 0 1,1 19,9.5 Z";
                    break;

                case "empty_recycle_bin":
                    bgColor = Color.FromRgb(74, 30, 34);
                    fgColor = Color.FromRgb(255, 118, 122);
                    pathData = "M10,11 H22 M13,11 V9 H19 V11 M11.5,11 L12.5,23 H19.5 L20.5,11 M14.5,14 V20 M17.5,14 V20";
                    break;

                case "custom":
                    bgColor = Color.FromRgb(24, 61, 44);
                    fgColor = Color.FromRgb(94, 214, 148);
                    pathData = "M9,11 L14,16 L9,21 M16,21 H23";
                    break;

                case "xtray_settings":
                    bgColor = Color.FromRgb(36, 44, 58);
                    fgColor = Color.FromRgb(96, 205, 255);
                    pathData = "M16,12.5 A3.5,3.5 0 1,0 16,19.5 A3.5,3.5 0 1,0 16,12.5 Z M16,8.5 V10.5 M16,21.5 V23.5 M8.5,16 H10.5 M21.5,16 H23.5 M10.7,10.7 L12.1,12.1 M19.9,19.9 L21.3,21.3 M21.3,10.7 L19.9,12.1 M12.1,19.9 L10.7,21.3";
                    break;

                case "steam_game":
                    bgColor = Color.FromRgb(27, 42, 64);
                    fgColor = Color.FromRgb(96, 205, 255);
                    pathData = "M10,12 H22 A4,4 0 0,1 26,16 V19 A3,3 0 0,1 20,20 L18.5,18 H13.5 L12,20 A3,3 0 0,1 6,19 V16 A4,4 0 0,1 10,12 Z M10.5,15 V17.5 M9.25,16.25 H11.75 M20.5,15.5 H20.6 M22.2,16.8 H22.3";
                    break;

                default:
                    bgColor = Color.FromRgb(45, 45, 48);
                    fgColor = Color.FromRgb(180, 180, 190);
                    pathData = "M10,10 H22 V22 H10 Z M13,14 H19 M13,18 H17";
                    break;
            }

            var group = new DrawingGroup();

            var bgBrush = new SolidColorBrush(bgColor);
            bgBrush.Freeze();
            var bgRect = new RectangleGeometry(new Rect(0, 0, 32, 32), 8, 8);
            bgRect.Freeze();
            var bgDrawing = new GeometryDrawing(bgBrush, null, bgRect);
            group.Children.Add(bgDrawing);

            var strokeBrush = new SolidColorBrush(fgColor);
            strokeBrush.Freeze();
            var pen = new Pen(strokeBrush, 2.0)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();

            Geometry iconGeometry = Geometry.Parse(pathData);
            iconGeometry.Freeze();
            var fgDrawing = new GeometryDrawing(null, pen, iconGeometry);
            group.Children.Add(fgDrawing);

            group.Freeze();
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }
    }
}
