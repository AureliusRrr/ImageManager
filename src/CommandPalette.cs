using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        sealed class QuickAction {
            public string Name { get; private set; }
            public string Hint { get; private set; }
            public Geometry Shape { get; private set; }
            internal readonly Action Invoke;
            internal QuickAction(string icon, string name, string hint, Action invoke) {
                Name = name;
                Hint = hint;
                Shape = Geometry.Parse(icon);
                Shape.Freeze();
                Invoke = invoke;
            }
        }

        const string CommandIcon = "M4,3 H16 Q18,3 18,5 V15 Q18,17 16,17 H4 Q2,17 2,15 V5 Q2,3 4,3 Z M5.5,7 L8.5,10 L5.5,13 M10.5,13 H14.5";
        Grid commandPanel;
        ListBox commandList;
        TextBox commandQuery;
        IInputElement priorFocus;
        List<QuickAction> actions;
        bool CommandsOpen { get { return commandPanel != null && commandPanel.Visibility == Visibility.Visible; } }

        void ConfigureCommands() {
            commandPanel = Find<Grid>("CommandPanel");
            commandList = Find<ListBox>("CommandList");
            commandQuery = Find<TextBox>("CommandQuery");
            Bind("QuickActions", OpenCommands);
            Bind("CommandClose", CloseCommands);
            commandPanel.MouseLeftButtonDown += (s,e) => {
                if (e.OriginalSource == commandPanel) { e.Handled = true; CloseCommands(); }
            };
            commandQuery.TextChanged += (s,e) => FilterCommands();
            commandList.PreviewMouseLeftButtonUp += (s,e) => {
                var row = ItemsControl.ContainerFromElement(commandList, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (row?.DataContext is QuickAction action) {
                    e.Handled = true;
                    RunAction(action);
                }
            };
        }

        void OpenCommands() {
            if (position >= 0 || !CanOpenImage || exportingFiles) return;
            var only = Find<CheckBox>("PhotosOnly");
            bool hasSidebar = sidebarMode==1;
            actions = new List<QuickAction> {
                new QuickAction(Theme.Photo, "打开图片", "Ctrl+O", OpenImage),
                new QuickAction("M14.5,8.5 A6,6 0 1 1 2.5,8.5 A6,6 0 1 1 14.5,8.5 M13,13 L18,18",
                    "搜索图片", "Ctrl+F", () => { searchBox.Focus(); searchBox.SelectAll(); }),
                new QuickAction(Theme.Clock, "最近添加", "图库", () => Navigate(Recent)),
                new QuickAction(Theme.Heart, "我的收藏", "图库", () => Navigate(Favorites)),
                new QuickAction("M6,6 H17 V17 H6Z M3,14 V3 H14", "查找重复图片", "当前范围", () => {
                    if (filterFiles.SelectedIndex == (int)FileAvailability.Duplicates) RefreshGallery(CurrentAnchor());
                    else filterFiles.SelectedIndex = (int)FileAvailability.Duplicates;
                }),
                new QuickAction(Theme.Album, "新建收藏夹", "", CreateAlbum),
                new QuickAction(Theme.Folder, "管理扫描目录", "设置", () => OpenSettingsAt(1)),
                new QuickAction(Theme.Photo, only.IsChecked == true ? "显示文件信息" : "仅显示图片", "视图",
                    () => only.IsChecked = only.IsChecked != true),
                new QuickAction("M2,3 H18 V17 H2Z M8,3 V17", hasSidebar ? "收起侧栏" : "展开侧栏", "Ctrl+B", TogglePanel),
                new QuickAction(Theme.Gear, "图库设置", "", OpenSettings)
            };
            foreach (var album in library.Albums())
                actions.Add(new QuickAction(Theme.Album, album[1], "收藏夹", () => Navigate(album[0])));
            priorFocus = Keyboard.FocusedElement;
            FilterCommands();
            commandPanel.Visibility = Visibility.Visible;
            Motion.Present(Find<Border>("CommandSurface"),10);
            // Keep the underlying gallery painted in its active theme. Keyboard navigation
            // cycles within the overlay and HandleKeys routes shortcuts here while open.
            Find<Grid>("LibraryPage").IsHitTestVisible = false;
            commandQuery.Focus();
        }

        void FilterCommands() {
            if (actions == null) return;
            string query = commandQuery.Text.Trim();
            commandList.ItemsSource = actions.Where(a => a.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                a.Hint.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            bool any = commandList.Items.Count > 0;
            Find<TextBlock>("CommandEmpty").Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (any) {
                commandList.SelectedIndex = 0;
                commandList.ScrollIntoView(commandList.SelectedItem);
            }
        }

        void CloseCommands() {
            commandPanel.Visibility = Visibility.Collapsed;
            Find<Grid>("LibraryPage").IsHitTestVisible = true;
            actions = null;
            commandList.ItemsSource = null;
            commandQuery.Clear();
            if (priorFocus == null || !priorFocus.Focus()) gallery.Focus();
            priorFocus = null;
        }

        void RunAction(QuickAction action) {
            CloseCommands();
            ReportErrors(action.Invoke);
        }

        void HandleCommandKey(KeyEventArgs e) {
            if (e.Key == Key.Escape || (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)) {
                if (!e.IsRepeat) CloseCommands();
            } else if (e.Key == Key.Enter && !Find<Button>("CommandClose").IsKeyboardFocused) {
                if (!e.IsRepeat && commandList.SelectedItem is QuickAction action) RunAction(action);
            } else if (e.Key == Key.Down || e.Key == Key.Up) {
                int count = commandList.Items.Count;
                if (count > 0) {
                    commandList.SelectedIndex = (commandList.SelectedIndex + (e.Key == Key.Down ? 1 : -1) + count) % count;
                    commandList.ScrollIntoView(commandList.SelectedItem);
                }
            } else return;
            e.Handled = true;
        }
    }
}
