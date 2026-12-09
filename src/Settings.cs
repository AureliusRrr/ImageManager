using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        void OpenSettings() { OpenSettingsAt(0); }

        void OpenSettingsAt(int firstPage) {
            var layout = new Grid { Name = "SettingsLayout" };
            layout.SetResourceReference(Panel.BackgroundProperty, "Base");
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            var dlg = Dialog("图库设置", layout, 820);
            dlg.SizeToContent = SizeToContent.Manual;
            dlg.Height = 570; dlg.MinHeight = 420; dlg.MinWidth = 620; dlg.ResizeMode = ResizeMode.CanResize;
            dlg.SetResourceReference(BackgroundProperty, "Base");
            dlg.SetResourceReference(ForegroundProperty, "Ink");

            var sidebar = new DockPanel { Margin = new Thickness(13,18,13,12) };
            var left = new Border { Child = sidebar, BorderThickness = new Thickness(0,0,1,0) };
            left.SetResourceReference(Border.BackgroundProperty, "Side");
            left.SetResourceReference(Border.BorderBrushProperty, "Edge");
            layout.Children.Add(left);

            var title = new TextBlock { Text = "设置", FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7,0,0,22) };
            DockPanel.SetDock(title, Dock.Top); sidebar.Children.Add(title);
            var close = new Button { Content = "完成", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            DockPanel.SetDock(close, Dock.Bottom); sidebar.Children.Add(close);
            close.Click += (s,e) => dlg.Close();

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
            var intro = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,5,0,22) };
            intro.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var body = new ContentControl { Name = "SettingsBody", HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var surface = new StackPanel { Margin = new Thickness(30,23,28,22) };
            surface.Children.Add(header); surface.Children.Add(intro); surface.Children.Add(body);
            var scroller = new ScrollViewer { Content = surface, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetColumn(scroller, 1); layout.Children.Add(scroller);
            Func<UIElement>[] pages = {
                () => SettingsAppearance(dlg), () => SettingsLibrary(dlg), () => SettingsBackup(dlg),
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
            dlg.ShowDialog();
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
            Theme.ApplyFrame(this, position >= 0);
        }

        UIElement SettingsAppearance(Window dlg) {
            var panel = new StackPanel();
            string[] choices = { "system", "light", "dark" };
            var appearance = new ComboBox { Name = "AppearanceTheme", Width = 176, HorizontalAlignment = HorizontalAlignment.Left,
                ItemsSource = new[] { "跟随系统", "浅色", "深色" }, SelectedIndex = Math.Max(0, Array.IndexOf(choices, library.Pref("appearanceTheme"))) };
            AutomationProperties.SetName(appearance, "应用主题");
            appearance.SelectionChanged += (s,e) => {
                if (appearance.SelectedIndex < 0) return;
                ReportErrors(() => {
                    library.SetPref("appearanceTheme", choices[appearance.SelectedIndex]);
                    ApplyAppearance(); Theme.ApplyFrame(dlg);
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
                film.Visibility = ShowViewerFilm ? Visibility.Visible : Visibility.Collapsed;
            });
            strip.Checked += filmChanged; strip.Unchecked += filmChanged;
            panel.Children.Add(SettingsCard("大图浏览", "隐藏缩略图条可留出更多画面；仍可用左右箭头切图。", strip));
            return panel;
        }
    }
}
