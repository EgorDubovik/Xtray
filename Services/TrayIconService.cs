using System;
using Xtray.Native;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Xtray.Services
{
    /// <summary>
    /// Manages the Windows System Tray icon and its context menu without external dependencies.
    /// </summary>
    public sealed class TrayIconService : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly Forms.ContextMenuStrip _contextMenu;
        private readonly Drawing.Icon _trayIcon;
        private bool _disposed;

        public TrayIconService(
            string launcherHotkey,
            Action onOpen,
            Action onSettings,
            Action onReindex,
            Action onExit)
        {
            _trayIcon = CreateTrayIcon();
            _contextMenu = new Forms.ContextMenuStrip();

            var openItem = new Forms.ToolStripMenuItem("Открыть")
            {
                Font = new Drawing.Font(_contextMenu.Font, Drawing.FontStyle.Bold)
            };
            openItem.Click += (_, _) => onOpen();

            var settingsItem = new Forms.ToolStripMenuItem("Настройки...");
            settingsItem.Click += (_, _) => onSettings();

            var reindexItem = new Forms.ToolStripMenuItem("Переиндексировать приложения");
            reindexItem.Click += (_, _) => onReindex();

            var exitItem = new Forms.ToolStripMenuItem("Выход");
            exitItem.Click += (_, _) => onExit();

            _contextMenu.Items.Add(openItem);
            _contextMenu.Items.Add(settingsItem);
            _contextMenu.Items.Add(reindexItem);
            _contextMenu.Items.Add(new Forms.ToolStripSeparator());
            _contextMenu.Items.Add(exitItem);

            _notifyIcon = new Forms.NotifyIcon
            {
                Icon = _trayIcon,
                Text = BuildTooltip(launcherHotkey),
                ContextMenuStrip = _contextMenu,
                Visible = true
            };

            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                {
                    onOpen();
                }
            };
        }

        public void UpdateHotkeyTooltip(string launcherHotkey)
        {
            if (_disposed)
            {
                return;
            }

            _notifyIcon.Text = BuildTooltip(launcherHotkey);
        }

        private static string BuildTooltip(string launcherHotkey)
        {
            string tooltip = string.IsNullOrWhiteSpace(launcherHotkey)
                ? "Xtray — Лаунчер"
                : $"Xtray — Лаунчер ({launcherHotkey})";

            return tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
        }

        public void ShowNotification(string title, string message)
        {
            if (_disposed)
            {
                return;
            }

            _notifyIcon.ShowBalloonTip(2500, title, message, Forms.ToolTipIcon.Info);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _contextMenu.Dispose();
            _trayIcon.Dispose();
            _disposed = true;
        }

        private static Drawing.Icon CreateTrayIcon()
        {
            using var bitmap = new Drawing.Bitmap(32, 32);
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Drawing.Color.Transparent);

                using var bgBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(30, 30, 30));
                using var borderPen = new Drawing.Pen(Drawing.Color.FromArgb(72, 72, 72), 1.5f);
                using var path = CreateRoundedRectPath(new Drawing.RectangleF(1.5f, 1.5f, 29f, 29f), 7f);

                g.FillPath(bgBrush, path);
                g.DrawPath(borderPen, path);

                using var accentPen = new Drawing.Pen(Drawing.Color.FromArgb(96, 205, 255), 3.2f)
                {
                    StartCap = Drawing.Drawing2D.LineCap.Round,
                    EndCap = Drawing.Drawing2D.LineCap.Round
                };

                g.DrawLine(accentPen, 10f, 10f, 22f, 22f);
                g.DrawLine(accentPen, 22f, 10f, 10f, 22f);
            }

            IntPtr hIcon = IntPtr.Zero;
            try
            {
                hIcon = bitmap.GetHicon();
                using Drawing.Icon tempIcon = Drawing.Icon.FromHandle(hIcon);
                return (Drawing.Icon)tempIcon.Clone();
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        private static Drawing.Drawing2D.GraphicsPath CreateRoundedRectPath(Drawing.RectangleF rect, float radius)
        {
            float diameter = radius * 2f;
            var path = new Drawing.Drawing2D.GraphicsPath();
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
