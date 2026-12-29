using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Input;

namespace FrameShelf {
    // The clip follows virtualized cells and DPI changes without bitmap masks.
    public sealed class PhotoSurface : Grid {
        protected override void OnRenderSizeChanged(SizeChangedInfo info) {
            base.OnRenderSizeChanged(info);
            var clip = new RectangleGeometry(new Rect(info.NewSize), 9, 9);
            clip.Freeze();
            Clip = clip;
        }
    }

    internal sealed partial class MainWindow {
        static bool IsHeartHit(DependencyObject source) {
            while (source is Visual && !(source is ListBoxItem)) {
                if (source is Button button && button.Name == "QuickHeart") return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        int sidebarMode = 1;
        bool narrowSidebar;
        double expandedSidebarOffset;
        readonly Dictionary<string, Button> albumButtons = new Dictionary<string, Button>();
        void ConfigureWorkspace() {
            using (var source = typeof(MainWindow).Assembly.GetManifestResourceStream("FrameShelf.ico")) {
                var icon = new System.Windows.Media.Imaging.IconBitmapDecoder(source,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                Find<Image>("BrandIcon").Source = icon.Frames.First(frame => frame.PixelWidth == 64);
            }
            var sidebar = Find<Border>("Sidebar");
            var bar = Find<Grid>("TopBar");
            var workspace = Find<Grid>("Workspace");
            var photosOnly = Find<CheckBox>("PhotosOnly");
            var density = Find<ListBox>("Density");

            ConfigureSidebarTools(false);
            Bind("LibrarySources", () => OpenSettingsAt(1));
            int mode;
            if(!int.TryParse(library.Pref("showSidebar","1"),out mode) || mode<0 || mode>2) mode=1;
            SetPanelMode(mode,false);
            Bind("AlbumFlyout", OpenAlbumFlyout);
            int thumbnailMode;
            if (!int.TryParse(library.Pref("thumbnailLayout","0"),out thumbnailMode) || thumbnailMode<0 || thumbnailMode>2) thumbnailMode=0;
            SetThumbnailLayout(thumbnailMode,false);
            Bind("ThumbnailLayoutButton", OpenThumbnailLayoutMenu);
            workspace.SizeChanged += (s,e)=> Find<Button>("ThumbnailLayoutButton").Visibility=
                workspace.ActualWidth>=670?Visibility.Visible:Visibility.Collapsed;
            Bind("HidePanel", TogglePanelFromButton);
            var sidebarMenu=new ContextMenu();
            AddMenuItem(sidebarMenu,"完全隐藏侧栏",()=>{ SetPanelMode(0);library.SetPref("showSidebar","0");Find<Button>("ShowPanel").Focus(); });
            Find<Button>("HidePanel").ContextMenu=sidebarMenu;
            Bind("ShowPanel", TogglePanelFromButton);
            ConfigureCommands();
            ConfigureFavoriteNotice();
            bool? wasNarrow = null;
            shell.SizeChanged += (s,e) => {
                bool narrow = e.NewSize.Width < 930;
                if (wasNarrow == narrow) return;
                wasNarrow = narrow;
                narrowSidebar = narrow;
                if(sidebarMode==1) sidebar.Width = narrow ? 184 : 246;
                ConfigureSidebarTools(narrow);
                ApplySidebarMode();
                workspace.Margin = narrow ? new Thickness(16,12,5,6) : new Thickness(26,18,10,8);
            };
            bar.SizeChanged += (s,e) => ArrangeHeading();
            photosOnly.IsChecked = library.Pref("photosOnly") == "1";
            Tiles.SetPhotosOnly(gallery, photosOnly.IsChecked == true);
            RoutedEventHandler setCaptions = (s,e) => {
                bool hidden = photosOnly.IsChecked == true;
                Tiles.SetPhotosOnly(gallery, hidden);
                ReportErrors(() => library.SetPref("photosOnly", hidden ? "1" : "0"));
            };

            photosOnly.Checked += setCaptions;
            photosOnly.Unchecked += setCaptions;
            AddDensityChoices(density, false);
            double[] widths = { 140, 194, 265 };
            int saved;
            if (!int.TryParse(library.Pref("galleryDensity"), out saved) || saved < 0 || saved >= widths.Length) saved = 1;
            density.SelectedIndex = saved;
            Tiles.SetTileWidth(gallery, widths[saved]);
            density.SelectionChanged += (s,e) => {
                int index = density.SelectedIndex;
                if (index < 0) return;
                Tiles.SetTileWidth(gallery, widths[index]);
                ReportErrors(() => library.SetPref("galleryDensity", index.ToString()));
            };

            gallery.AddHandler(Button.ClickEvent, new RoutedEventHandler((s,e) => {
                var button = e.OriginalSource as Button;
                if (button?.Name != "QuickHeart" || SelectionActive || !(button.DataContext is Photo photo)) return;
                e.Handled = true;
                ReportErrors(() => FavoriteGallerySelection(new List<Photo> { photo }));
            }));
            Bind("ImageInfo", ToggleImageInfo);
            Bind("InfoClose", ToggleImageInfo);
            Bind("InfoCopy", () => {
                if (Current == null) return;
                Clipboard.SetText(Current.FilePath);
                Find<Button>("InfoCopy").Content = "已复制";
            });
            Bind("InfoReveal", () => { if (Current != null) RevealFile(Current); });
            Bind("ZoomIn", () => ZoomBy(1, 0, 0));
            Bind("ZoomOut", () => ZoomBy(-1, 0, 0));
        }

        internal static readonly string[] ThumbnailLayouts={"完整显示","竖幅优先","填满裁切"};
        void SetThumbnailLayout(int value,bool persist=true) {
            if(value<0 || value>2) value=0;
            Tiles.SetThumbnailLayout(gallery,value);
            var button=Find<Button>("ThumbnailLayoutButton");
            button.ToolTip="缩略图构图 · "+ThumbnailLayouts[value]+"（可在外观设置中调整）";
            AutomationProperties.SetName(button,"缩略图构图："+ThumbnailLayouts[value]);
            if(persist) library.SetPref("thumbnailLayout",value.ToString());
        }
        void OpenThumbnailLayoutMenu() {
            var button=Find<Button>("ThumbnailLayoutButton");
            var menu=new ContextMenu {PlacementTarget=button,Placement=PlacementMode.Bottom};
            for(int i=0;i<ThumbnailLayouts.Length;i++){
                int value=i;
                var item=new MenuItem {Header=ThumbnailLayouts[i],IsCheckable=true,IsChecked=Tiles.GetThumbnailLayout(gallery)==i};
                item.Click+=(s,e)=>ReportErrors(()=>SetThumbnailLayout(value));
                menu.Items.Add(item);
            }
            button.ContextMenu=menu;menu.IsOpen=true;
        }

        static void AddDensityChoices(ListBox list, bool showNames) {
            string[] labels = { "紧凑", "标准", "宽松" };
            for (int i = 0; i < labels.Length; i++) {
                int side = 4 - i;
                var glyph = new UniformGrid { Rows = side, Columns = side, Width = 16, Height = 16, UseLayoutRounding = false };
                for (int j = 0; j < side * side; j++) {
                    var dot = new Border { Margin = new Thickness(.8), CornerRadius = new CornerRadius(i == 0 ? .5 : 1) };
                    dot.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding {
                        Path = new PropertyPath(TextBlock.ForegroundProperty), Source = glyph
                    });
                    glyph.Children.Add(dot);
                }
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(glyph);
                if (showNames) content.Children.Add(new TextBlock { Text = labels[i], Margin = new Thickness(7,0,0,0) });
                var option = new ListBoxItem { Content = content, ToolTip = labels[i] };
                AutomationProperties.SetName(option, labels[i]);
                list.Items.Add(option);
            }
            KeepChoice(list);
        }

        // Ctrl-click on a WPF ListBox can otherwise clear an exclusive preference.
        static void KeepChoice(ListBox list) {
            list.SelectionChanged += (s,e) => {
                if (list.SelectedIndex == -1 && e.RemovedItems.Count == 1) list.SelectedItem = e.RemovedItems[0];
            };
        }

        void ArrangeHeading() {
            var bar = Find<Grid>("TopBar");
            bool compact = SelectionActive && bar.ActualWidth < 760;
            bar.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 1, GridUnitType.Star);
            Find<StackPanel>("PageHeading").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }

        void ConfigureSidebarTools(bool narrow) {
            Theme.SidebarTool(Find<Button>("BrowseFile"),Theme.Photo,narrow?"打开":"打开图片","打开图片","Ctrl+O");
            Theme.SidebarTool(Find<Button>("QuickActions"),CommandIcon,narrow?"命令":"快捷命令","快捷操作","Ctrl+K");
            Theme.SidebarTool(Find<Button>("LibrarySources"),Theme.Folder,narrow?"目录":"扫描目录","扫描目录");
            Theme.SidebarTool(Find<Button>("SettingsButton"),Theme.Gear,narrow?"设置":"图库设置","图库设置");
        }
        void ApplySidebarMode() {
            bool compact=sidebarMode==2;
            foreach(string name in new[]{"BrowseFile","QuickActions","RecentButton","FavoritesButton","LibrarySources","SettingsButton","AlbumFlyout"})
                Theme.SetNavCompact(Find<Button>(name),compact);
            Find<UniformGrid>("ToolDockGrid").Columns=compact?1:2;
            foreach(string name in new[]{"BrandLockup","LibraryHeading","AlbumHeading","AlbumNav"})
                Find<FrameworkElement>(name).Visibility=compact?Visibility.Collapsed:Visibility.Visible;
            var hide=Find<Button>("HidePanel");
            Grid.SetColumn(hide,compact?0:1);
            Grid.SetColumnSpan(hide,compact?2:1);
            hide.HorizontalAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Right;
            hide.ToolTip=compact?"展开侧栏 (Ctrl+B)":"折叠侧栏 (Ctrl+B)";
            AutomationProperties.SetName(hide,compact?"展开侧栏":"折叠侧栏");
            Find<Button>("AlbumFlyout").Visibility=compact?Visibility.Visible:Visibility.Collapsed;
            Find<TextBlock>("Wordmark").Visibility=Visibility.Visible;
            SelectSidebarRail();
        }
        void SelectSidebarRail() {
            Button target=page==Recent?Find<Button>("RecentButton"):page==Favorites?Find<Button>("FavoritesButton"):null;
            bool album=target==null;
            var flyout=Find<Button>("AlbumFlyout");
            Theme.Nav(flyout,Theme.Album,"收藏夹",sidebarMode==2 && album,slide:true);
            Theme.SetNavCompact(flyout,sidebarMode==2);
            if(album && sidebarMode==2) target=flyout;
            else if(album) albumButtons.TryGetValue(page,out target);
            sidebarRail?.Select(page,target);
        }
        void ReconcileAlbums(List<string[]> albums) {
            var ids=new HashSet<string>(albums.Select(a=>a[0]));
            foreach(var id in albumButtons.Keys.Where(x=>!ids.Contains(x)).ToArray()) {
                albumNav.Children.Remove(albumButtons[id]); albumButtons.Remove(id);
            }
            for(int i=0;i<albums.Count;i++) {
                var a=albums[i]; Button button;
                if(!albumButtons.TryGetValue(a[0],out button)) {
                    button=new Button {Margin=new Thickness(0,0,0,3)}; albumButtons[a[0]]=button;
                    button.Click+=(s,e)=>ReportErrors(()=>Navigate(((string[])button.Tag)[0]));
                    button.ContextMenu=new ContextMenu();
                    AddMenuItem(button.ContextMenu,"重命名…",()=>EditAlbum((string[])button.Tag));
                    AddMenuItem(button.ContextMenu,"删除收藏夹…",()=>DeleteAlbum((string[])button.Tag));
                }
                button.Tag=a;
                Theme.Nav(button,Theme.Album,a[1],page==a[0],a[2],slide:true);
                int old=albumNav.Children.IndexOf(button);
                if(old!=i) { if(old>=0)albumNav.Children.RemoveAt(old);albumNav.Children.Insert(i,button); }
                if(old<0 && page!=a[0]) Motion.Fade(button,.82,180);
            }
            ApplySidebarMode();
        }
        void OpenAlbumFlyout() {
            var button=Find<Button>("AlbumFlyout");
            var menu=new ContextMenu {PlacementTarget=button,Placement=PlacementMode.Right};
            foreach(var a in library.Albums()) {
                var item=new MenuItem { Header=a[1]+" · "+a[2],IsCheckable=true,IsChecked=page==a[0] };
                item.Click+=(s,e)=>ReportErrors(()=>Navigate(a[0]));menu.Items.Add(item);
            }
            if(menu.Items.Count>0) menu.Items.Add(new Separator());
            AddMenuItem(menu,"新建收藏夹…",()=>CreateAlbum());
            button.ContextMenu=menu;menu.IsOpen=true;
        }
        void SetPanelMode(int mode,bool animate=true) {
            var sidebar=Find<Border>("Sidebar"); var workspace=Find<Grid>("Workspace");
            double oldWidth=sidebar.Visibility==Visibility.Visible?sidebar.Width:0;
            var scroll=Find<ScrollViewer>("SidebarScroll");
            int previousMode=sidebarMode;
            if(previousMode==1 && mode!=1) expandedSidebarOffset=scroll.VerticalOffset;
            sidebarMode=mode;
            double width=mode==0?0:mode==2?64:narrowSidebar?184:246;
            sidebar.Width=width;
            sidebar.Padding=mode==2?new Thickness(7,15,7,13):new Thickness(11,15,11,13);
            sidebar.Visibility=mode==0?Visibility.Collapsed:Visibility.Visible;
            Find<Button>("ShowPanel").Visibility=mode==0?Visibility.Visible:Visibility.Collapsed;
            ApplySidebarMode();
            if(previousMode!=mode && mode!=0) {
                // ScrollToVerticalOffset is queued by WPF; the latest mode supplies
                // the final offset and no animation completion owns scroll state.
                scroll.ScrollToVerticalOffset(mode==1?expandedSidebarOffset:0);
            }
            if(animate) {
                Motion.Reposition(workspace,oldWidth-width);
                if(mode==1 && previousMode!=1) {
                    // Reveal expanded labels without sliding the icons or their
                    // selection rail out of alignment with the new layout.
                    foreach(string name in new[]{"BrowseFile","QuickActions","RecentButton","FavoritesButton","LibrarySources","SettingsButton"})
                        Theme.PresentNavLabels(Find<Button>(name));
                    foreach(var button in albumButtons.Values) Theme.PresentNavLabels(button);
                }
            }
        }
        // Keyboard and command-palette shortcuts should never steal a search caret
        // or interrupt keyboard browsing. Only a direct sidebar button action owns
        // the toggle's focus. A virtualized tile may be recreated during reflow.
        void TogglePanelFromButton() => TogglePanelCore(true);
        void TogglePanel() => TogglePanelCore(false);
        void TogglePanelCore(bool direct) {
            var previous=Keyboard.FocusedElement as UIElement;
            bool browsing=!direct && gallery.IsKeyboardFocusWithin;
            var focusedPhoto=browsing ? (SelectionActive ? PhotoAt(previous) : gallery.SelectedItem as Photo) : null;
            int mode=sidebarMode==1?2:1;
            SetPanelMode(mode);
            library.SetPref("showSidebar",mode.ToString());
            if(focusedPhoto!=null && gallery.Items.Contains(focusedPhoto)) {
                // Complete one reflow before restoring focus. A detached container
                // can otherwise leave focus outside the gallery before a deferred
                // callback, and a second shortcut can overtake that callback.
                ++galleryScrollVersion;
                gallery.UpdateLayout();
                var tiles=Descendant<Tiles>(gallery);
                int index=gallery.Items.IndexOf(focusedPhoto);
                if(tiles!=null) tiles.RevealIndex(index);
                else gallery.ScrollIntoView(focusedPhoto);
                gallery.UpdateLayout();
                var tile=gallery.ItemContainerGenerator.ContainerFromItem(focusedPhoto) as ListBoxItem;
                if(tile==null || !tile.Focus()) gallery.Focus();
            } else if(browsing) {
                gallery.Focus();
            } else if(direct || previous==null || !previous.IsVisible || !previous.IsEnabled) {
                Find<Button>("HidePanel").Focus();
            }
        }
    }
}
