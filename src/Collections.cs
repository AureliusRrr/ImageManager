using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        void AddMenuItem(ItemsControl menu, string title, Action action) {
            var item = new MenuItem { Header = title };
            item.Click += (s, e) => ReportErrors(action);
            menu.Items.Add(item);
        }

        void RevealFile(Photo photo) {
            if (!File.Exists(photo.FilePath)) throw new FileNotFoundException("找不到原文件。", photo.FilePath);
            revealPath(photo.FilePath);
        }

        static void RevealInExplorer(string path) {
            using (Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                "/select,\"" + path + "\"") { UseShellExecute = false })) { }
        }

        void OpenGalleryMenu(FrameworkElement owner, PlacementMode placement) {
            var selected = gallery.SelectedItems.Cast<Photo>().ToList();
            if (selected.Count == 0) return;
            var menu = new ContextMenu { PlacementTarget = owner, Placement = placement };
            var ids = selected.Select(p => p.Id).ToArray();
            if (selected.Count == 1) {
                var photo = selected[0];
                if (!SelectionActive) AddMenuItem(menu, "打开大图", () => OpenGalleryPhoto(photo));
                AddMenuItem(menu, "复制文件路径", () => Clipboard.SetText(photo.FilePath));
                if (!photo.Missing) AddMenuItem(menu, "在资源管理器中显示", () => RevealFile(photo));
                menu.Items.Add(new Separator());
            }
            bool add = selected.Any(p => !p.Favorite);
            AddMenuItem(menu, add ? "加入收藏" : "取消收藏", () => FavoriteGallerySelection(selected));
            AddMenuItem(menu, "加入收藏夹…", () => ChooseAlbums(ids));
            if (page != Recent && page != Favorites) AddMenuItem(menu, "从此收藏夹移除", () => {
                library.Group(page, ids, false);
                RefreshGallery(CurrentAnchor());
            });
            AddFileActions(menu, selected);
            menu.IsOpen = true;
        }

        readonly System.Windows.Threading.DispatcherTimer favoriteTimeout =
            new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        Library.FavoriteChange lastFavorite;

        void ConfigureFavoriteNotice() {
            var notice = Find<Border>("FavoriteNotice");
            Bind("UndoFavorite", UndoLastFavorite);
            favoriteTimeout.Tick += (s,e) => {
                if (!notice.IsMouseOver && !notice.IsKeyboardFocusWithin) DismissFavoriteNotice();
            };
            Find<Grid>("LibraryPage").IsVisibleChanged += (s,e) => {
                if (!(bool)e.NewValue) DismissFavoriteNotice();
            };
            Closed += (s,e) => favoriteTimeout.Stop();
        }

        void DismissFavoriteNotice() {
            favoriteTimeout.Stop();
            lastFavorite = null;
            Find<Border>("FavoriteNotice").Visibility = Visibility.Collapsed;
        }

        void ShowFavoriteNotice(string message, Library.FavoriteChange change = null) {
            lastFavorite = change;
            Find<TextBlock>("FavoriteMessage").Text = message;
            Find<Button>("UndoFavorite").Visibility = change == null ? Visibility.Collapsed : Visibility.Visible;
            var notice=Find<Border>("FavoriteNotice");
            notice.Visibility = Visibility.Visible;
            Motion.Present(notice,7);
            favoriteTimeout.Stop();
            favoriteTimeout.Start();
        }

        void FavoriteGallerySelection(List<Photo> selected) {
            if (selected.Count == 0) return;
            bool add = selected.Any(p => !p.Favorite);
            var change = library.Favorite(selected.Select(p => p.Id), add);
            RefreshGallery(CurrentAnchor());
            if (change.Albums.Count == 0) { DismissFavoriteNotice(); return; }
            string count = change.Albums.Count > 1 ? " · " + change.Albums.Count + " 张" : "";
            ShowFavoriteNotice((add ? "已加入我的收藏" : "已取消收藏") + count, change);
        }

        void UndoLastFavorite() {
            if (lastFavorite == null || batchActive || restoring) return;
            bool applied = library.UndoFavorite(lastFavorite);
            if (Find<Button>("UndoFavorite").IsKeyboardFocused) gallery.Focus();
            // The gallery can identify the restored anchor until the notice is cleared.
            try { RefreshGallery(CurrentAnchor()); }
            finally { DismissFavoriteNotice(); }
            if (!applied) ShowFavoriteNotice("收藏状态已变化，无法撤销");
        }
        void CreateAlbum() { EditAlbum(null); }

        string EditAlbum(string[] album) {
            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock { Text = "收藏夹名称" });
            var name = new TextBox { Text = album == null ? "" : album[1], Margin = new Thickness(0, 8, 0, 17), MaxLength = 60, Padding = new Thickness(6) };
            panel.Children.Add(name);
            var dlg = Dialog(album == null ? "新建收藏夹" : "重命名收藏夹", panel, 385);
            string result = null;
            DialogActions(panel, album == null ? "创建" : "保存", () => {
                string value = name.Text.Trim();
                if (value.Length == 0 || library.Albums().Any(a => (album == null || a[0] != album[0]) && string.Equals(value, a[1], StringComparison.OrdinalIgnoreCase))) {
                    MessageBox.Show(dlg, "请输入一个尚未使用的名称。", "收藏夹"); name.Focus(); return;
                }
                if (album == null) result = library.AddAlbum(value);
                else { library.RenameAlbum(album[0], value); result = album[0]; }
                dlg.DialogResult = true;
            });
            dlg.Loaded += (s, e) => { name.Focus(); name.SelectAll(); };
            if (dlg.ShowDialog() == true) RefreshGallery(CurrentAnchor());
            return result;
        }

        void DeleteAlbum(string[] album) {
            if (MessageBox.Show(this, "删除「" + album[1] + "」？其中的图片仍会保留在图库中。", "删除收藏夹",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            library.DeleteAlbum(album[0]);
            if (page == album[0]) Navigate(Favorites); else RefreshGallery(CurrentAnchor());
        }

        void ChooseAlbums(string[] ids) {
            var albums = library.Albums();
            if (albums.Count == 0) {
                var created = EditAlbum(null);
                if (created != null) {
                    library.GroupMany(new[] { created }, ids);
                    RefreshGallery(CurrentAnchor());
                }
                return;
            }
            var pane = new StackPanel { Margin = new Thickness(20) };
            pane.Children.Add(new TextBlock { Text = "选择要加入的收藏夹。可以同时选择多个。", Margin = new Thickness(0, 0, 0, 10) });
            var boxPane = new StackPanel();
            var boxes = new List<CheckBox>();
            foreach (var album in albums) {
                var box = new CheckBox { Content = album[1], Tag = album[0], Margin = new Thickness(0, 3, 0, 3), Foreground = Theme.Brush("Ink") };
                boxes.Add(box); boxPane.Children.Add(box);
            }
            pane.Children.Add(new ScrollViewer { MaxHeight = 270, Content = boxPane, Margin = new Thickness(0, 0, 0, 12) });
            var dlg = Dialog("加入收藏夹", pane, 410);
            DialogActions(pane, "加入", () => {
                var targets = boxes.Where(b => b.IsChecked == true).Select(b => (string)b.Tag).ToList();
                if (targets.Count == 0) return;
                library.GroupMany(targets, ids);
                dlg.DialogResult = true;
            });
            if (dlg.ShowDialog() == true) RefreshGallery(CurrentAnchor());
        }

        void DialogActions(Panel parent, string label, Action action) {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "取消", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
            var ok = new Button { Content = label, IsDefault = true };
            ok.Click += (s, e) => ReportErrors(action);
            row.Children.Add(cancel); row.Children.Add(ok); parent.Children.Add(row);
        }
    }
}
