using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VideoScheduler.Models;
using VideoScheduler.ViewModels;

namespace VideoScheduler.Views
{
    public partial class MainWindow : Window
    {
        private System.Windows.Point _startPoint;

        public MainWindow()
        {
            InitializeComponent();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.DisposeAllResources();
            }
            base.OnClosed(e);
        }

        // ИСПРАВЛЕНИЕ: Передаем команду двойного клика из строки во ViewModel
        private void ScheduleRow_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && row.Item is ScheduleItem item && DataContext is MainViewModel vm)
            {
                if (vm.TestPlayCommand.CanExecute(item))
                {
                    vm.TestPlayCommand.Execute(item);
                }
            }
        }

        private void Window_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                if (DataContext is MainViewModel vm)
                {
                    vm.HandleDroppedFiles(files);
                }
            }
        }

        private void Preview_Drop(object sender, System.Windows.DragEventArgs e) { }

        private void ProgressSlider_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DataContext is MainViewModel vm && sender is Slider slider)
            {
                vm.SeekToPosition(slider.Value);
            }
        }

        private void ScheduleGrid_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _startPoint = e.GetPosition(null);
        }

        private void ScheduleGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                System.Windows.Point mousePos = e.GetPosition(null);
                Vector diff = _startPoint - mousePos;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    System.Windows.Controls.DataGrid? grid = sender as System.Windows.Controls.DataGrid;
                    if (grid == null) return;

                    DataGridRow? row = FindAncestor<DataGridRow>((DependencyObject)e.OriginalSource);

                    if (row != null)
                    {
                        ScheduleItem? item = (ScheduleItem)grid.ItemContainerGenerator.ItemFromContainer(row);
                        if (item != null)
                        {
                            System.Windows.DataObject dragData = new System.Windows.DataObject("ScheduleItemFormat", item);
                            System.Windows.DragDrop.DoDragDrop(row, dragData, System.Windows.DragDropEffects.Move);
                        }
                    }
                }
            }
        }

        private void ScheduleGrid_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent("ScheduleItemFormat"))
            {
                ScheduleItem? droppedItem = e.Data.GetData("ScheduleItemFormat") as ScheduleItem;
                DataGridRow? targetRow = FindAncestor<DataGridRow>((DependencyObject)e.OriginalSource);

                if (targetRow != null)
                {
                    ScheduleItem? targetItem = (ScheduleItem)ScheduleTable.ItemContainerGenerator.ItemFromContainer(targetRow);

                    if (droppedItem != null && targetItem != null && droppedItem != targetItem)
                    {
                        if (DataContext is MainViewModel vm)
                        {
                            vm.MoveItem(droppedItem, targetItem);
                        }
                    }
                }
            }
        }

        private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            do
            {
                if (current is T ancestor) return ancestor;
                current = VisualTreeHelper.GetParent(current);
            }
            while (current != null);
            return null;
        }
    }
}