using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        Photo[] exportCandidates;
        Photo exportSelection;
        UIElement exportSource;
        Point exportOrigin;
        bool exportingFiles;
        internal const DragDropEffects FileExportEffect = DragDropEffects.Copy;

        void WireFileExport() {
            gallery.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(PrepareGalleryExport), true);
            stage.PreviewMouseLeftButtonDown += (s, e) => {
                // At fit-to-window use the picture itself; while zoomed the canvas still pans.
                if (scale.ScaleX == 1 && full.Source != null && ReferenceEquals(e.OriginalSource, stage) &&
                    VisualTreeHelper.GetContentBounds(full).Contains(e.GetPosition(full)))
                    PrepareExport(stage, e, Current);
            };
            var name = Find<TextBlock>("ImageName");
            name.Cursor = Cursors.Hand;
            name.PreviewMouseLeftButtonDown += (s, e) => PrepareExport(name, e, Current);
            foreach (UIElement source in new UIElement[] { gallery, stage, name }) {
                source.PreviewMouseMove += TryFileExport;
                source.AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => ClearFileExport()), true);
                source.MouseLeave += (s, e) => { if (e.LeftButton == MouseButtonState.Released) ClearFileExport(); };
            }
        }

        void PrepareGalleryExport(object sender, MouseButtonEventArgs e) {
            if (IsHeartHit(e.OriginalSource as DependencyObject)) { ClearFileExport(); return; }
            var photo = PhotoAt(e.OriginalSource as DependencyObject);
            PrepareExport(gallery, e, photo);
            if (exportSource == gallery && SelectionActive && gallery.SelectedItems.Contains(photo)) {
                exportCandidates = gallery.SelectedItems.OfType<Photo>().ToArray();
                exportSelection = photo;
            }
        }

        void PrepareExport(UIElement source, MouseButtonEventArgs e, Photo photo) {
            ClearFileExport();
            if (photo == null || photo.Missing || e.ClickCount != 1 || !CanOpenImage ||
                Keyboard.Modifiers != ModifierKeys.None || exportingFiles) return;
            exportCandidates = new[] { photo };
            exportSource = source;
            exportOrigin = e.GetPosition(this);
        }

        void ClearFileExport() {
            exportCandidates = null;
            exportSelection = null;
            exportSource = null;
        }

        void TryFileExport(object sender, MouseEventArgs e) {
            if (exportSource != sender) return;
            if (e.LeftButton != MouseButtonState.Pressed || !CanOpenImage) {
                ClearFileExport();
                return;
            }
            var pointer = e.GetPosition(this);
            if (Math.Abs(pointer.X - exportOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pointer.Y - exportOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var source = exportSource;
            var data = CreateFileExportData(exportCandidates);
            var selected = exportSelection;
            ClearFileExport();
            if (data == null) return;
            // ListBox toggles the pressed tile on mouse-down in multi-select mode.
            // A drag, unlike a click, must retain the full selection it started with.
            if (selected != null && SelectionActive && gallery.Items.Contains(selected) && !gallery.SelectedItems.Contains(selected))
                gallery.SelectedItems.Add(selected);
            e.Handled = true;
            exportingFiles = true;
            try { DragDrop.DoDragDrop(source, data, FileExportEffect); }
            finally { exportingFiles = false; }
        }

        internal static DataObject CreateFileExportData(Photo[] selected) {
            var paths = selected.Where(p => p != null && !p.Missing && File.Exists(p.FilePath))
                .Select(p => p.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return paths.Length == 0 ? null : new DataObject(DataFormats.FileDrop, paths);
        }
    }
}
