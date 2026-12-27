using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        readonly Dictionary<string,FileSystemWatcher> watchers = new Dictionary<string,FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        readonly DispatcherTimer monitor = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        DateTime nextSweep, nextReplicaCheck;
        long seenExternalRevision;
        Task<long> replicaTask;
        int dirty;
        CancellationTokenSource batchCancellation;
        bool batchActive { get { return batchCancellation != null; } }

        void SignalScan() { Interlocked.Exchange(ref dirty, 1); }

        void StartMonitoring() {
            UpdateWatches();
            nextSweep = DateTime.UtcNow.AddSeconds(30);
            monitor.Tick += async (s,e) => {
                if (closing || batchActive || restoring || loadingFavorite || scanTask != null || replicaTask != null) return;
                var now = DateTime.UtcNow;
                if (Interlocked.Exchange(ref dirty,0) == 0 && now < nextSweep) {
                    if (now < nextReplicaCheck) return;
                    nextReplicaCheck = now.AddSeconds(1);
                    try {
                        // Other windows can change the index without touching any image.
                        replicaTask = Task.Run(() => library.ExternalRevision);
                        var version = await replicaTask;
                        if (closing || batchActive || restoring || loadingFavorite || scanTask != null) return;
                        if (version != seenExternalRevision) {
                            // An explicit refresh may already have read this version while
                            // the background data_version request was in flight.
                            RefreshAfterFiles(refreshGallery: displayedRevision != library.GalleryRevision);
                            UpdateWatches();
                            seenExternalRevision = version;
                        }
                    } catch (IOException error) {
                        if (!closing) Find<TextBlock>("Status").Text = "图库同步未完成 · " + error.Message;
                    } finally { replicaTask = null; }
                    return;
                }
                nextSweep = now.AddSeconds(30);
                await Scan();
            };
            monitor.Start();
        }
        void StopMonitoring() {
            monitor.Stop();
            foreach (var watch in watchers.Values) watch.Dispose();
            watchers.Clear();
        }
        void UpdateWatches() {
            // Reconcile actual watchers even on a cache hit: a directory may have returned.
            var paths = library.WatchPaths();
            foreach (string dir in watchers.Keys.ToArray()) {
                bool recursive;
                if (paths.TryGetValue(dir,out recursive) && watchers[dir].IncludeSubdirectories == recursive &&
                    watchers[dir].EnableRaisingEvents && Directory.Exists(dir)) continue;
                watchers[dir].Dispose(); watchers.Remove(dir);
            }
            foreach (var path in paths) {
                if (watchers.ContainsKey(path.Key) || !Directory.Exists(path.Key)) continue;
                var watcher = new FileSystemWatcher();
                try {
                    watcher.Path = path.Key;
                    watcher.IncludeSubdirectories = path.Value;
                    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
                    watcher.Created += (s,e) => SignalScan();
                    watcher.Changed += (s,e) => SignalScan();
                    watcher.Deleted += (s,e) => SignalScan();
                    watcher.Renamed += (s,e) => SignalScan();
                    watcher.Error += (s,e) => SignalScan();
                    watcher.EnableRaisingEvents = true;
                    watchers.Add(path.Key,watcher);
                    // Cover changes between enumeration and installing a new watcher.
                    SignalScan();
                } catch (IOException) { watcher.Dispose(); }
                catch (UnauthorizedAccessException) { watcher.Dispose(); }
                catch (ArgumentException) { watcher.Dispose(); }
            }
        }

        void RefreshAfterFiles(bool refreshGallery = true) {
            if (refreshGallery) RefreshGallery(CurrentAnchor());
            var old = Current;
            if (old == null) return;
            var indexed = (page == Recent ? pagePhotos : library.List(Recent)).ToDictionary(p => p.Id);
            bool changed = false, reloadCurrent = false, refreshHeart = false;
            for (int i=0;i<sequence.Count;i++) {
                var item = sequence[i];
                Photo fresh;
                if (item.Id == null || !indexed.TryGetValue(item.Id, out fresh)) continue;
                bool pixelsChanged = item.FilePath != fresh.FilePath || item.Missing != fresh.Missing ||
                    item.Stamp != fresh.Stamp || item.Size != fresh.Size || item.Identity != fresh.Identity;
                if (!pixelsChanged && item.Favorite == fresh.Favorite) continue;
                sequence[i] = fresh;
                changed = true;
                if (i == position) {
                    reloadCurrent = pixelsChanged;
                    refreshHeart = !pixelsChanged;
                }
            }
            if (changed) {
                settingFilm = true;
                try { film.Items.Refresh(); film.SelectedIndex = position; }
                finally { settingFilm = false; }
                if (reloadCurrent) ShowPhoto(position);
                else if (refreshHeart) UpdateHeart();
            }
        }

        void AddFileActions(ContextMenu menu,List<Photo> selected) {
            menu.Items.Add(new Separator());
            var missing = selected.Where(p => p.Missing).ToList();
            var available = selected.Where(p => !p.Missing).ToList();
            if(missing.Count > 0) {
                if(selected.Count==1) AddMenuItem(menu,"重新定位原文件…",()=>Relocate(selected[0]));
                AddMenuItem(menu,"移除缺失记录…",()=>{
                    if(MessageBox.Show(this,"从图库移除选中的 "+missing.Count+" 条缺失记录及其收藏关系？","移除记录",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    foreach(var p in missing)library.ForgetMissing(p.Id);
                    RefreshAfterFiles();
                });
            }
            if (available.Count == 0) return;
            var move = new MenuItem { Header = missing.Count == 0 ? "移动到" : "移动可用原图到" };
            foreach(string dir in library.Targets()) AddMenuItem(move,dir,()=> _ = RunBatch(available,dir));
            AddMenuItem(move, "选择目标目录…", () => ChooseBatchDestination(available));
            menu.Items.Add(move);
            AddMenuItem(menu, missing.Count == 0 ? "移到回收站…" : "将可用原图移到回收站…",
                () => ConfirmBatchRecycle(available));
        }

        void ChooseBatchDestination(List<Photo> available) {
            if (available.Count == 0) return;
            using (var picker = new Forms.FolderBrowserDialog { Description = "移动原文件到目录", ShowNewFolderButton = true }) {
                if (picker.ShowDialog(new NativeOwner(this)) == Forms.DialogResult.OK) _ = RunBatch(available, picker.SelectedPath);
            }
        }

        static int CompleteGroups(List<Photo> available, List<Photo> visible) {
            var selected = new HashSet<string>(available.Select(p => p.Id));
            return visible.Where(p => p.DuplicateGroup > 0).GroupBy(p => p.DuplicateGroup)
                .Count(group => group.All(p => selected.Contains(p.Id)));
        }

        internal static string RecyclePrompt(List<Photo> available, List<Photo> visible) {
            string question = "将选中的 " + available.Count + " 个原文件移到 Windows 回收站？";
            if (!available.Any(p => p.DuplicateGroup > 0)) return question;
            int complete = CompleteGroups(available, visible);
            if (complete > 0) question += "\n\n其中 " + complete +
                " 组已选中当前结果里的全部副本。如果要保留原图，请先返回并取消勾选。";
            int favorites = available.Count(p => p.Favorite);
            if (favorites > 0) question += "\n\n所选图片中有 " + favorites + " 张收藏，此操作也会移除它们的收藏记录。";
            return question;
        }

        void ConfirmBatchRecycle(List<Photo> available) {
            if (available.Count == 0) return;
            var review = duplicates;
            if (MessageBox.Show(this, RecyclePrompt(available, photos),
                "移到回收站", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (available.Any(p => p.DuplicateGroup > 0) && (review == null || review != duplicates ||
                !new HashSet<Photo>(review.Photos).IsSupersetOf(available))) {
                MessageBox.Show(this, "重复图片列表已更新，请重新选择。", "移到回收站");
                return;
            }
            _ = RunBatch(available, null, review);
        }
        void StopBatch() {
            if (!batchActive || batchCancellation.IsCancellationRequested) return;
            batchCancellation.Cancel();
            Find<Button>("StopBatch").IsEnabled = false;
            Find<TextBlock>("BatchTitle").Text = "正在停止…";
        }

        void SetBatchProgress(int count, int total) {
            var bar = Find<ProgressBar>("BatchProgress");
            bar.Maximum = total;
            bar.Value = count;
            Find<TextBlock>("BatchCounter").Text = count + " / " + total;
        }

        internal async Task RunBatch(List<Photo> items, string directory, DuplicateSearch review = null) {
            if (batchActive || items.Count == 0 || closing || restoring || CommandsOpen) return;
            var cancel = batchCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var overlay = Find<Grid>("BatchOverlay");
            var libraryPage = Find<Grid>("LibraryPage");
            var stop = Find<Button>("StopBatch");
            var title = Find<TextBlock>("BatchTitle");
            var detail = Find<TextBlock>("BatchDetail");
            var hint = Find<TextBlock>("BatchHint");
            var statusText = Find<TextBlock>("Status");
            var failures = new List<string>();
            int succeeded = 0, processed = 0;
            try {
                DismissFavoriteNotice();
                statusText.Text = "";
                libraryPage.IsHitTestVisible = false;
                overlay.Visibility = Visibility.Visible;
                stop.IsEnabled = true;
                stop.Focus();
                SetBatchProgress(0, items.Count);
                if (review != null) {
                    title.Text = "正在复核重复图片";
                    detail.Text = "检查所选文件和保留副本的内容";
                    hint.Text = "复核完成前不会移动任何文件。";
                    bool verifying = true;
                    var progress = new Progress<int>(count => {
                        if (verifying && !cancel.IsCancellationRequested) SetBatchProgress(count, items.Count);
                    });
                    try { await Task.Run(() => review.VerifyForRecycle(items, cancel.Token, progress), cancel.Token); }
                    finally { verifying = false; }
                    cancel.Token.ThrowIfCancellationRequested();
                }
                title.Text = directory == null ? "正在移到回收站" : "正在移动图片";
                hint.Text = "停止后，已完成的操作会保留。";
                detail.Text = items[0].Name;
                SetBatchProgress(0, items.Count);
                // Let the overlay render and handle input before starting the first file.
                await Dispatcher.Yield(DispatcherPriority.Background);
                foreach (var p in items) {
                    if (cancel.IsCancellationRequested) break;
                    detail.Text = p.Name;
                    try {
                        if(directory==null) library.Recycle(p);
                        else {
                            string target=Path.Combine(directory,p.Name);
                            if(string.Equals(target,p.FilePath,StringComparison.OrdinalIgnoreCase))throw new IOException("已经在目标目录");
                            if(File.Exists(target)||library.ByPath(target, includeMissing: false)!=null){
                                if(MessageBox.Show(this,p.Name+" 在目标目录已有同名记录。使用带编号的新文件名？选择“否”将跳过。","同名图片",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                                    throw new IOException("已跳过同名图片");
                                int suffix=2;
                                do { target=Path.Combine(directory,Path.GetFileNameWithoutExtension(p.Name)+" ("+(suffix++)+")"+Path.GetExtension(p.Name)); }
                                while(File.Exists(target)||library.ByPath(target, includeMissing: false)!=null);
                            }
                            await Task.Run(()=>library.Move(p,target));
                        }
                        succeeded++;
                    } catch(Exception error){failures.Add(p.Name+" · "+error.Message);}
                    SetBatchProgress(++processed, items.Count);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                }
                if(directory!=null && succeeded>0)library.RememberTarget(directory);
                RefreshAfterFiles(); UpdateWatches();
                string status=(directory==null?"已移到回收站 ":"已移动 ")+succeeded+" / "+items.Count+" 张";
                statusText.Text = processed < items.Count ? "已停止 · " + status : status;
                if(failures.Count>0) {
                    var details=new TextBox{Text=string.Join(Environment.NewLine,failures),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                        VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=350,Margin=new Thickness(16)};
                    Dialog(status,details,480).ShowDialog();
                }
            } catch (OperationCanceledException) when (cancel.IsCancellationRequested) {
                statusText.Text = "已停止复核，未移动文件。";
            } catch (Exception error) {
                MessageBox.Show(this, error.Message, "文件操作");
            } finally {
                overlay.Visibility = Visibility.Collapsed;
                libraryPage.IsHitTestVisible = true;
                batchCancellation = null;
                cancel.Dispose();
                gallery.Focus();
                SignalScan();
            }
        }
        void Relocate(Photo p) {
            if(p==null||p.Id==null)return;
            var picker=new OpenFileDialog {Title="重新定位 "+p.Name,FileName=p.Name,Filter="图片|*.png;*.jpg;*.jpeg;*.webp"};
            if(picker.ShowDialog(this)!=true)return;
            var existing=library.ByPath(picker.FileName);
            if(existing!=null && !existing.Missing && existing.Id!=p.Id &&
                MessageBox.Show(this,"此图片已在图库中。合并两条记录的收藏夹，并保留原记录的添加日期？","重新定位",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            library.Relink(p,picker.FileName,existing?.Id);RefreshAfterFiles();UpdateWatches();
        }
    }
}
