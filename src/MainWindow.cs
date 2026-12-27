using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace FrameShelf {
    internal sealed partial class MainWindow : Window {
        const string Recent = "recent", Favorites = "favorites";
        readonly Library library;
        readonly Grid shell;
        readonly GalleryList gallery;
        readonly ListBox film;
        readonly TextBox searchBox;
        readonly ComboBox sortPhotos, filterFiles;
        CancellationTokenSource pendingSearch;
        bool SearchPending => pendingSearch != null;
        readonly StackPanel albumNav;
        MotionRail sidebarRail;
        readonly Grid stage;
        readonly Image full;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform pan = new TranslateTransform();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        readonly string launchFile;
        readonly Func<string> pickImage;
        readonly Action<string> revealPath;
        readonly Func<Window, string, string> pickEditedCopy;
        Task<bool> scanTask;
        long displayedRevision;
        int galleryScrollVersion;
        string page;
        List<Photo> pagePhotos = new List<Photo>();
        List<Photo> photos = new List<Photo>();
        List<Photo> sequence = new List<Photo>();
        int position = -1, loadVersion;
        bool external, settingFilm, loadingFavorite, closing, restoringGallerySelection;
        Point? drag;
        Photo Current { get { return position < 0 ? null : sequence[position]; } }

        public MainWindow(Library library, string launchFile, string defaultBackupFolder = null, Func<string> pickImage = null, Action<string> revealPath = null, Func<Window, string, string> pickEditedCopy = null) {
            this.library = library;
            this.launchFile = launchFile;
            this.pickImage = pickImage ?? ChooseImage;
            this.revealPath = revealPath ?? RevealInExplorer;
            this.pickEditedCopy = pickEditedCopy;
            this.defaultBackupFolder = defaultBackupFolder;
            page = library.Pref("page", Recent);
            ApplyAppearance();
            ResetThumbnailCache();
            Title = "帧集 · FrameShelf"; Width = 1210; Height = 790; MinWidth = 680; MinHeight = 490;
            SetResourceReference(BackgroundProperty, "Base");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))
                shell = (Grid)XamlReader.Load(markup);
            Content = shell;
            Theme.SetHeadingText(Find<TextBlock>("TitleText"));
            gallery = Find<GalleryList>("Gallery"); film = Find<ListBox>("Film");
            film.Visibility = ShowViewerFilm ? Visibility.Visible : Visibility.Collapsed;
            searchBox = Find<TextBox>("SearchBox"); sortPhotos = Find<ComboBox>("SortPhotos"); filterFiles = Find<ComboBox>("FilterFiles");
            ConfigureGalleryQuery();
            ConfigureWorkspace();
            sidebarRail = new MotionRail(Find<Canvas>("SidebarMotionLayer"), true);
            albumNav = Find<StackPanel>("AlbumNav");
            stage = Find<Grid>("CanvasArea"); full = Find<Image>("FullImage");
            var transform = new TransformGroup();
            transform.Children.Add(scale); transform.Children.Add(pan);
            full.RenderTransform = transform;
            full.IsHitTestVisible = false;

            Bind("RecentButton", () => Navigate(Recent));
            Bind("FavoritesButton", () => Navigate(Favorites));
            Bind("NewAlbum", CreateAlbum);
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Open,
                (s, e) => { ReportErrors(OpenImage); e.Handled = true; },
                (s, e) => { e.CanExecute = CanOpenImage; e.Handled = true; }));
            InputBindings.Add(new KeyBinding(ApplicationCommands.Open, Key.O, ModifierKeys.Control));
            Find<Button>("EmptyAdd").Click += async (s,e) => {
                try { await AddDirectoryCore(true); }
                catch (Exception error) { if (!closing) Find<TextBlock>("Status").Text = "添加目录失败 · " + error.Message; }
            };
            Bind("SelectionToggle", () => SetSelectionMode(!SelectionActive));
            Bind("BatchFavorite", () => FavoriteGallerySelection(SelectedGalleryPhotos()));
            Bind("BatchMove", () => ChooseBatchDestination(SelectedGalleryPhotos().Where(p => !p.Missing).ToList()));
            Bind("BatchDelete", () => ConfirmBatchRecycle(SelectedGalleryPhotos().Where(p => !p.Missing).ToList()));
            Bind("StopBatch", StopBatch);
            Bind("SettingsButton", OpenSettings);
            Bind("UpdateNotice", OpenUpdateSettings);
            Bind("Back", CloseViewer);
            Bind("Prev", () => Step(-1)); Bind("Next", () => Step(1));
            Bind("Fit", ResetZoom); Bind("ActualPixels", ShowActualPixels);
            Bind("Fullscreen", ToggleViewerFullscreen);
            Bind("ViewerReveal", RevealCurrent);
            Bind("EditImage", EditCurrent);
            Find<Button>("Heart").Click += async (s, e) => await ToggleCurrentFavorite();
            Bind("Locate", () => Relocate(Current));
            Find<Button>("Locate").Visibility = Visibility.Collapsed;
            Find<Button>("EmptyRestore").Click += async (s,e) => await RestoreBackup(ChooseBackup(this));
            Find<Button>("NewAlbum").SetValue(AutomationProperties.NameProperty, "新建收藏夹");
            Find<Button>("Prev").SetValue(AutomationProperties.NameProperty, "上一张");
            Find<Button>("Next").SetValue(AutomationProperties.NameProperty, "下一张");

            gallery.MouseDoubleClick += (s, e) => {
                if (IsHeartHit(e.OriginalSource as DependencyObject)) return;
                var item = PhotoAt(e.OriginalSource as DependencyObject);
                if (!SelectionActive && e.ChangedButton == MouseButton.Left && item != null &&
                    (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) {
                    OpenGalleryPhoto(item); e.Handled = true;
                }
            };
            gallery.PreviewMouseRightButtonDown += (s, e) => {
                var item = PhotoAt(e.OriginalSource as DependencyObject);
                if (item == null) return;
                if (!gallery.SelectedItems.Contains(item)) {
                    if (SelectionActive) gallery.SelectedItems.Add(item);
                    else gallery.SelectedItem = item;
                }
                OpenGalleryMenu(gallery, PlacementMode.MousePoint);
                e.Handled = true;
            };
            gallery.ContextMenuOpening += (s, e) => {
                if (gallery.SelectedItems.Count == 0) return;
                OpenGalleryMenu(gallery, PlacementMode.MousePoint); e.Handled = true;
            };
            gallery.SelectionChanged += (s, e) => { if (!restoringGallerySelection) UpdateGalleryCount(); };
            film.SelectionChanged += (s, e) => { if (!settingFilm && film.SelectedIndex >= 0) ShowPhoto(film.SelectedIndex); };
            film.PreviewMouseWheel += (s, e) => {
                var scroll = Descendant<ScrollViewer>(film);
                if (scroll == null) return;
                if (e.Delta > 0) scroll.LineLeft(); else scroll.LineRight();
                e.Handled = true;
            };
            stage.PreviewMouseRightButtonDown += (s,e) => {
                if (Current == null) return;
                stage.ContextMenu = CreateViewerMenu(stage);
                stage.ContextMenu.IsOpen = true;
                e.Handled = true;
            };
            stage.PreviewMouseWheel += ZoomWheel;
            stage.MouseLeftButtonDown += BeginPan;
            stage.MouseMove += MovePan;
            stage.MouseLeftButtonUp += (s, e) => EndPan();
            stage.LostMouseCapture += (s, e) => { drag = null; };
            stage.SizeChanged += (s, e) => ResizeViewer();
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (!closing && position >= 0) ResizeViewer();
            }));
            WireFileExport();
            PreviewKeyDown += HandleKeys;
            AllowDrop = true;
            PreviewDragEnter += PreviewImageDrop;
            PreviewDragOver += PreviewImageDrop;
            PreviewDragLeave += (s, e) => ShowDropHint(false);
            PreviewDrop += ReceiveImageDrop;
            SystemEvents.UserPreferenceChanged += OnThemeChanged;
            SystemParameters.StaticPropertyChanged += OnSystemAppearanceChanged;
            SourceInitialized += (s, e) => Theme.ApplyFrame(this);
            Closed += (s, e) => {
                closing = true;
                SystemEvents.UserPreferenceChanged -= OnThemeChanged;
                SystemParameters.StaticPropertyChanged -= OnSystemAppearanceChanged;
                StopMonitoring();
                CancelSearch();
                updateTimer.Stop();
                lifetime.Cancel();
                FinishBackups();
            };
            Closing += (s, e) => {
                if (loadingFavorite || batchActive || restoring) { e.Cancel = true; return; }
                ReportErrors(SaveLocation);
            };
            Loaded += OnLoaded;
        }

        T Find<T>(string name) where T : FrameworkElement { return (T)shell.FindName(name); }
        void Bind(string name, Action action) { Find<Button>(name).Click += (s, e) => ReportErrors(action); }
        void ReportErrors(Action action) {
            try { action(); }
            catch (Exception error) { MessageBox.Show(this, error.Message, "帧集", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        void OnThemeChanged(object sender, UserPreferenceChangedEventArgs e) { RefreshTheme(); }
        void OnSystemAppearanceChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(SystemParameters.HighContrast)) RefreshTheme();
        }
        void RefreshTheme() {
            Dispatcher.BeginInvoke(new Action(() => {
                if (closing) return;
                ApplyAppearance();
                foreach (Window dialog in OwnedWindows) Theme.ApplyFrame(dialog);
            }));
        }
        static T Descendant<T>(DependencyObject node) where T : DependencyObject {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) {
                DependencyObject child = VisualTreeHelper.GetChild(node, i);
                var match = child as T ?? Descendant<T>(child);
                if (match != null) return match;
            }
            return null;
        }
        Photo PhotoAt(DependencyObject hit) {
            return hit == null ? null : (ItemsControl.ContainerFromElement(gallery, hit) as ListBoxItem)?.DataContext as Photo;
        }

        async void OnLoaded(object sender, RoutedEventArgs e) {
            seenExternalRevision = library.ExternalRevision;
            if (string.IsNullOrEmpty(launchFile)) RestoreLocation();
            else {
                RefreshGallery(library.Pref("anchor:" + page), false);
                ReportErrors(() => OpenExternal(launchFile));
            }
            StartMonitoring();
            StartBackups();

            await Scan();
        }

        void ResetThumbnailCache() {
            SetValue(Thumb.ThumbnailCacheProperty, new ThumbnailCache(Path.Combine(library.Home, "thumbs")));
        }

        void RestoreLocation() {
            page = library.Pref("page", Recent);
            RefreshGallery(library.Pref("anchor:" + page), false);
            string last = library.Pref("viewer");
            var saved = photos.FirstOrDefault(p => p.Id == last);
            if (saved != null) OpenViewer(photos, saved, false);
        }

        async Task Scan() {
            if (closing) return;
            if (scanTask != null || batchActive || restoring) { SignalScan(); return; }

            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                scanTask = Task.Run(() => library.Scan(cancel.Token));
                try {
                    bool retry = await scanTask;
                    if (retry) nextSweep = DateTime.UtcNow.AddSeconds(2);
                    if (closing) return;
                    if (loadingFavorite) SignalScan();
                    else if (displayedRevision != library.GalleryRevision) RefreshAfterFiles();
                    UpdateWatches();
                } catch (OperationCanceledException) { }
                catch (Exception error) {
                    if (!closing) Find<TextBlock>("Status").Text = "扫描未完成 · " + error.Message;
                } finally { scanTask = null; }
            }
        }

        public void WaitForWork() {
            try { scanTask?.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
            catch (Exception) { /* Scan reports its own failure while the window is open. */ }
            try { replicaTask?.GetAwaiter().GetResult(); }
            catch (IOException) { /* A closing window no longer needs to refresh. */ }
            foreach (var worker in siblingWorkers) {
                try { worker.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            exitBackup?.GetAwaiter().GetResult();
        }

        async Task AddDirectoryCore(bool goToRecent) {
            if (scanTask != null) { Find<TextBlock>("Status").Text = "当前扫描结束后可以添加目录。"; return; }
            using (var dialog = new Forms.FolderBrowserDialog {
                Description = "选择包含图片的目录。帧集会读取其中的图片和子目录。", ShowNewFolderButton = false
            }) {
                if (dialog.ShowDialog(new NativeOwner(this)) != Forms.DialogResult.OK) return;
                ReportErrors(() => library.AddRoot(dialog.SelectedPath));
            }
            if (goToRecent) Navigate(Recent);
            UpdateWatches();
            await Scan();
        }

        sealed class NativeOwner : Forms.IWin32Window {
            public IntPtr Handle { get; private set; }
            public NativeOwner(Window owner) { Handle = new System.Windows.Interop.WindowInteropHelper(owner).Handle; }
        }


        Window Dialog(string title, UIElement content, double width) {
            var dialog = new Window {
                Title = title, Owner = this, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = content,
                Background = Theme.Brush("Base"), Foreground = Theme.Brush("Ink"),
                FontFamily = new FontFamily(Theme.Typeface), FontSize = 14
            };
            dialog.SourceInitialized += (s, e) => Theme.ApplyFrame(dialog);
            return dialog;
        }

        string CurrentAnchor() {
            if (photos.Count == 0) return "";
            var panel = Descendant<Tiles>(gallery);
            return panel == null ? "" : photos[Math.Min(panel.FirstIndex, photos.Count - 1)].Id;
        }

        void SaveLocation() {
            library.SetPref("page", page);
            var anchor = CurrentAnchor();
            if (anchor.Length != 0) library.SetPref("anchor:" + page, anchor);
            if (!external) library.SetPref("viewer", Current?.Id ?? "");
        }

        void Navigate(string next) {
            DismissFavoriteNotice();
            bool changed = next != page;
            if (changed) SetSelectionMode(false);
            SaveLocation();
            page = next; library.SetPref("page", next); library.SetPref("viewer", "");
            RefreshGallery(library.Pref("anchor:" + page), false);
            if (changed) Motion.Present(Find<Grid>("Workspace"), 5);
        }

        void RefreshGallery(string anchor, bool retainSelection = true) {
            var albums = library.Albums();
            var album = albums.FirstOrDefault(a => a[0] == page);
            if (page != Recent && page != Favorites && album == null) page = Recent;
            displayedRevision = library.GalleryRevision;
            pagePhotos = library.List(page);
            ApplyGalleryQuery(anchor, retainSelection, preserveDuplicateReveal: true);
            Find<TextBlock>("TitleText").Text = album != null ? album[1] : page == Favorites ? "我的收藏" : "最近添加";
            var counts = page == Recent ? new[] { pagePhotos.Count.ToString(), pagePhotos.Count(p => p.Favorite).ToString() }
                : library.GalleryCounts();
            Theme.Nav(Find<Button>("RecentButton"), Theme.Clock, "最近添加", page == Recent, counts[0], slide:true);
            Theme.Nav(Find<Button>("FavoritesButton"), Theme.Heart, "我的收藏", page == Favorites, counts[1], slide:true);

            albumNav.Children.Clear();
            Button active = page == Recent ? Find<Button>("RecentButton") : page == Favorites ? Find<Button>("FavoritesButton") : null;
            foreach (var a in albums) {
                var button = new Button { Margin = new Thickness(0, 0, 0, 3) };
                Theme.Nav(button, Theme.Album, a[1], page == a[0], a[2], slide:true);
                if (page == a[0]) active = button;
                button.Click += (s, e) => ReportErrors(() => Navigate(a[0]));
                button.ContextMenu = new ContextMenu();
                AddMenuItem(button.ContextMenu, "重命名…", () => EditAlbum(a));
                AddMenuItem(button.ContextMenu, "删除收藏夹…", () => DeleteAlbum(a));
                albumNav.Children.Add(button);
            }
            sidebarRail?.Select(page,active);
        }

        void ConfigureGalleryQuery() {
            var hint = Find<TextBlock>("SearchHint");
            var shortcut = Find<Border>("SearchShortcut");
            searchBox.SizeChanged += (s, e) => {
                // Fit the search bar to its actual room without reflowing the gallery.
                bool compact = e.NewSize.Width < 215;
                hint.Text = compact ? "搜索图片" : "搜索文件名或路径";
                hint.Margin = new Thickness(34, 0, compact ? 10 : 50, 0);
                shortcut.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            };
            GallerySort sort;
            if (!Enum.TryParse(library.Pref("gallerySort"), out sort) || !Enum.IsDefined(typeof(GallerySort), sort)) sort = GallerySort.Newest;
            sortPhotos.SelectedIndex = (int)sort;
            sortPhotos.SelectionChanged += (s, e) => ReportErrors(() => {
                library.SetPref("gallerySort", ((GallerySort)sortPhotos.SelectedIndex).ToString());
                if (duplicates == null) ApplyGalleryQuery();
                else if (displayedRevision != library.GalleryRevision) RefreshGallery(null);
                else if (SearchPending) ApplyGalleryQuery();
                else {
                    duplicates = duplicates.Reorder(pagePhotos, (GallerySort)sortPhotos.SelectedIndex);
                    ShowGalleryResults(duplicates.Photos, null, SelectedPhotoIds(), true);
                    ShowDuplicateSummary();
                }
            });
            Bind("SelectCopies", SelectExtraCopies);
            Bind("RefreshDuplicates", () => RefreshGallery(CurrentAnchor()));
            filterFiles.SelectionChanged += (s, e) => {
                // Don't carry a bulk duplicate selection into a view without group warnings.
                if (duplicates != null || duplicateRequest != null) SetSelectionMode(false);
                ApplyGalleryQuery();
            };
            searchBox.TextChanged += (s, e) => {
                Find<Button>("ClearSearch").Visibility = searchBox.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                ScheduleSearch();
            };
            Bind("ClearSearch", () => {
                searchBox.Clear();
                ApplyGalleryQuery();
                searchBox.Focus();
            });
            Bind("ResetFilters", () => {
                searchBox.Clear();
                if (filterFiles.SelectedIndex != (int)FileAvailability.All) filterFiles.SelectedIndex = (int)FileAvailability.All;
                else ApplyGalleryQuery();
                searchBox.Focus();
            });
        }

        // A cancellable delay is independent of the WPF DispatcherTimer's native
        // message/timer scheduling, which can stall when returning from a viewer.
        void CancelSearch() {
            var previous = pendingSearch;
            pendingSearch = null;
            previous?.Cancel();
        }
        async void ScheduleSearch() {
            CancelSearch();
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                pendingSearch = request;
                try {
                    await Task.Delay(160, request.Token);
                    if (!closing && ReferenceEquals(pendingSearch, request) && !request.IsCancellationRequested) {
                        pendingSearch = null;
                        ApplyGalleryQuery();
                    }
                } catch (OperationCanceledException) { }
                finally { if (ReferenceEquals(pendingSearch, request)) pendingSearch = null; }
            }
        }

        CancellationTokenSource duplicateRequest;
        DuplicateSearch duplicates;
        string pendingDuplicateReveal;
        string duplicateQueryPage, duplicateQueryText;

        void ApplyGalleryQuery(string anchor = null, bool retainSelection = true, bool preserveDuplicateReveal = false) {
            CancelSearch();
            var availability = (FileAvailability)filterFiles.SelectedIndex;
            bool filtered = !string.IsNullOrWhiteSpace(searchBox.Text) || availability != FileAvailability.All;
            duplicateRequest?.Cancel();
            // A background refresh can restart an in-flight duplicate comparison just as
            // the viewer returns. Keep its requested reveal only for the same query.
            if (!preserveDuplicateReveal || availability != FileAvailability.Duplicates ||
                duplicateQueryPage != page || duplicateQueryText != searchBox.Text)
                pendingDuplicateReveal = null;
            duplicateQueryPage = page;
            duplicateQueryText = searchBox.Text;
            var previousReview = duplicates;
            duplicates = null;
            var result = GalleryQuery.Apply(pagePhotos, searchBox.Text, (GallerySort)sortPhotos.SelectedIndex, availability);
            var selected = retainSelection ? SelectedPhotoIds() : new HashSet<string>();
            if (availability == FileAvailability.Duplicates) {
                SearchDuplicates(result, anchor, selected, previousReview);
                return;
            }
            ShowGalleryResults(result, anchor, selected, filtered);
        }

        async void SearchDuplicates(List<Photo> candidates, string anchor, HashSet<string> selected, DuplicateSearch previousReview) {
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                duplicateRequest = request;
                var token = request.Token;
                ShowGalleryResults(new List<Photo>(), null, new HashSet<string>(), true);
                var title = Find<TextBlock>("EmptyTitle");
                var hint = Find<TextBlock>("EmptyHint");
                title.Text = "正在比对图片…";
                hint.Text = "只读取大小相同的文件，清除筛选即可停止。";
                var progress = new Progress<int>(count => {
                    if (request == duplicateRequest && !token.IsCancellationRequested)
                        hint.Text = "已检查 " + count + " 个候选文件，清除筛选即可停止。";
                });
                try {
                    var found = await Task.Run(() => DuplicateSearch.Run(candidates, token, progress,
                        library.AmbiguousFileIdentities()), token);
                    if (token.IsCancellationRequested || closing || request != duplicateRequest) return;
                    duplicates = found;
                    // A changed group or favorite invalidates any checks made against the old review.
                    if (SelectionActive && selected.Count > 0 && !found.SameReview(previousReview)) selected.Clear();
                    ShowGalleryResults(found.Photos, anchor, selected, true);
                    if (pendingDuplicateReveal != null && position < 0) SelectViewedPhoto(pendingDuplicateReveal);
                    pendingDuplicateReveal = null;
                    ShowDuplicateSummary();
                } catch (OperationCanceledException) { }
                catch (System.Security.Cryptography.CryptographicException) {
                    if (!token.IsCancellationRequested) {
                        title.Text = "无法比对图片";
                        hint.Text = "无法计算文件摘要，请清除筛选后重试。";
                    }
                } finally {
                    if (request == duplicateRequest) duplicateRequest = null;
                }
            }
        }

        void ShowGalleryResults(List<Photo> result, string anchor, HashSet<string> selected, bool filtered) {
            var previousTiles = Descendant<Tiles>(gallery);
            int previousFirst = previousTiles?.FirstIndex ?? -1;
            double previousOffset = previousTiles?.VerticalOffset ?? 0;
            bool sameAnchor = previousFirst >= 0 && previousFirst < photos.Count && photos[previousFirst].Id == anchor;
            if (!ReferenceEquals(gallery.ItemsSource, result)) {
                photos = result;
                restoringGallerySelection = true;
                try {
                    gallery.ItemsSource = photos;
                    if (SelectionActive) {
                        gallery.SelectPhotos(photos.Where(p => selected.Contains(p.Id)));
                    } else if (selected.Count > 0) {
                        gallery.SelectedItem = photos.FirstOrDefault(p => selected.Contains(p.Id));
                    }
                } finally { restoringGallerySelection = false; }
            }
            UpdateGalleryCount();
            Find<StackPanel>("Empty").Visibility = photos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("EmptyActions").Visibility = !filtered && page == Recent ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("ResetFilters").Visibility = filtered ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("EmptyTitle").Text = filtered ? "没有匹配的图片" : page == Recent ? "图库里还没有图片" : "这里还没有收藏的图片";
            Find<TextBlock>("EmptyHint").Text = filtered ? "试试其他关键词，或调整文件状态。"
                : page == Recent ? "添加目录开始浏览，或将单张图片拖到窗口中打开。"
                : page == Favorites ? "将鼠标移到图片上，点击爱心即可收藏。" : "在缩略图的右键菜单中，可以把图片加入收藏夹。";

            var index = photos.FindIndex(p => p.Id == anchor);
            int scrollVersion = ++galleryScrollVersion;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (scrollVersion != galleryScrollVersion) return;
                var tiles = Descendant<Tiles>(gallery);
                if (sameAnchor && previousFirst == index) tiles?.SetVerticalOffset(previousOffset);
                else tiles?.AlignIndex(Math.Max(0, index));
            }));
        }

        internal bool SelectionActive { get { return gallery.SelectionMode == SelectionMode.Multiple; } }

        internal void SetSelectionMode(bool active) {
            if (active == SelectionActive) return;
            restoringGallerySelection = true;
            try {
                gallery.UnselectAll();
                gallery.SelectionMode = active ? SelectionMode.Multiple : SelectionMode.Single;
            } finally { restoringGallerySelection = false; }
            var toggle = Find<Button>("SelectionToggle");
            ArrangeHeading();
            toggle.ToolTip = active ? "退出多选 (Esc)" : "多选图库中的图片";

            AutomationProperties.SetName(toggle, active ? "完成选择" : "选择图片");
            Find<StackPanel>("BatchActions").Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            UpdateGalleryCount();
            if (active && IsActive) gallery.Focus();
        }

        List<Photo> SelectedGalleryPhotos() { return gallery.SelectedItems.Cast<Photo>().ToList(); }

        void UpdateGalleryCount() {
            int selected = SelectionActive ? gallery.SelectedItems.Count : 0;
            UpdateDuplicateBar(selected);
            Find<TextBlock>("SelectionLabel").Text = SelectionActive ? (selected > 0 ? "完成 " + selected : "完成") : "选择";
            bool available = selected > 0 && gallery.SelectedItems.Cast<Photo>().Any(p => !p.Missing);
            bool removeFavorite = selected > 0 && gallery.SelectedItems.Cast<Photo>().All(p => p.Favorite);
            var favorite = Find<Button>("BatchFavorite");
            favorite.IsEnabled = selected > 0;
            favorite.Content = removeFavorite ? "取消收藏" : "收藏";
            favorite.ToolTip = removeFavorite ? "取消所选图片的收藏" : "收藏选中的图片";
            AutomationProperties.SetName(favorite, removeFavorite ? "批量取消收藏" : "批量收藏");
            Find<Button>("BatchMove").IsEnabled = available;
            Find<Button>("BatchDelete").IsEnabled = available;
            Find<Button>("SelectionToggle").IsEnabled = SelectionActive || photos.Count > 0;
            string count = photos.Count == pagePhotos.Count ? photos.Count.ToString() : photos.Count + " / " + pagePhotos.Count;
            var summary = duplicates == null ? count + " 张图片" : duplicates.Groups + " 组 · " + photos.Count + " 张重复图片";
            if (duplicates != null && duplicates.Skipped > 0) summary += " · 已跳过 " + duplicates.Skipped + " 张";
            Find<TextBlock>("CountText").Text = summary + (SelectionActive ? " · 已选 " + selected + " 张" : "");
        }
    }
}
