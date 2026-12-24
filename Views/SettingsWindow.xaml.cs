using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Xtray.ViewModels;

namespace Xtray.Views
{
    /// <summary>
    /// Windows 11-styled settings dialog for visual customization, feature toggles, and profile management.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly SettingsViewModel _viewModel;
        private Point _dragStartPoint;
        private EditableProfileItemViewModel? _dragCandidate;

        public SettingsWindow(SettingsViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;
            _viewModel.RequestClose += Close;
        }

        private void SettingsWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _viewModel.CancelCommand.Execute(null);
            }
        }

        private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
        {
            _viewModel.ClearProfileItemDragState();
            _viewModel.RevertIfNotSaved();
        }

        private void ProfileItemsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragCandidate = null;
            if (_viewModel.SelectedProfile?.UseCustomOrder != true)
            {
                return;
            }

            if (FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            ListBoxItem? container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (container?.DataContext is EditableProfileItemViewModel item)
            {
                _dragStartPoint = e.GetPosition(ProfileItemsList);
                _dragCandidate = item;
            }
        }

        private void ProfileItemsList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragCandidate = null;
        }

        private void ProfileItemsList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null)
            {
                _dragCandidate = null;
                return;
            }

            if (_viewModel.SelectedProfile?.UseCustomOrder != true)
            {
                _dragCandidate = null;
                return;
            }

            Point currentPos = e.GetPosition(ProfileItemsList);
            Vector diff = currentPos - _dragStartPoint;
            if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            EditableProfileItemViewModel dragged = _dragCandidate;
            _dragCandidate = null;

            try
            {
                dragged.IsDragging = true;
                var data = new DataObject(typeof(EditableProfileItemViewModel), dragged);
                DragDrop.DoDragDrop(ProfileItemsList, data, DragDropEffects.Move);
            }
            finally
            {
                _viewModel.ClearProfileItemDragState();
            }
        }

        private void ProfileItemsList_DragOver(object sender, DragEventArgs e)
        {
            if (_viewModel.SelectedProfile?.UseCustomOrder != true ||
                !e.Data.GetDataPresent(typeof(EditableProfileItemViewModel)))
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            e.Effects = DragDropEffects.Move;
            e.Handled = true;

            Point posInList = e.GetPosition(ProfileItemsList);
            AutoScrollIfNeeded(ProfileItemsList, posInList);

            _viewModel.ClearProfileItemDropIndicators();

            ListBoxItem? container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (container?.DataContext is EditableProfileItemViewModel targetItem)
            {
                bool insertBefore = e.GetPosition(container).Y < container.ActualHeight / 2.0;
                targetItem.IsDropTargetBefore = insertBefore;
                targetItem.IsDropTargetAfter = !insertBefore;
            }
            else if (_viewModel.SelectedProfile.Items.Count > 0)
            {
                _viewModel.SelectedProfile.Items[^1].IsDropTargetAfter = true;
            }
        }

        private void ProfileItemsList_DragLeave(object sender, DragEventArgs e)
        {
            Point pos = e.GetPosition(ProfileItemsList);
            if (pos.X < 0 || pos.Y < 0 || pos.X > ProfileItemsList.ActualWidth || pos.Y > ProfileItemsList.ActualHeight)
            {
                _viewModel.ClearProfileItemDropIndicators();
            }
        }

        private void ProfileItemsList_Drop(object sender, DragEventArgs e)
        {
            if (_viewModel.SelectedProfile is null ||
                !_viewModel.SelectedProfile.UseCustomOrder ||
                !e.Data.GetDataPresent(typeof(EditableProfileItemViewModel)))
            {
                _viewModel.ClearProfileItemDragState();
                return;
            }

            if (e.Data.GetData(typeof(EditableProfileItemViewModel)) is not EditableProfileItemViewModel dragged)
            {
                _viewModel.ClearProfileItemDragState();
                return;
            }

            int sourceIndex = _viewModel.SelectedProfile.Items.IndexOf(dragged);
            if (sourceIndex < 0)
            {
                _viewModel.ClearProfileItemDragState();
                return;
            }

            int rawInsertIndex;
            ListBoxItem? container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (container?.DataContext is EditableProfileItemViewModel targetItem)
            {
                int targetIndex = _viewModel.SelectedProfile.Items.IndexOf(targetItem);
                if (targetIndex < 0)
                {
                    _viewModel.ClearProfileItemDragState();
                    return;
                }

                bool insertBefore = e.GetPosition(container).Y < container.ActualHeight / 2.0;
                rawInsertIndex = insertBefore ? targetIndex : targetIndex + 1;
            }
            else
            {
                rawInsertIndex = _viewModel.SelectedProfile.Items.Count;
            }

            int destIndex = sourceIndex < rawInsertIndex ? rawInsertIndex - 1 : rawInsertIndex;
            _viewModel.ReorderProfileItem(dragged, destIndex);
            _viewModel.ClearProfileItemDragState();
            e.Handled = true;
        }

        private static void AutoScrollIfNeeded(ListBox listBox, Point posInList)
        {
            ScrollViewer? scrollViewer = FindDescendant<ScrollViewer>(listBox);
            if (scrollViewer is null)
            {
                return;
            }

            const double edgeThreshold = 20.0;
            if (posInList.Y < edgeThreshold)
            {
                scrollViewer.ScrollToVerticalOffset(Math.Max(0, scrollViewer.VerticalOffset - 10.0));
            }
            else if (posInList.Y > listBox.ActualHeight - edgeThreshold)
            {
                scrollViewer.ScrollToVerticalOffset(Math.Min(scrollViewer.ScrollableHeight, scrollViewer.VerticalOffset + 10.0));
            }
        }

        private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
        {
            DependencyObject? current = source;
            while (current is not null)
            {
                if (current is T match)
                {
                    return match;
                }

                current = current is Visual
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }

            return null;
        }

        private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
        {
            if (root is null)
            {
                return null;
            }

            int childCount = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < childCount; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T match)
                {
                    return match;
                }

                T? nested = FindDescendant<T>(child);
                if (nested is not null)
                {
                    return nested;
                }
            }

            return null;
        }
    }
}
