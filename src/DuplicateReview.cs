using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FrameShelf {
    public sealed class GalleryList : ListBox {
        // Apply a large selection in a single WPF selection transaction.
        internal void SelectPhotos(IEnumerable<Photo> items) { SetSelectedItems(items); }
    }

    internal sealed partial class MainWindow {
        HashSet<string> SelectedPhotoIds() {
            return new HashSet<string>(gallery.SelectedItems.Cast<Photo>().Select(p => p.Id));
        }

        void SelectExtraCopies() {
            if (duplicates == null || duplicates.Groups == 0 || searchDelay.IsEnabled) return;
            if (SelectionActive && gallery.SelectedItems.Count != 0) {
                gallery.UnselectAll();
                return;
            }
            if (duplicates.ExtraCopies.Count == 0) return;
            SetSelectionMode(true);
            gallery.SelectPhotos(duplicates.ExtraCopies);
            gallery.Focus();
        }

        void ShowDuplicateSummary() {
            if (duplicates.Photos.Count != 0) return;
            Find<TextBlock>("EmptyTitle").Text = "未找到重复图片";
            Find<TextBlock>("EmptyHint").Text = duplicates.Skipped == 0 ? "当前范围内没有文件内容相同的图片。" :
                "已跳过 " + duplicates.Skipped + " 项：文件已变化、无法读取或多个路径指向同一原图。";
        }

        void UpdateDuplicateBar(int selected) {
            bool visible = duplicates != null && duplicates.Groups > 0;
            Find<Border>("DuplicateBar").Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) return;
            var summary = Find<TextBlock>("CopiesSummary");
            var policy = Find<TextBlock>("CopiesPolicy");
            var select = Find<Button>("SelectCopies");
            var extras = duplicates.ExtraCopies;
            bool hasSelection = selected > 0;
            select.Content = hasSelection ? "清空选择" : "选择多余副本";
            select.IsEnabled = hasSelection || extras.Count > 0;
            select.ToolTip = hasSelection ? "取消所有勾选，保留原图" : "仅勾选副本，确认前不会移动或删除文件";
            policy.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            if (!hasSelection) {
                summary.Text = extras.Count == 0 ? "所有副本均已收藏" :
                    "可选 " + extras.Count + " 张副本 · " + Photo.FormatSize(extras.Sum(p => p.Size));
                policy.Text = "保留所有收藏，无收藏的组保留第一张。";
                return;
            }
            var items = SelectedGalleryPhotos();
            summary.Text = "已选 " + selected + " 张 · " + Photo.FormatSize(items.Sum(p => p.Size));
            int complete = CompleteGroups(items, photos);
            if (complete > 0) {
                policy.Text = "有 " + complete + " 组已全部选中，请确认是否保留原图。";
                policy.SetResourceReference(TextBlock.ForegroundProperty, "WarningInk");
            } else {
                policy.Text = "每组都留有未选中的图片，可继续调整。";
            }
        }
    }
}
