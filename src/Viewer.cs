using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        readonly SemaphoreSlim fullDecode = new SemaphoreSlim(1);
        CancellationTokenSource pictureRequest, siblingRequest;
        Size originalPixelSize;
        bool detailFailed;
        readonly HashSet<Task<List<Photo>>> siblingWorkers = new HashSet<Task<List<Photo>>>();

        bool fullscreenViewer, actualPixels, infoBeforeFullscreen, compactViewerToolbar;

        internal ContextMenu CreateViewerMenu(FrameworkElement owner) {
            var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.MousePoint };
            // The picture canvas is neutral dark even when the library is light.
            // Its menu should follow that surface, rather than flashing a white popup.
            if (!Theme.HighContrast) {
                menu.Resources["MenuGlass"] = Theme.Brush("ViewerSurface");
                menu.Resources["MenuEdge"] = Theme.Brush("ViewerEdge");
                menu.Resources["MenuDivider"] = Theme.Brush("ViewerEdge");
                menu.Resources["MenuInk"] = Theme.Brush("ViewerInk");
                menu.Resources["MenuMuted"] = Theme.Brush("ViewerMuted");
                menu.Resources["MenuDisabled"] = Theme.Brush("ViewerMuted");
                menu.Resources["MenuHighlight"] = Theme.Brush("ViewerHover");
                menu.Resources["MenuHighlightInk"] = Theme.Brush("ViewerInk");
            }
            var photo = Current;
            if (photo == null) return menu;
            AddMenuItem(menu, "复制文件路径", () => Clipboard.SetText(photo.FilePath));
            if (!photo.Missing && File.Exists(photo.FilePath)) {
                AddMenuItem(menu, "复制原文件", () => {
                    var data = CreateFileExportData(new[] { photo });
                    if (data == null) throw new FileNotFoundException("找不到原文件。", photo.FilePath);
                    Clipboard.SetDataObject(data, true);
                });
                AddMenuItem(menu, "在资源管理器中显示", () => RevealFile(photo));
            }
            if (Find<Button>("EditImage").IsEnabled) AddMenuItem(menu, "编辑图片…", EditCurrent);
            menu.Items.Add(new Separator());
            AddMenuItem(menu, photo.Favorite ? "取消收藏" : "加入收藏", () => { _ = ToggleCurrentFavorite(); });
            AddMenuItem(menu, "适应窗口", ResetZoom);
            return menu;
        }

        void ToggleImageInfo() {
            if (Current == null) return;
            SetImageInfo(!Find<Border>("InfoPanel").IsVisible);
            stage.Focus();
        }

        void SetImageInfo(bool visible) {
            var panel = Find<Border>("InfoPanel");
            bool changed=panel.Visibility != (visible?Visibility.Visible:Visibility.Collapsed);
            panel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if(changed && visible) Motion.Present(panel,5);
            var toggle = Find<Button>("ImageInfo");
            toggle.SetResourceReference(BackgroundProperty, visible ? "ViewerTint" : "ViewerControl");
            toggle.ToolTip = visible ? "关闭信息栏 (I)" : "图片信息 (I)";
            if (visible) UpdateImageInfo();
        }

        void UpdateImageInfo() {
            var photo = Current;
            if (photo == null || Find<Border>("InfoPanel").Visibility != Visibility.Visible) return;
            var path = Find<TextBlock>("InfoPath");
            if (path.Text != photo.FilePath) {
                Find<Button>("InfoCopy").Content = "复制路径";
                Find<ScrollViewer>("InfoScroll").ScrollToTop();
            }
            path.Text = photo.FilePath;
            Find<TextBlock>("InfoName").Text = photo.Name;
            Find<TextBlock>("InfoType").Text = Path.GetExtension(photo.Name).TrimStart('.').ToUpperInvariant();
            Find<TextBlock>("InfoSize").Text = photo.FileSize;
            Find<TextBlock>("InfoDimensions").Text = originalPixelSize.Width > 0
                ? (int)originalPixelSize.Width + " × " + (int)originalPixelSize.Height + " 像素" : "—";
            Find<TextBlock>("InfoModified").Text = photo.Stamp > 0 && photo.Stamp <= DateTime.MaxValue.Ticks
                ? new DateTime(photo.Stamp, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "—";
            Find<Button>("InfoReveal").IsEnabled = !photo.Missing && File.Exists(photo.FilePath);
        }
        WindowState windowStateBeforeViewer;
        WindowStyle windowStyleBeforeViewer;
        ResizeMode resizeModeBeforeViewer;

        void ToggleViewerFullscreen() { SetViewerFullscreen(!fullscreenViewer); }

        void SetViewerFullscreen(bool fullscreen) {
            if (fullscreen == fullscreenViewer || (fullscreen && position < 0)) return;
            if (fullscreen) {
                windowStateBeforeViewer = WindowState;
                windowStyleBeforeViewer = WindowStyle;
                resizeModeBeforeViewer = ResizeMode;
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
            } else {
                WindowState = WindowState.Normal;
                WindowStyle = windowStyleBeforeViewer;
                ResizeMode = resizeModeBeforeViewer;
                WindowState = windowStateBeforeViewer;
            }
            if (fullscreen) infoBeforeFullscreen = Find<Border>("InfoPanel").IsVisible;
            SetImageInfo(!fullscreen && infoBeforeFullscreen);
            fullscreenViewer = fullscreen;
            film.Visibility = !fullscreen && ShowViewerFilm ? Visibility.Visible : Visibility.Collapsed;
            if (film.IsVisible && Current != null) film.ScrollIntoView(Current);
            var button = Find<Button>("Fullscreen");
            var icon = Find<System.Windows.Shapes.Path>("FullscreenIcon");
            icon.Data = Geometry.Parse(fullscreen
                ? "M3,8 H8 V3 M12,3 V8 H17 M3,12 H8 V17 M12,17 V12 H17"
                : "M3,8 V3 H8 M12,3 H17 V8 M3,12 V17 H8 M12,17 H17 V12");
            string description = fullscreen ? "退出全屏" : "全屏看图";
            System.Windows.Automation.AutomationProperties.SetName(button, description);
            button.ToolTip = description + " (F11)";
            Find<Button>("Back").ToolTip = fullscreen ? "返回图库" : "返回图库 (Esc)";
            Theme.ApplyFrame(this, true);
        }

        void OpenGalleryPhoto(Photo p) {
            OpenViewer(photos, p, false);
        }

        string ChooseImage() {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Title = "打开图片", Filter = "图片|*.png;*.jpg;*.jpeg;*.webp",
                CheckFileExists = true, Multiselect = false
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        bool CanOpenImage { get { return !SettingsOpen && !CommandsOpen && !closing && !batchActive && !restoring && !loadingFavorite; } }

        void OpenImage() {
            if (!CanOpenImage) return;
            string path = pickImage();
            if (!string.IsNullOrEmpty(path)) OpenExternal(path);
        }

        internal static string GetDropImage(IDataObject data) {
            if (!data.GetDataPresent(DataFormats.FileDrop, false)) return null;
            var paths = data.GetData(DataFormats.FileDrop, false) as string[];
            return paths != null && paths.Length == 1 && !string.IsNullOrWhiteSpace(paths[0]) &&
                Library.Supported(paths[0]) ? paths[0] : null;
        }

        void ShowDropHint(bool show) {
            Find<Border>("ImageDropHint").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        void PreviewImageDrop(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            bool accepted = !exportingFiles && CanOpenImage && (e.AllowedEffects & DragDropEffects.Copy) != 0 && GetDropImage(e.Data) != null;
            ShowDropHint(accepted);
            e.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void ReceiveImageDrop(object sender, DragEventArgs e) {
            ShowDropHint(false);
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            if (exportingFiles || !CanOpenImage || (e.AllowedEffects & DragDropEffects.Copy) == 0) return;
            if (OpenDroppedImage(e.Data)) e.Effects = DragDropEffects.Copy;
        }

        internal bool OpenDroppedImage(IDataObject data) {
            string path = CanOpenImage ? GetDropImage(data) : null;
            if (path == null) return false;
            bool opened = false;
            ReportErrors(() => { OpenExternal(path); opened = true; });
            return opened;
        }

        void OpenExternal(string suppliedPath) {
            var path = Path.GetFullPath(suppliedPath);
            if (!Library.Supported(path) || !File.Exists(path)) throw new IOException("找不到图片，或图片格式不受支持。");
            var first = library.PreviewFile(path);
            if (position >= 0 && !external) library.SetPref("viewer", "");
            // A previously opened folder must not replace the new picture's filmstrip.
            siblingRequest?.Cancel();
            OpenViewer(new[] { first }, first, true);
            _ = LoadSiblings(first);
        }

        async Task LoadSiblings(Photo first) {
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                siblingRequest = request;
                var token = request.Token;
                var worker = Task.Run(() => library.PreviewSiblings(first, token), token);
                siblingWorkers.Add(worker);
                try {
                    // Keep initial viewer setup separate from the filmstrip update even for tiny folders.
                    await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                    var items = await worker;
                    if (token.IsCancellationRequested || closing || !external || items.Count <= 1) return;
                    // Keep the displayed photo and its favorite state, zoom and ongoing decode.
                    var current = Current;
                    position = items.IndexOf(first);
                    items[position] = current;
                    sequence = items;
                    settingFilm = true;
                    try {
                        film.ItemsSource = sequence;
                        film.SelectedIndex = position;
                        film.ScrollIntoView(current);
                    } finally { settingFilm = false; }
                    UpdateViewerPosition();
                } catch (OperationCanceledException) { }
                catch (IOException) { /* The explicitly opened photo remains usable. */ }
                catch (UnauthorizedAccessException) { }
                finally {
                    siblingWorkers.Remove(worker);
                    if (ReferenceEquals(siblingRequest, request)) siblingRequest = null;
                }
            }
        }

        void OpenViewer(IEnumerable<Photo> items, Photo first, bool fromExplorer) {
            sequence = items.ToList();
            int index = sequence.FindIndex(p => p.Id != null ? p.Id == first.Id : p.FilePath == first.FilePath);
            if (index < 0) return;
            external = fromExplorer;
            Find<Grid>("ViewerPage").Visibility = Visibility.Visible;
            Motion.Present(Find<Grid>("ViewerPage"), 7);
            Find<Grid>("LibraryPage").IsEnabled = false;
            Theme.ApplyFrame(this, viewer: true);
            settingFilm = true;
            film.ItemsSource = sequence;
            settingFilm = false;
            ShowPhoto(index);
            stage.Focus();
        }

        void Step(int delta) {
            NavigateViewer((pendingViewerIndex ?? position) + delta);
        }

        // Keep the save bound to the displayed photo. Coalesce input until its
        // transaction succeeds, without decoding intermediate or reversed steps.
        int? pendingViewerIndex;
        bool returnAfterFavorite;

        void NavigateViewer(int index) {
            if (returnAfterFavorite || index < 0 || index >= sequence.Count) return;
            if (loadingFavorite) pendingViewerIndex = index == position ? (int?)null : index;
            else if (index != position) ShowPhoto(index);
        }

        void CloseViewer() {
            if (position < 0) return;
            if (loadingFavorite) { returnAfterFavorite = true; return; }
            SetViewerFullscreen(false);
            SetImageInfo(false);
            pictureRequest?.Cancel();
            siblingRequest?.Cancel();
            var target = Current;
            bool wasExternal = external;
            // In Favorites and albums an unstarred photo leaves the result.
            // Continue at its next surviving neighbor, or go back at the end.
            if (!wasExternal && page != Recent && !target.Favorite)
                target = sequence.Skip(position + 1).FirstOrDefault(p => p.Favorite)
                    ?? sequence.Take(position).LastOrDefault(p => p.Favorite) ?? target;
            loadVersion++;
            ResetZoom();
            full.Source = null;
            position = -1;
            sequence.Clear();
            film.ItemsSource = null;
            Find<Grid>("ViewerPage").Visibility = Visibility.Collapsed;
            Find<Grid>("LibraryPage").IsEnabled = true;
            Motion.Present(Find<Grid>("LibraryPage"), 5);
            Theme.ApplyFrame(this);
            external = false;
            if (!wasExternal) library.SetPref("viewer", "");
            if (displayedRevision != library.GalleryRevision) RefreshGallery(CurrentAnchor());
            if (!wasExternal) {
                // A refresh in the duplicate filter completes after the viewer closes.
                if (duplicateRequest != null) pendingDuplicateReveal = target.Id;
                else SelectViewedPhoto(target.Id);
            }
            gallery.Focus();
        }

        void SelectViewedPhoto(string id) {
            var item = photos.FirstOrDefault(p => p.Id == id);
            if (item == null) return;
            gallery.SelectedItem = item;
            // If the library changed, let the refreshed grid restore its anchor before revealing the photo.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (position < 0 && Equals(gallery.SelectedItem, item)) RevealGalleryItem(item);
            }));
        }
        void UpdateHeart() {
            var heart = Find<Button>("Heart");
            bool saved = Current != null && Current.Favorite;
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var canvas = new Canvas { Width = 20, Height = 20 };
            var outline = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M10,16.8 L4.25,11.3 C.65,7.85 5.24,3.03 8.9,6.15 L10,7.12 11.1,6.15 C14.76,3.03 19.35,7.85 15.75,11.3 Z"),
                StrokeThickness = 1.65, StrokeLineJoin = PenLineJoin.Round
            };
            outline.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, saved ? "ViewerAccent" : "ViewerInk");
            if (saved) outline.SetResourceReference(System.Windows.Shapes.Path.FillProperty, "ViewerAccent");
            canvas.Children.Add(outline);
            row.Children.Add(new Viewbox { Width = 16, Height = 16, Margin = new Thickness(0,0,compactViewerToolbar ? 0 : 6,0), Child = canvas });
            if (!compactViewerToolbar) row.Children.Add(new TextBlock { Text = saved ? "已收藏" : "收藏", VerticalAlignment = VerticalAlignment.Center });
            heart.MinWidth = compactViewerToolbar ? 36 : 78;
            heart.Padding = compactViewerToolbar ? new Thickness(0) : new Thickness(10,6,10,6);
            heart.Width = compactViewerToolbar ? 36 : double.NaN;
            heart.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(heart, saved ? "取消收藏 (F)" : "收藏 (F)");
            heart.ToolTip = saved ? "取消收藏 (F)" : "收藏 (F)";
            heart.SetResourceReference(BackgroundProperty, saved ? "ViewerTint" : "ViewerControl");
            heart.SetResourceReference(ForegroundProperty, saved ? "ViewerAccent" : "ViewerInk");
            heart.IsEnabled = Current != null && !loadingFavorite && (!Current.Missing || Current.Id != null);
        }

        async Task ToggleCurrentFavorite() {
            var photo = Current;
            if (photo == null || loadingFavorite) return;
            bool committed = false;
            loadingFavorite = true; UpdateHeart(); film.IsEnabled = false;
            try {
                bool add = !photo.Favorite;
                var saved = await Task.Run(() => library.SetFavorite(photo, add));
                if (closing) return;
                photo.Id = saved.Id; photo.Added = saved.Added; photo.Favorite = saved.Favorite; photo.Missing = saved.Missing;
                if (!external) library.SetPref("viewer", saved.Id);
                UpdateWatches();
                committed = true;
            } catch (Exception error) {
                if (!closing) MessageBox.Show(this, error.Message, "收藏失败");
            } finally {
                int destination = pendingViewerIndex ?? position;
                bool leave = returnAfterFavorite;
                pendingViewerIndex = null;
                returnAfterFavorite = loadingFavorite = false;
                if (!closing) {
                    film.IsEnabled = true;
                    if (committed && leave) {
                        position = destination;
                        CloseViewer();
                    } else if (committed && destination != position) ShowPhoto(destination);
                    else UpdateHeart();
                }
            }
        }

        async void ShowPhoto(int index) {
            if (index < 0 || index >= sequence.Count) return;
            pictureRequest?.Cancel();
            var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            pictureRequest = request;
            int version = ++loadVersion;
            position = index;
            var photo = Current;
            var imageName = Find<TextBlock>("ImageName");
            imageName.Text = photo.Name;
            imageName.ToolTip = photo.FilePath + "\n拖动文件名可将原图复制到其他窗口";
            originalPixelSize = new Size();
            Find<Button>("EditImage").IsEnabled = false;
            detailFailed = false;
            UpdateViewerPosition();
            UpdateHeart();
            settingFilm = true;
            film.SelectedIndex = index;
            film.ScrollIntoView(photo);
            settingFilm = false;
            ResetZoom();
            full.Source = null;
            Find<Button>("ZoomIn").IsEnabled = Find<Button>("ZoomOut").IsEnabled = Find<Button>("ActualPixels").IsEnabled = false;
            Find<StackPanel>("ImageError").Visibility = Visibility.Visible;
            Find<Button>("Locate").Visibility = Visibility.Collapsed;
            Find<TextBlock>("ErrorText").Text = "正在读取图片…";
            if (!external) library.SetPref("viewer", photo.Id ?? "");
            try {
                if (photo.Missing) throw new FileNotFoundException();
                var dpi = VisualTreeHelper.GetDpi(this);
                int maxEdge = (int)Math.Max(3072, Math.Ceiling(Math.Max(ActualWidth * dpi.DpiScaleX, ActualHeight * dpi.DpiScaleY)));
                Size size = new Size();
                await fullDecode.WaitAsync(request.Token);
                BitmapSource bitmap;
                try { bitmap = await Task.Run(() => Imaging.Decode(photo.FilePath, maxEdge, out size), request.Token); }
                finally { fullDecode.Release(); }
                if (version != loadVersion || closing) return;
                originalPixelSize = size;
                full.Source = bitmap;
                Motion.Fade(full, .86, 130);
                Find<Button>("EditImage").IsEnabled = !photo.Missing && ImageEditCopy.CanEdit(size);
                Find<Button>("EditImage").ToolTip = ImageEditCopy.CanEdit(size) ? "编辑图片 (Ctrl+E)" : "图片太大，暂不支持在帧集中编辑";
                Find<Button>("ZoomIn").IsEnabled = Find<Button>("ZoomOut").IsEnabled = Find<Button>("ActualPixels").IsEnabled = true;
                Find<StackPanel>("ImageError").Visibility = Visibility.Collapsed;
                UpdateViewerPosition();
            } catch (OperationCanceledException) { }
            catch (Exception) {
                if (version == loadVersion && !closing) {
                    bool missing = photo.Missing || !File.Exists(photo.FilePath);
                    Find<TextBlock>("ErrorText").Text = missing ? "找不到原文件" : "无法读取这张图片";
                    Find<Button>("Locate").Visibility = missing && photo.Id != null ? Visibility.Visible : Visibility.Collapsed;
                }
            } finally {
                if (ReferenceEquals(pictureRequest, request)) pictureRequest = null;
                request.Dispose();
            }
        }

        async Task RequestOriginalPixels(bool retry = false) {
            var currentBitmap = full.Source as BitmapSource;
            if (currentBitmap == null || Current == null || pictureRequest != null || (detailFailed && !retry) ||
                (currentBitmap.PixelWidth >= originalPixelSize.Width && currentBitmap.PixelHeight >= originalPixelSize.Height)) return;
            int version = loadVersion;
            detailFailed = false;
            UpdateViewerPosition();
            string path = Current.FilePath;
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                pictureRequest = request;
                try {
                    await fullDecode.WaitAsync(request.Token);
                    BitmapSource detail;
                    try { detail = await Task.Run(() => Imaging.Decode(path, 0), request.Token); }
                    finally { fullDecode.Release(); }
                    if (version != loadVersion || closing || request.IsCancellationRequested) return;
                    if (detail.PixelWidth != originalPixelSize.Width || detail.PixelHeight != originalPixelSize.Height)
                        throw new IOException("图片尺寸已变化。");
                    full.Source = detail;
                    ReapplyPixelScale();
                    ClampPan();
                    UpdateZoomText();
                } catch (OperationCanceledException) { }
                catch (Exception) {
                    // Keep the preview and avoid retrying on every resize or wheel tick.
                    if (version == loadVersion && !closing && !request.IsCancellationRequested) {
                        detailFailed = true;
                        UpdateViewerPosition();
                    }
                }
                finally { if (ReferenceEquals(pictureRequest, request)) pictureRequest = null; }
            }
        }

        void UpdateViewerPosition() {
            UpdateImageInfo();
            var label = (position + 1) + " / " + sequence.Count;
            if (originalPixelSize.Width > 0) label += "  ·  " + (int)originalPixelSize.Width + " × " + (int)originalPixelSize.Height;
            var index = Find<TextBlock>("ImageIndex");
            index.Text = detailFailed ? "仅显示预览 · 点 1:1 重试  ·  " + label : label;
            index.ToolTip = detailFailed ? "未能读取原始像素。请检查文件是否可用，再点 1:1 或按 Ctrl+1 重试。" : label;
            Find<Button>("ViewerReveal").IsEnabled = Current != null && !Current.Missing && File.Exists(Current.FilePath);
            Find<Button>("Prev").IsEnabled = position > 0;
            Find<Button>("Next").IsEnabled = position < sequence.Count - 1;
        }

        void RevealGalleryItem(object item, bool moveFocusOnly = false) {
            int index = gallery.Items.IndexOf(item);
            if (index < 0) return;
            var tiles = Descendant<Tiles>(gallery);
            // A pending refresh must not scroll back over a newer keyboard navigation.
            int scrollVersion = ++galleryScrollVersion;
            if (tiles != null) tiles.RevealIndex(index);
            else gallery.ScrollIntoView(item);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (scrollVersion == galleryScrollVersion && position < 0 && (moveFocusOnly ? SelectionActive : Equals(gallery.SelectedItem, item)) && gallery.IsKeyboardFocusWithin)
                    (gallery.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus();
            }));
        }

        bool MoveGalleryByKey(Key key) {
            int count = gallery.Items.Count;
            if (count == 0) return false;
            var tiles = Descendant<Tiles>(gallery);
            int columns = tiles?.ColumnCount ?? 1;
            int page = columns * (tiles?.VisibleRows ?? 1);
            var focused = SelectionActive ? PhotoAt(Keyboard.FocusedElement as DependencyObject) : null;
            int currentIndex = SelectionActive ? (focused == null ? -1 : gallery.Items.IndexOf(focused)) : gallery.SelectedIndex;
            int next = currentIndex >= 0 ? currentIndex : Math.Min(count - 1, tiles?.FirstIndex ?? 0);
            switch (key) {
                case Key.Left: if (currentIndex >= 0) next--; break;
                case Key.Right: if (currentIndex >= 0) next++; break;
                case Key.Up: if (currentIndex >= 0 && next >= columns) next -= columns; break;
                case Key.Down: if (currentIndex >= 0 && next / columns < (count - 1) / columns) next += columns; break;
                case Key.PageUp: if (currentIndex >= 0) next -= page; break;
                case Key.PageDown: if (currentIndex >= 0) next += page; break;
                case Key.Home: next = 0; break;
                case Key.End: next = count - 1; break;
                default: return false;
            }
            next = Math.Max(0, Math.Min(count - 1, next));
            if (SelectionActive) RevealGalleryItem(gallery.Items[next], moveFocusOnly: true);
            else {
                gallery.SelectedIndex = next;
                RevealGalleryItem(gallery.SelectedItem);
            }
            return true;
        }

        void HandleKeys(object sender, KeyEventArgs e) {
            if (SettingsOpen) return;
            if (batchActive) {
                if (!e.IsRepeat && (e.Key == Key.Escape || e.Key == Key.Enter || e.Key == Key.Space)) StopBatch();
                e.Handled = true;
                return;
            }
            if (CommandsOpen) { HandleCommandKey(e); return; }
            if (position < 0 && e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) {
                if (!e.IsRepeat) ReportErrors(OpenCommands);
                e.Handled = true;
                return;
            }
            if (position >= 0) {
                if (e.Key == Key.Escape) {
                    if (fullscreenViewer) SetViewerFullscreen(false);
                    else CloseViewer();
                }
                else if (e.Key == Key.E && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { if (!e.IsRepeat && Find<Button>("ViewerReveal").IsEnabled) ReportErrors(RevealCurrent); }
                else if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control) { if (!e.IsRepeat && Find<Button>("EditImage").IsEnabled) ReportErrors(EditCurrent); }
                else if (e.Key == Key.I && Keyboard.Modifiers == ModifierKeys.None) { if (!e.IsRepeat) ToggleImageInfo(); }
                else if (e.Key == Key.F11 && Keyboard.Modifiers == ModifierKeys.None) { if (!e.IsRepeat) ToggleViewerFullscreen(); }
                else if (e.Key == Key.Left) Step(-1);
                else if (e.Key == Key.Right) Step(1);
                else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.None) { if (!e.IsRepeat && Find<Button>("Heart").IsEnabled) _ = ToggleCurrentFavorite(); }
                else if (e.Key == Key.Home) { NavigateViewer(0); }
                else if (e.Key == Key.End) { NavigateViewer(sequence.Count - 1); }
                else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.D0 || e.Key == Key.NumPad0)) ResetZoom();
                else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.D1 || e.Key == Key.NumPad1)) ShowActualPixels();
                else if ((Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.None &&
                    (e.Key == Key.Add || e.Key == Key.OemPlus || e.Key == Key.Subtract || e.Key == Key.OemMinus)) {
                    ZoomBy(e.Key == Key.Add || e.Key == Key.OemPlus ? 1 : -1, 0, 0);
                }
                else return;
            } else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && lastFavorite != null &&
                !(Keyboard.FocusedElement is TextBox)) {
                if (!e.IsRepeat) ReportErrors(UndoLastFavorite);
            } else if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.Control) {
                if (!e.IsRepeat) ReportErrors(TogglePanel);
            } else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) {
                searchBox.Focus();
                searchBox.SelectAll();
            } else if (searchBox.IsKeyboardFocusWithin && e.Key == Key.Escape && searchBox.Text.Length > 0) {
                searchBox.Clear();
                ApplyGalleryQuery();
            } else if (SelectionActive && e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) {
                SetSelectionMode(false);
                Find<Button>("SelectionToggle").Focus();
            } else if (SelectionActive && gallery.IsKeyboardFocusWithin && e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) {
                gallery.SelectAll();
            } else if (gallery.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None && MoveGalleryByKey(e.Key)) {
                // Follow the visual grid even if the destination row is not realized yet.
            } else if (SelectionActive && gallery.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.None &&
                (e.Key == Key.Enter || e.Key == Key.Space)) {
                var focused = PhotoAt(Keyboard.FocusedElement as DependencyObject);
                if (focused != null) {
                    if (gallery.SelectedItems.Contains(focused)) gallery.SelectedItems.Remove(focused);
                    else gallery.SelectedItems.Add(focused);
                }
            } else if (gallery.IsKeyboardFocusWithin && e.Key == Key.Enter && gallery.SelectedItem is Photo image) {
                OpenGalleryPhoto(image);
            } else if (gallery.IsKeyboardFocusWithin && (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))) {
                var selected = gallery.SelectedItem;
                var placement = (gallery.ItemContainerGenerator.ContainerFromItem(selected) as FrameworkElement) ?? gallery;
                OpenGalleryMenu(placement, PlacementMode.Bottom);
            } else return;
            e.Handled = true;
        }

        void ResetZoom() {
            actualPixels = false;
            scale.ScaleX = scale.ScaleY = 1;
            pan.X = pan.Y = 0;
            EndPan();
            UpdateZoomText();
        }
        // Convert the fitted bitmap's width in DIPs to device pixels so that 100%
        // describes original pixels, not a multiple of the fit-to-window scale.
        double PixelScale() {
            var bitmap = full.Source as BitmapSource;
            if (bitmap == null || originalPixelSize.Width <= 0 || stage.ActualWidth <= 0 || stage.ActualHeight <= 0) return 1;
            var dpi = VisualTreeHelper.GetDpi(stage);
            double fit = Math.Min(stage.ActualWidth / bitmap.Width, stage.ActualHeight / bitmap.Height);
            return originalPixelSize.Width / (bitmap.Width * fit * dpi.DpiScaleX);
        }
        void ReapplyPixelScale() {
            if (actualPixels) scale.ScaleX = scale.ScaleY = PixelScale();
        }
        void ShowActualPixels() {
            if (full.Source == null) return;
            actualPixels = true;
            EndPan();
            pan.X = pan.Y = 0;
            ReapplyPixelScale();
            ClampPan();
            UpdateZoomText();
            _ = RequestOriginalPixels(retry: true);
        }
        void UpdateZoomText() {
            bool fitted = !actualPixels && scale.ScaleX == 1;
            var fit = Find<Button>("Fit");
            fit.Content = fitted ? "适应窗口" : Math.Round(scale.ScaleX / PixelScale() * 100) + "%  ·  适应窗口";
            var actual = Find<Button>("ActualPixels");
            actual.SetResourceReference(BackgroundProperty, actualPixels ? "ViewerTint" : "ViewerControl");
            actual.SetResourceReference(ForegroundProperty, actualPixels ? "ViewerAccent" : "ViewerInk");
            stage.Cursor = scale.ScaleX > 1 ? Cursors.Hand : Cursors.Arrow;
        }
        void ClampPan() {
            var image = full.Source;
            if (image == null || stage.ActualWidth <= 0 || stage.ActualHeight <= 0) return;
            double fit = Math.Min(stage.ActualWidth / image.Width, stage.ActualHeight / image.Height);
            double x = Math.Max(0, (image.Width * fit * scale.ScaleX - stage.ActualWidth) / 2);
            double y = Math.Max(0, (image.Height * fit * scale.ScaleY - stage.ActualHeight) / 2);
            pan.X = Math.Max(-x, Math.Min(x, pan.X));
            pan.Y = Math.Max(-y, Math.Min(y, pan.Y));
        }
        void ResizeViewer() {
            bool compact = shell.ActualWidth < 790;
            if (compact != compactViewerToolbar) { compactViewerToolbar = compact; UpdateHeart(); }
            ReapplyPixelScale();
            ClampPan();
            UpdateZoomText();
            var bitmap = full.Source as BitmapSource;
            if (bitmap == null || stage.ActualWidth <= 0 || stage.ActualHeight <= 0) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double fit = Math.Min(stage.ActualWidth / bitmap.Width, stage.ActualHeight / bitmap.Height);
            if (fit * bitmap.Width * dpi.DpiScaleX > bitmap.PixelWidth + 2 ||
                fit * bitmap.Height * dpi.DpiScaleY > bitmap.PixelHeight + 2)
                _ = RequestOriginalPixels();
        }

        void ZoomWheel(object sender, MouseWheelEventArgs e) {
            if (full.Source == null) return;
            var pointer = e.GetPosition(stage);
            ZoomBy(e.Delta / 120d, pointer.X - stage.ActualWidth / 2, pointer.Y - stage.ActualHeight / 2);
            e.Handled = true;
        }
        void ZoomBy(double steps, double x, double y) {
            if (full.Source == null) return;
            double previous = scale.ScaleX, pixel = PixelScale();
            actualPixels = false;
            scale.ScaleX = scale.ScaleY = Math.Max(Math.Min(1, pixel), Math.Min(Math.Max(12, pixel), previous * Math.Pow(1.18, steps)));
            double factor = scale.ScaleX / previous;
            pan.X = x - (x - pan.X) * factor; pan.Y = y - (y - pan.Y) * factor;
            ClampPan(); UpdateZoomText();
            if (scale.ScaleX > 1) _ = RequestOriginalPixels();
        }
        void BeginPan(object sender, MouseButtonEventArgs e) {
            if (scale.ScaleX == 1 || !ReferenceEquals(e.OriginalSource, stage)) return;
            var pointer = e.GetPosition(stage);
            drag = new Point(pointer.X - pan.X, pointer.Y - pan.Y);
            stage.CaptureMouse();
        }
        void MovePan(object sender, MouseEventArgs e) {
            if (drag == null) return;
            var pointer = e.GetPosition(stage);
            pan.X = pointer.X - drag.Value.X;
            pan.Y = pointer.Y - drag.Value.Y;
            ClampPan();
        }
        void EndPan() {
            drag = null;
            if (stage.IsMouseCaptured) stage.ReleaseMouseCapture();
        }
    }
}
