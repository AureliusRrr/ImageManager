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
        int galleryColumnsBeforeSettings, galleryFirstIndexBeforeSettings;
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
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            KeyboardNavigation.SetTabNavigation(layout, KeyboardNavigationMode.Cycle);
            layout.KeyDown += (s,e) => {
                // Let an open dropdown consume Escape before going back.
                if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
                CloseSettings();
                e.Handled = true;
            };

            var sidebar = new DockPanel { Margin = new Thickness(13,18,13,12) };
            var left = new Border { Child = sidebar, BorderThickness = new Thickness(0,0,1,0) };
            left.SetResourceReference(Border.BackgroundProperty, "Side");
            left.SetResourceReference(Border.BorderBrushProperty, "Edge");
            layout.Children.Add(left);

            var back = new Button { Name = "SettingsBack", Margin = new Thickness(0,0,0,14) };
            Theme.Nav(back, "\uE72B", "返回", false);
            AutomationProperties.SetName(back, "返回上一页");
            back.ToolTip = "返回上一页 (Esc)";
            DockPanel.SetDock(back, Dock.Top); sidebar.Children.Add(back);
            back.Click += (s,e) => CloseSettings();

            var title = new TextBlock { Text = "设置", FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7,0,0,16) };
            Theme.SetHeadingText(title);
            DockPanel.SetDock(title, Dock.Top); sidebar.Children.Add(title);

            var nav = new ListBox { Name = "SettingsNav", Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            nav.Style = (Style)Application.Current.FindResource("SettingsNavigation");
            AutomationProperties.SetName(nav, "设置分类");
            sidebar.Children.Add(nav);
            string[] labels = { "外观", "图库", "备份与恢复", "更新", "关于帧集" };
            string[] symbols = { "\uE790", "\uE8B9", "\uE74E", "\uE72C", "\uE946" };
            string[] details = {
                "调整界面主题、缩略图大小和大图浏览方式。",
                "管理帧集收录图片的位置。",
                "管理收藏和图库设置的本地备份。",
                "设置更新来源，检查新版安装包。",
                "查看当前程序版本和构建信息。"
            };
            for (int i = 0; i < labels.Length; i++) {
                var row = new DockPanel();
                var icon = new TextBlock { Text = symbols[i], Width = 26, FontFamily = new FontFamily("Segoe MDL2 Assets") };
                DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = labels[i] });
                var item = new ListBoxItem { Content = row };
                AutomationProperties.SetName(item, labels[i]);
                nav.Items.Add(item);
            }

            var header = new TextBlock { Name = "SettingsHeading", FontSize = 28, FontWeight = FontWeights.SemiBold };
            Theme.SetHeadingText(header);
            var intro = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,5,0,22) };
            intro.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var body = new ContentControl { Name = "SettingsBody", HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var surface = new StackPanel { Margin = new Thickness(30,23,28,22) };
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
            Theme.ApplyFrame(this, position >= 0);
            var prior = settingsReturnFocus as UIElement;
            settingsReturnFocus = null;
            var selected = gallerySelectionBeforeSettings;
            var previousPage = galleryPageBeforeSettings;
            var previousAnchor = galleryAnchorBeforeSettings;
            var previousOffset = galleryOffsetBeforeSettings;
            var previousTileWidth = galleryTileWidthBeforeSettings;
            var previousColumns = galleryColumnsBeforeSettings;
            var previousFirstIndex = galleryFirstIndexBeforeSettings;
            gallerySelectionBeforeSettings = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (SettingsOpen || closing || restoring) return;
                if (position < 0 && page == previousPage && selected != null &&
                    !selected.SetEquals(gallery.SelectedItems.OfType<Photo>().Select(photo => photo.Id))) {
                    if (SelectionActive) {
                        gallery.UnselectAll();
                        foreach (var photo in photos.Where(photo => selected.Contains(photo.Id))) gallery.SelectedItems.Add(photo);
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
            var card = new Border { Child = content, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16), Margin = new Thickness(0,0,0,10) };
            card.SetResourceReference(Border.BackgroundProperty, "Surface");
            card.SetResourceReference(Border.BorderBrushProperty, "Edge");
            return card;
        }

        bool ShowViewerFilm { get { return library.Pref("viewerFilm", "1") != "0"; } }

        void ApplyAppearance() {
            string choice = library.Pref("appearanceTheme");
            Theme.Apply(choice == "light" ? (bool?)false : choice == "dark" ? (bool?)true : null);
            Theme.ApplyFrame(this, position >= 0 && !SettingsOpen);
        }

        UIElement SettingsAppearance() {
            var panel = new StackPanel();
            string[] choices = { "system", "light", "dark" };
            var appearance = new ComboBox { Name = "AppearanceTheme", Width = 176, HorizontalAlignment = HorizontalAlignment.Left,
                ItemsSource = new[] { "跟随系统", "浅色", "深色" }, SelectedIndex = Math.Max(0, Array.IndexOf(choices, library.Pref("appearanceTheme"))) };
            AutomationProperties.SetName(appearance, "应用主题");
            appearance.SelectionChanged += (s,e) => {
                if (appearance.SelectedIndex < 0) return;
                ReportErrors(() => {
                    library.SetPref("appearanceTheme", choices[appearance.SelectedIndex]);
                    ApplyAppearance();
                });
            };
            panel.Children.Add(SettingsCard("应用主题", "可跟随 Windows，也可固定浅色或深色。启用 Windows 对比度主题时优先使用系统配色。", appearance));

            var galleryDensity = Find<ComboBox>("Density");
            var density = new ComboBox { Name = "AppearanceDensity", Width = 176, HorizontalAlignment = HorizontalAlignment.Left,
                ItemsSource = new[] { "紧凑", "标准", "宽松" }, SelectedIndex = galleryDensity.SelectedIndex };
            AutomationProperties.SetName(density, "图库缩略图大小");
            density.SelectionChanged += (s,e) => { if (density.SelectedIndex >= 0) galleryDensity.SelectedIndex = density.SelectedIndex; };
            panel.Children.Add(SettingsCard("缩略图大小", "紧凑可显示更多图片；宽松更适合快速挑图。", density));

            var strip = new CheckBox { Name = "AppearanceFilm", Content = "显示底部缩略图条", IsChecked = ShowViewerFilm };
            RoutedEventHandler filmChanged = (s,e) => ReportErrors(() => {
                library.SetPref("viewerFilm", strip.IsChecked == true ? "1" : "0");
                film.Visibility = !fullscreenViewer && ShowViewerFilm ? Visibility.Visible : Visibility.Collapsed;
            });
            strip.Checked += filmChanged; strip.Unchecked += filmChanged;
            panel.Children.Add(SettingsCard("大图浏览", "隐藏缩略图条可留出更多画面；仍可用左右箭头切图。", strip));
            return panel;
        }
    }
}
