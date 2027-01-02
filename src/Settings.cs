using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        ListBox settingsNav;
        IInputElement settingsReturnFocus;
        Visibility galleryBeforeSettings, viewerBeforeSettings;
        HashSet<string> gallerySelectionBeforeSettings;
        string galleryPageBeforeSettings, galleryAnchorBeforeSettings;
        double? galleryOffsetBeforeSettings;
        double galleryTileWidthBeforeSettings;
        bool galleryPhotosOnlyBeforeSettings;
        int galleryColumnsBeforeSettings, galleryFirstIndexBeforeSettings, galleryLayoutBeforeSettings;
        bool SettingsOpen { get { return settingsNav != null; } }

        void OpenSettings() { OpenSettingsAt(0); }

        void OpenSettingsAt(int firstPage) {
            if (closing || restoring || batchActive) return;
            if (SettingsOpen) {
                settingsNav.SelectedIndex = firstPage;
                return;
            }
            var layout = new Grid { Name = "SettingsLayout" };
            layout.SetResourceReference(Panel.BackgroundProperty, "Base");
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(218) });
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            KeyboardNavigation.SetTabNavigation(layout, KeyboardNavigationMode.Cycle);
            layout.KeyDown += (s,e) => {
                // Let an open dropdown consume Escape before going back.
                if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
                CloseSettings();
                e.Handled = true;
            };

            layout.SizeChanged += (s,e) => {
                if (e.WidthChanged) layout.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 930 ? 168 : 218);
            };
            var sidebar = new DockPanel { Margin = new Thickness(10,13,10,12) };
            var left = new Border { Child = sidebar, BorderThickness = new Thickness(0,0,1,0) };
            left.SetResourceReference(Border.BackgroundProperty, "Side");
            left.SetResourceReference(Border.BorderBrushProperty, "Edge");
            layout.Children.Add(left);

            var back = new Button { Name = "SettingsBack", Margin = new Thickness(0,0,0,14) };
            Theme.Nav(back, Theme.Back, "返回", false);
            AutomationProperties.SetName(back, "返回上一页");
            back.ToolTip = "返回上一页 (Esc)";
            DockPanel.SetDock(back, Dock.Top); sidebar.Children.Add(back);
            back.Click += (s,e) => CloseSettings();

            var title = new TextBlock { Text = "设置", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12,4,0,12) };
            Theme.SetHeadingText(title);
            DockPanel.SetDock(title, Dock.Top); sidebar.Children.Add(title);

            var nav = new ListBox { Name = "SettingsNav", Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            nav.Style = (Style)Application.Current.FindResource("SlidingSettingsNavigation");
            AutomationProperties.SetName(nav, "设置分类");
            sidebar.Children.Add(nav);
            string[] labels = { "外观", "图库", "备份与恢复", "更新", "关于帧集" };
            string[] symbols = {
                "M10,2 A8,8 0 1 1 9.99,2 M10,2 A8,8 0 0 0 10,18 Z M10,2 V18 M7,6 V14 M4.5,9 V11",
                Theme.Folder,
                "M3,9 A7.2,7.2 0 1 1 4,14 M3,4.5 V9 H7.5 M10,5.8 V10 L13,12",
                "M3,9 A7,7 0 0 1 15,5 L17,7 M17,3 V7 H13 M17,11 A7,7 0 0 1 5,15 L3,13 M3,17 V13 H7",
                "M10,2 A8,8 0 1 1 9.99,2 M10,9 V14 M10,5.8 V6.1"
            };
            string[] details = {
                "调整界面主题、缩略图大小和大图浏览方式。",
                "管理帧集收录图片的位置。",
                "管理收藏和图库设置的本地备份。",
                "设置更新来源，检查新版安装包。",
                "查看当前程序版本和构建信息。"
            };
            for (int i = 0; i < labels.Length; i++) {
                var row = new DockPanel();
                var icon = Theme.Icon(symbols[i]);
                icon.Margin = new Thickness(0,0,10,0);
                DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = labels[i], FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                var item = new ListBoxItem { Content = row };
                AutomationProperties.SetName(item, labels[i]);
                nav.Items.Add(item);
            }

            var header = new TextBlock { Name = "SettingsHeading", FontSize = 24, FontWeight = FontWeights.SemiBold };
            Theme.SetHeadingText(header);
            var intro = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,30) };
            intro.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var body = new ContentControl { Name = "SettingsBody", HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var surface = new StackPanel { Margin = new Thickness(26,29,26,26), MaxWidth = 810 };
            surface.Children.Add(header); surface.Children.Add(intro); surface.Children.Add(body);
            var scroller = new ScrollViewer { Content = surface, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetColumn(scroller, 1); layout.Children.Add(scroller);
            Func<UIElement>[] pages = {
                SettingsAppearance, SettingsLibrary, SettingsBackup,
                SettingsUpdates, () => SettingsAbout(() => nav.SelectedIndex = 3)
            };
            var cached = new UIElement[pages.Length];
            nav.SelectionChanged += (s,e) => {
                int selected = nav.SelectedIndex;
                if (selected < 0) return;
                header.Text = labels[selected]; intro.Text = details[selected];
                body.Content = cached[selected] ?? (cached[selected] = pages[selected]());
                scroller.ScrollToTop();
                if (surface.IsVisible) Motion.Present(surface, 7);
            };
            nav.SelectedIndex = firstPage;
            var host = Find<ContentControl>("SettingsHost");
            var libraryPage = Find<Grid>("LibraryPage");
            var viewerPage = Find<Grid>("ViewerPage");
            settingsReturnFocus = Keyboard.FocusedElement;
            var tiles = Descendant<Tiles>(gallery);
            galleryOffsetBeforeSettings = tiles?.VerticalOffset;
            galleryColumnsBeforeSettings = tiles?.ColumnCount ?? 0;
            galleryFirstIndexBeforeSettings = tiles?.FirstIndex ?? -1;
            galleryTileWidthBeforeSettings = Tiles.GetTileWidth(gallery);
            galleryLayoutBeforeSettings = Tiles.GetThumbnailLayout(gallery);
            galleryPhotosOnlyBeforeSettings = Tiles.GetPhotosOnly(gallery);
            gallerySelectionBeforeSettings = new HashSet<string>(gallery.SelectedItems.OfType<Photo>().Select(photo => photo.Id));
            galleryAnchorBeforeSettings = CurrentAnchor();
            galleryPageBeforeSettings = page;
            galleryBeforeSettings = libraryPage.Visibility;
            viewerBeforeSettings = viewerPage.Visibility;
            settingsNav = nav;
            // Keep the gallery arranged, with the same viewport and selected items.
            // Hidden (rather than collapsed or removed) also takes it out of hit testing.
            libraryPage.Visibility = Visibility.Hidden;
            if (viewerBeforeSettings == Visibility.Visible) viewerPage.Visibility = Visibility.Hidden;
            ShowDropHint(false);
            host.Content = layout;
            host.Visibility = Visibility.Visible;
            Motion.Present(host, 9);
            Theme.ApplyFrame(this);
            back.Focus();
        }

        void CloseSettings() {
            if (!SettingsOpen || restoring || closing) return;
            var host = Find<ContentControl>("SettingsHost");
            host.Visibility = Visibility.Collapsed;
            host.Content = null;
            settingsNav = null;
            Find<Grid>("LibraryPage").Visibility = galleryBeforeSettings;
            Find<Grid>("ViewerPage").Visibility = viewerBeforeSettings;
            Motion.Present(position >= 0 ? Find<Grid>("ViewerPage") : Find<Grid>("LibraryPage"), 5);
            Theme.ApplyFrame(this, position >= 0);
            var prior = settingsReturnFocus as UIElement;
            settingsReturnFocus = null;
            var selected = gallerySelectionBeforeSettings;
            var previousPage = galleryPageBeforeSettings;
            var previousAnchor = galleryAnchorBeforeSettings;
            var previousOffset = galleryOffsetBeforeSettings;
            var previousTileWidth = galleryTileWidthBeforeSettings;
            var previousPhotosOnly = galleryPhotosOnlyBeforeSettings;
            var previousColumns = galleryColumnsBeforeSettings;
            var previousLayout = galleryLayoutBeforeSettings;
            var previousFirstIndex = galleryFirstIndexBeforeSettings;
            gallerySelectionBeforeSettings = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (SettingsOpen || closing || restoring) return;
                if (position < 0 && page == previousPage && selected != null &&
                    !selected.SetEquals(gallery.SelectedItems.OfType<Photo>().Select(photo => photo.Id))) {
                    if (SelectionActive) {
                        gallery.SelectPhotos(photos.Where(photo => selected.Contains(photo.Id)));
                    } else {
                        gallery.SelectedItem = photos.FirstOrDefault(photo => selected.Contains(photo.Id));
                    }
                }
                if (prior == null || !prior.IsVisible || !prior.IsEnabled || !prior.Focus()) {
                    if (position >= 0) stage.Focus();
                    else Find<Button>("SettingsButton").Focus();
                }
                // Focus and an in-flight refresh can request an automatic scroll, so
                // apply the saved viewport after the gallery has been laid out again.
                if (position < 0 && page == previousPage && previousOffset.HasValue) {
                    var tiles = Descendant<Tiles>(gallery);
                    if (tiles == null) return;
                    int index = photos.FindIndex(photo => photo.Id == previousAnchor);
                    if (tiles.ColumnCount == previousColumns && Tiles.GetTileWidth(gallery) == previousTileWidth &&
                        Tiles.GetThumbnailLayout(gallery) == previousLayout && Tiles.GetPhotosOnly(gallery) == previousPhotosOnly &&
                        (index < 0 || index == previousFirstIndex))
                        tiles.SetVerticalOffset(previousOffset.Value);
                    else if (index >= 0) tiles.AlignIndex(index);
                }
            }));
        }

        static Border SettingsCard(string title, string description, UIElement controls) {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold });
            var details = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,12) };
            details.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            content.Children.Add(details); content.Children.Add(controls);
            var card = new Border { Child = content, BorderThickness = new Thickness(0,1,0,0),
                Padding = new Thickness(0,20,0,14), Margin = new Thickness(0,0,0,10) };
            card.SetResourceReference(Border.BackgroundProperty, "Base");
            card.SetResourceReference(Border.BorderBrushProperty, "Edge");
            return card;
        }

        bool ShowViewerFilm { get { return library.Pref("viewerFilm", "1") != "0"; } }

        void ApplyAppearance() {
            Motion.UserEnabled = library.Pref("uiMotion","1") != "0";
            string choice = library.Pref("appearanceTheme");
            Theme.Apply(choice == "light" ? (bool?)false : choice == "dark" ? (bool?)true : null);
            Theme.ApplyFrame(this, position >= 0 && !SettingsOpen);
        }

        static FrameworkElement AppearanceRow(string title, string detail, FrameworkElement control) {
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,18,0) };
            label.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold });
            var hint = new TextBlock { Text = detail, FontSize = 13, Margin = new Thickness(0,5,0,0), TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            label.Children.Add(hint);
            control.VerticalAlignment = VerticalAlignment.Center;
            control.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(control, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(control);
            row.Children.Add(label);
            var separator = new Border { Child = row, Padding = new Thickness(0,19,0,19), BorderThickness = new Thickness(0,1,0,0) };
            separator.SetResourceReference(Border.BorderBrushProperty, "Edge");
            return separator;
        }

        static FrameworkElement ThemePreview(int mode, string name) {
            var item = new StackPanel { Margin = new Thickness(6,7,6,5), Width = 90 };
            // The miniature depicts the sidebar, header and photo grid, with split colors for system mode.
            var preview = new Grid { Height = 54, ClipToBounds = true };
            for (int i = 0; i < 2; i++) {
                bool dark = i == 1;
                if ((mode == 1 && dark) || (mode == 2 && !dark)) continue;
                var sample = new Grid { Background = dark ? Brushes.Black : Brushes.White };
                var shade = dark ? Brushes.DimGray : Brushes.LightGray;
                var ink = dark ? Brushes.White : Brushes.Black;
                sample.Children.Add(new Border { Width = 22, HorizontalAlignment = HorizontalAlignment.Left, Background = shade, Opacity = .5 });
                sample.Children.Add(new Border { Background = ink, Width = 9, Height = 3, CornerRadius = new CornerRadius(1.5),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6,8,0,0) });
                sample.Children.Add(new Border { Background = ink, Width = 25, Height = 3, CornerRadius = new CornerRadius(1.5),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(28,8,0,0) });
                var cells = new UniformGrid { Rows = 2, Columns = 3, Margin = new Thickness(26,15,4,4) };
                for (int k = 0; k < 6; k++) cells.Children.Add(new Border { Background = shade,
                    Margin = new Thickness(1.5), CornerRadius = new CornerRadius(2), Opacity = k % 3 == 1 ? .52 : .85 });
                sample.Children.Add(cells);
                if (mode == 0) sample.Clip = Geometry.Parse(dark ? "M56,0 H90 V54 H34Z" : "M0,0 H56 L34,54 H0Z");
                preview.Children.Add(sample);
            }
            preview.Clip = new RectangleGeometry(new Rect(0,0,90,54), 6, 6);
            item.Children.Add(preview);
            item.Children.Add(new TextBlock { Text = name, FontSize = 13, Margin = new Thickness(0,7,0,0),
                HorizontalAlignment = HorizontalAlignment.Center });
            return item;
        }

        UIElement SettingsAppearance() {
            var panel = new StackPanel();
            string[] choices = { "system", "light", "dark" };
            string[] labels = { "跟随系统", "浅色", "深色" };
            var appearance = new ListBox { Name = "AppearanceTheme", HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0,12,0,22), Style = (Style)Application.Current.FindResource("Segments") };
            AutomationProperties.SetName(appearance, "应用主题");
            for (int index = 0; index < labels.Length; index++) {
                var option = new ListBoxItem { Content = ThemePreview(index, labels[index]) };
                AutomationProperties.SetName(option, labels[index]);
                appearance.Items.Add(option);
            }
            appearance.SelectedIndex = Math.Max(0, Array.IndexOf(choices, library.Pref("appearanceTheme")));
            KeepChoice(appearance);
            appearance.SelectionChanged += (s,e) => {
                if (appearance.SelectedIndex < 0) return;
                ReportErrors(() => {
                    library.SetPref("appearanceTheme", choices[appearance.SelectedIndex]);
                    ApplyAppearance();
                });
            };
            panel.Children.Add(new TextBlock { Text = "应用主题", FontSize = 14, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(appearance);

            var galleryDensity = Find<ListBox>("Density");
            var density = new ListBox { Name = "AppearanceDensity", Width = 224, Style = (Style)Application.Current.FindResource("Segments") };
            AddDensityChoices(density, true);
            density.SelectedIndex = galleryDensity.SelectedIndex;
            AutomationProperties.SetName(density, "图库缩略图大小");
            density.SelectionChanged += (s,e) => { if (density.SelectedIndex >= 0) galleryDensity.SelectedIndex = density.SelectedIndex; };
            panel.Children.Add(AppearanceRow("缩略图大小", "调整每行显示的图片数量。", density));
            var thumbnailLayout = new ListBox { Name = "AppearanceThumbnailLayout", Width=224, Style=(Style)Application.Current.FindResource("Segments") };
            foreach(var label in ThumbnailLayouts) {
                var entry=new ListBoxItem {Content=label};
                AutomationProperties.SetName(entry,label);thumbnailLayout.Items.Add(entry);
            }
            thumbnailLayout.SelectedIndex=Tiles.GetThumbnailLayout(gallery);
            KeepChoice(thumbnailLayout);
            thumbnailLayout.SelectionChanged+=(s,e)=>{if(thumbnailLayout.SelectedIndex>=0)ReportErrors(()=>SetThumbnailLayout(thumbnailLayout.SelectedIndex));};
            AutomationProperties.SetName(thumbnailLayout,"缩略图构图");
            panel.Children.Add(AppearanceRow("缩略图构图", "完整显示默认不裁切，竖幅优先增加高度；填满裁切保留紧凑模式。", thumbnailLayout));
            var animations = new CheckBox {Name="AppearanceMotion",IsChecked=Motion.UserEnabled,Style=(Style)Application.Current.FindResource("PreferenceSwitch")};
            AutomationProperties.SetName(animations,"界面动效");
            RoutedEventHandler motionChanged=(s,e)=>ReportErrors(()=>{
                Motion.UserEnabled=animations.IsChecked==true;
                library.SetPref("uiMotion",Motion.UserEnabled?"1":"0");
            });
            animations.Checked+=motionChanged;animations.Unchecked+=motionChanged;
            panel.Children.Add(AppearanceRow("界面动效","平滑切换选项、页面和菜单；系统关闭动画时自动禁用。",animations));


            var only = Find<CheckBox>("PhotosOnly");
            var captions = new CheckBox { Name = "AppearanceCaptions", IsChecked = only.IsChecked != true,
                Style = (Style)Application.Current.FindResource("PreferenceSwitch") };
            AutomationProperties.SetName(captions, "显示文件信息");
            RoutedEventHandler toggleCaptions = (s,e) => only.IsChecked = captions.IsChecked != true;
            captions.Checked += toggleCaptions;
            captions.Unchecked += toggleCaptions;
            panel.Children.Add(AppearanceRow("显示文件信息", "在图片下方显示文件名和大小。", captions));

            var strip = new CheckBox { Name = "AppearanceFilm", IsChecked = ShowViewerFilm,
                Style = (Style)Application.Current.FindResource("PreferenceSwitch") };
            AutomationProperties.SetName(strip, "底部缩略图条");
            RoutedEventHandler filmChanged = (s,e) => ReportErrors(() => {
                library.SetPref("viewerFilm", strip.IsChecked == true ? "1" : "0");
                film.Visibility = !fullscreenViewer && ShowViewerFilm ? Visibility.Visible : Visibility.Collapsed;
            });
            strip.Checked += filmChanged; strip.Unchecked += filmChanged;
            panel.Children.Add(AppearanceRow("底部缩略图条", "在大图下方预览和切换相邻图片。", strip));
            return panel;
        }

    }
}
