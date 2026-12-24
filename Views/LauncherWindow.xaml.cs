using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xtray.Models;
using Xtray.Native;
using Xtray.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Xtray.Views
{
    /// <summary>
    /// Topmost frameless launcher window with automatic foreground focus acquisition and keyboard navigation.
    /// </summary>
    public partial class LauncherWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly DispatcherTimer _showingGuardTimer;
        private bool _isShowing;
        private bool _allowClose;
        private bool _hasIndicatorPosition;
        private double _lastIndicatorY;
        private int _galleryAnimationId;
        private bool _isGalleryAnimating;

        public LauncherWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;

            _viewModel.RequestHide += HideLauncher;
            ResultsList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(ResultsList_ScrollChanged));

            _showingGuardTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };
            _showingGuardTimer.Tick += (_, _) =>
            {
                _showingGuardTimer.Stop();
                _isShowing = false;
            };
        }

        public void ToggleLauncher()
        {
            if (IsVisible)
            {
                HideLauncher();
            }
            else
            {
                ShowLauncher();
            }
        }

        public void ShowLauncher()
        {
            _isShowing = true;
            _showingGuardTimer.Stop();

            IntPtr prevForeground = NativeMethods.GetForegroundWindow();
            IntPtr targetHkl = IntPtr.Zero;
            if (prevForeground != IntPtr.Zero)
            {
                uint prevThreadId = NativeMethods.GetWindowThreadProcessId(prevForeground, out _);
                if (prevThreadId != 0 && prevThreadId != NativeMethods.GetCurrentThreadId())
                {
                    targetHkl = NativeMethods.GetKeyboardLayout(prevThreadId);
                }
            }

            _hasIndicatorPosition = false;
            StopGalleryAnimation();
            _viewModel.ResetToBaseProfile();
            _viewModel.ResetSearch();
            PositionOnActiveScreen();

            if (!IsVisible)
            {
                Show();
            }

            ScrollSelectedIntoView();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateSelectionIndicator(animate: false)));

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            BringToForegroundSafe();

            IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
            if (targetHkl != IntPtr.Zero && targetHkl != NativeMethods.GetKeyboardLayout(0))
            {
                NativeMethods.PostMessage(hwnd, NativeMethods.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, targetHkl);
            }

            FocusSearchInput();

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (IsVisible && !SearchBox.IsKeyboardFocused)
                {
                    FocusSearchInput();
                }
            }));
            _showingGuardTimer.Start();
        }

        public void HideLauncher()
        {
            _showingGuardTimer.Stop();
            _isShowing = false;
            _hasIndicatorPosition = false;
            StopGalleryAnimation();
            SelectionIndicator.Opacity = 0;

            if (IsVisible)
            {
                Hide();
            }

            _viewModel.ResetToBaseProfile();
            _viewModel.ResetSearch();
        }

        public void AllowShutdown()
        {
            _allowClose = true;
        }

        private void FocusSearchInput()
        {
            if (!IsVisible)
            {
                return;
            }

            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            SearchBox.CaretIndex = SearchBox.Text.Length;
        }

        private void PositionOnActiveScreen()
        {
            Drawing.Point cursor = Forms.Cursor.Position;
            Forms.Screen screen = Forms.Screen.FromPoint(cursor);
            Drawing.Rectangle area = screen.WorkingArea;

            (double scaleX, double scaleY) = NativeMethods.GetMonitorDpiScaleAtPoint(
                area.Left + area.Width / 2,
                area.Top + area.Height / 2);

            double dipLeft = area.Left / scaleX;
            double dipTop = area.Top / scaleY;
            double dipWidth = area.Width / scaleX;
            double dipHeight = area.Height / scaleY;

            double targetLeft = dipLeft + (dipWidth - Width) / 2.0;
            double targetTop = dipTop + dipHeight * 0.22;

            Left = Math.Max(dipLeft, Math.Min(targetLeft, dipLeft + dipWidth - Width));
            Top = Math.Max(dipTop, Math.Min(targetTop, dipTop + dipHeight - 160));
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (PresentationSource.FromVisual(this) is HwndSource source)
            {
                source.AddHook(WndProc);
            }
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_SYSCOMMAND &&
                (wParam.ToInt32() & 0xFFF0) == NativeMethods.SC_KEYMENU)
            {
                handled = true;
            }

            return IntPtr.Zero;
        }

        private void BringToForegroundSafe()
        {
            IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
            NativeMethods.BringWindowToTop(hwnd);
            NativeMethods.SetForegroundWindow(hwnd);
            Activate();

            if (NativeMethods.GetForegroundWindow() != hwnd)
            {
                NativeMethods.SwitchToThisWindow(hwnd, true);
                NativeMethods.SetForegroundWindow(hwnd);
                Activate();
            }
        }

        private void LauncherWindow_Deactivated(object? sender, EventArgs e)
        {
            if (!IsVisible || _isShowing)
            {
                return;
            }

            string activeClass = NativeMethods.GetWindowClassName(NativeMethods.GetForegroundWindow());
            if (activeClass.StartsWith("Shell_InputSwitch", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            HideLauncher();
        }

        private void LauncherWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && _viewModel.HasCustomProfiles)
            {
                if (e.Key == Key.Left)
                {
                    e.Handled = true;
                    SwitchProfileWithAnimation(-1);
                    return;
                }

                if (e.Key == Key.Right)
                {
                    e.Handled = true;
                    SwitchProfileWithAnimation(1);
                    return;
                }
            }

            switch (e.Key)
            {
                case Key.Escape:
                    e.Handled = true;
                    HideLauncher();
                    break;

                case Key.Down:
                    e.Handled = true;
                    _viewModel.MoveSelectionDown();
                    ScrollSelectedIntoView();
                    break;

                case Key.Up:
                    e.Handled = true;
                    _viewModel.MoveSelectionUp();
                    ScrollSelectedIntoView();
                    break;

                case Key.Tab:
                    e.Handled = true;
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    {
                        _viewModel.MoveSelectionUp();
                    }
                    else
                    {
                        _viewModel.MoveSelectionDown();
                    }

                    ScrollSelectedIntoView();
                    break;

                case Key.Enter:
                    e.Handled = true;
                    _viewModel.LaunchSelected();
                    break;
            }
        }

        private void ScrollSelectedIntoView()
        {
            if (_viewModel.SelectedResult is not null)
            {
                ResultsList.ScrollIntoView(_viewModel.SelectedResult);
            }
        }

        private void ResultsList_Loaded(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateSelectionIndicator(animate: false)));
        }

        private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isGalleryAnimating)
            {
                return;
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateSelectionIndicator(animate: true)));
        }

        private void ResultsList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            UpdateSelectionIndicator(animate: false);
        }

        public void RefreshIndicatorPosition()
        {
            UpdateSelectionIndicator(animate: false);
        }

        private void UpdateSelectionIndicator(bool animate)
        {
            if (!IsVisible || ResultsList.SelectedIndex < 0 || ResultsList.Items.Count == 0)
            {
                SelectionIndicator.Opacity = 0;
                _hasIndicatorPosition = false;
                return;
            }

            if (ResultsList.ItemContainerGenerator.ContainerFromIndex(ResultsList.SelectedIndex) is not ListBoxItem container ||
                !container.IsVisible ||
                container.ActualHeight <= 0)
            {
                SelectionIndicator.Opacity = 0;
                return;
            }

            Point topLeft = container.TranslatePoint(new Point(0, 0), ResultsContainer);
            if (topLeft.Y + container.ActualHeight <= 0 || topLeft.Y >= ResultsContainer.ActualHeight)
            {
                SelectionIndicator.Opacity = 0;
                return;
            }

            double targetY = topLeft.Y + (container.ActualHeight - SelectionIndicator.Height) / 2.0;
            SelectionIndicator.Opacity = 1;

            bool shouldAnimate = animate && _hasIndicatorPosition && _viewModel.EnableWaveAnimation;
            if (shouldAnimate)
            {
                var moveAnim = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                IndicatorTranslate.BeginAnimation(TranslateTransform.YProperty, moveAnim);

                if (Math.Abs(targetY - _lastIndicatorY) > 4.0)
                {
                    var stretchAnim = new DoubleAnimationUsingKeyFrames();
                    stretchAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    stretchAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.35, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(75)))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                    stretchAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                    IndicatorScale.BeginAnimation(ScaleTransform.ScaleYProperty, stretchAnim);
                }
            }
            else
            {
                IndicatorTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                IndicatorScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                IndicatorTranslate.Y = targetY;
                IndicatorScale.ScaleY = 1.0;
            }

            _hasIndicatorPosition = true;
            _lastIndicatorY = targetY;
        }

        private void ResultItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (IsInsideButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            if (sender is ListBoxItem item && item.DataContext is SearchResultItem result)
            {
                e.Handled = true;
                _viewModel.LaunchItem(result);
            }
        }

        private void ToggleHideItemButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is FrameworkElement element && element.DataContext is SearchResultItem result)
            {
                _viewModel.ToggleHideItem(result);
                FocusSearchInput();
            }
        }

        private void ProfileTabButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is FrameworkElement element && element.Tag is string profileId)
            {
                SwitchProfileByIdWithAnimation(profileId);
                FocusSearchInput();
            }
        }

        private void SwitchProfileWithAnimation(int delta)
        {
            PerformProfileSwitch(() =>
            {
                bool switched = _viewModel.TrySwitchProfileByOffset(delta, out int direction);
                return (switched, direction);
            });
        }

        private void SwitchProfileByIdWithAnimation(string profileId)
        {
            PerformProfileSwitch(() =>
            {
                bool switched = _viewModel.TrySwitchToProfile(profileId, out int direction);
                return (switched, direction);
            });
        }

        private void PerformProfileSwitch(Func<(bool Switched, int Direction)> switcher)
        {
            double oldHeight = GalleryViewport.ActualHeight;
            double viewportWidth = Math.Max(GalleryViewport.ActualWidth, ActualWidth - 48.0);

            StopGalleryAnimation();

            if (oldHeight <= 0)
            {
                oldHeight = ResultsContentHost.ActualHeight;
            }

            BitmapSource? snapshot = CaptureContentSnapshot();

            // Lock viewport height before replacing items so the window does not jump mid-frame.
            if (oldHeight > 0)
            {
                GalleryViewport.Height = oldHeight;
            }

            _isGalleryAnimating = true;
            (bool switched, int direction) = switcher();
            if (!switched)
            {
                StopGalleryAnimation();
                return;
            }

            ScrollResultsToTop();
            _hasIndicatorPosition = false;

            // Measure the incoming profile's exact target height without resizing the window yet.
            ResultsList.InvalidateMeasure();
            ResultsContentHost.InvalidateMeasure();
            ResultsContentHost.Measure(new Size(viewportWidth, double.PositiveInfinity));
            double targetHeight = ResultsContentHost.DesiredSize.Height;

            if (snapshot is not null && direction != 0 && viewportWidth > 1.0)
            {
                int animId = ++_galleryAnimationId;
                var duration = TimeSpan.FromMilliseconds(220);
                var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

                ResultsContentHost.Height = targetHeight > 0 ? targetHeight : double.NaN;

                OutgoingSnapshot.Source = snapshot;
                OutgoingSnapshot.Visibility = Visibility.Visible;
                OutgoingTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                OutgoingTranslate.X = 0;

                IncomingTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                IncomingTranslate.X = direction * viewportWidth;

                var outgoingAnim = new DoubleAnimation(0, -direction * viewportWidth, duration)
                {
                    EasingFunction = easing
                };
                var incomingAnim = new DoubleAnimation(direction * viewportWidth, 0, duration)
                {
                    EasingFunction = easing
                };

                if (oldHeight > 0 && targetHeight > 0 && Math.Abs(targetHeight - oldHeight) > 0.5)
                {
                    var heightAnim = new DoubleAnimation(oldHeight, targetHeight, duration)
                    {
                        EasingFunction = easing
                    };
                    GalleryViewport.BeginAnimation(HeightProperty, heightAnim);
                }
                else if (targetHeight > 0)
                {
                    GalleryViewport.Height = targetHeight;
                }

                incomingAnim.Completed += (_, _) =>
                {
                    if (animId != _galleryAnimationId)
                    {
                        return;
                    }

                    StopGalleryAnimation();
                    UpdateSelectionIndicator(animate: false);
                };

                OutgoingTranslate.BeginAnimation(TranslateTransform.XProperty, outgoingAnim);
                IncomingTranslate.BeginAnimation(TranslateTransform.XProperty, incomingAnim);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateSelectionIndicator(animate: false)));
            }
            else
            {
                StopGalleryAnimation();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateSelectionIndicator(animate: false)));
            }
        }

        private BitmapSource? CaptureContentSnapshot()
        {
            if (!ResultsContentHost.IsVisible ||
                ResultsContentHost.ActualWidth <= 1.0 ||
                ResultsContentHost.ActualHeight <= 1.0)
            {
                return null;
            }

            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(ResultsContentHost);
                int pixelWidth = Math.Max(1, (int)Math.Ceiling(ResultsContentHost.ActualWidth * dpi.DpiScaleX));
                int pixelHeight = Math.Max(1, (int)Math.Ceiling(ResultsContentHost.ActualHeight * dpi.DpiScaleY));

                var bitmap = new RenderTargetBitmap(
                    pixelWidth,
                    pixelHeight,
                    dpi.PixelsPerInchX,
                    dpi.PixelsPerInchY,
                    PixelFormats.Pbgra32);

                bitmap.Render(ResultsContentHost);
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private void StopGalleryAnimation()
        {
            _galleryAnimationId++;
            _isGalleryAnimating = false;
            GalleryViewport.BeginAnimation(HeightProperty, null);
            GalleryViewport.Height = double.NaN;
            ResultsContentHost.Height = double.NaN;
            OutgoingTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            IncomingTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            OutgoingTranslate.X = 0;
            IncomingTranslate.X = 0;
            OutgoingSnapshot.Visibility = Visibility.Collapsed;
            OutgoingSnapshot.Source = null;
        }

        private void ScrollResultsToTop()
        {
            if (_viewModel.SelectedResult is not null)
            {
                ResultsList.ScrollIntoView(_viewModel.SelectedResult);
            }

            if (VisualTreeHelper.GetChildrenCount(ResultsList) > 0 &&
                VisualTreeHelper.GetChild(ResultsList, 0) is Decorator border &&
                border.Child is ScrollViewer scrollViewer)
            {
                scrollViewer.ScrollToTop();
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            _viewModel.OpenSettings();
        }

        private static bool IsInsideButton(DependencyObject? source)
        {
            DependencyObject? current = source;
            while (current is not null)
            {
                if (current is ButtonBase)
                {
                    return true;
                }

                current = current is Visual
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }

            return false;
        }

        private void LauncherWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                HideLauncher();
            }
        }
    }
}
