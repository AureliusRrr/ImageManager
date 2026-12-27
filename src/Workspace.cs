using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using System.Windows.Media;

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

            Theme.Nav(Find<Button>("LibrarySources"), Theme.Folder, "扫描目录", false);
            Theme.Nav(Find<Button>("SettingsButton"), Theme.Gear, "图库设置", false);
            Bind("LibrarySources", () => OpenSettingsAt(1));
            SetPanelVisible(library.Pref("showSidebar", "1") != "0");
            int thumbnailMode;
            if (!int.TryParse(library.Pref("thumbnailLayout","0"),out thumbnailMode) || thumbnailMode<0 || thumbnailMode>2) thumbnailMode=0;
            SetThumbnailLayout(thumbnailMode,false);
            Bind("ThumbnailLayoutButton", OpenThumbnailLayoutMenu);
            workspace.SizeChanged += (s,e)=> Find<Button>("ThumbnailLayoutButton").Visibility=
                workspace.ActualWidth>=670?Visibility.Visible:Visibility.Collapsed;
            Bind("HidePanel", () => TogglePanel());
            Bind("ShowPanel", () => TogglePanel());
            ConfigureCommands();
            ConfigureFavoriteNotice();
            bool? wasNarrow = null;
            shell.SizeChanged += (s,e) => {
                bool narrow = e.NewSize.Width < 930;
                if (wasNarrow == narrow) return;
                wasNarrow = narrow;
                var commands = Find<Button>("QuickActions");
                Theme.Nav(commands, CommandIcon, "快捷操作", false, narrow ? null : "Ctrl+K");
                commands.ToolTip = "快捷操作 (Ctrl+K)";
                sidebar.Width = narrow ? 168 : 218;
                var open = Find<Button>("BrowseFile");
                Theme.Nav(open, Theme.Photo, "打开图片", false, narrow ? null : "Ctrl+O");
                open.ToolTip = "打开图片 (Ctrl+O)";
                Find<TextBlock>("Wordmark").Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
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

        void SetPanelVisible(bool visible) {
            Find<Border>("Sidebar").Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("ShowPanel").Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        }

        void TogglePanel() {
            bool show = Find<Border>("Sidebar").Visibility != Visibility.Visible;
            SetPanelVisible(show);
            Find<Button>(show ? "HidePanel" : "ShowPanel").Focus();
            library.SetPref("showSidebar", show ? "1" : "0");
        }
    }
}
