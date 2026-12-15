using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace FrameShelf {
    internal sealed partial class MainWindow {
        readonly string defaultBackupFolder;
        readonly DispatcherTimer backupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        Task<long> backupTask;
        Task exitBackup;
        bool restoring;
        long savedBackupRevision = -1, observedBackupRevision = -1;
        string savedBackupFile, runningBackupFile;
        string BackupErrorFile { get { return Path.Combine(library.Home,"backup-error.txt"); } }
        DateTime nextBackupAttempt;
        string backupError;
        const string BackupName = "library.sqlite";

        string BackupFolder { get { return library.Pref("backupFolder",defaultBackupFolder ?? ""); } }
        string BackupFile { get { return Path.Combine(BackupFolder, BackupName); } }

        void StartBackups() {
            if (defaultBackupFolder == null) return;
            try { if (File.Exists(BackupErrorFile)) backupError = File.ReadAllText(BackupErrorFile); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (backupError != null) Find<TextBlock>("Status").Text = "上次备份未完成 · " + backupError;
            backupTimer.Tick += async (s,e) => {
                if (closing || restoring || batchActive || scanTask != null || backupTask != null || !library.HasBackupContent) return;
                long revision = library.Revision;
                if (revision == savedBackupRevision && string.Equals(BackupFile,savedBackupFile,StringComparison.OrdinalIgnoreCase)) return;
                if (revision != observedBackupRevision) {
                    observedBackupRevision = revision;
                    nextBackupAttempt = DateTime.UtcNow.AddSeconds(5);
                }
                if (DateTime.UtcNow >= nextBackupAttempt) await BackupNow();
            };
            backupTimer.Start();
        }

        async Task<bool> BackupNow(bool saveLocation=false) {
            if (backupTask != null || restoring) return false;
            string file = BackupFile;
            try {
                if (saveLocation) SaveLocation();
                runningBackupFile = file;
                backupTask = Task.Run(() => library.Backup(file));
                savedBackupRevision = await backupTask;
                savedBackupFile = file;
                ClearBackupError();
                return true;
            } catch (Exception error) {
                backupError = error.Message;
                nextBackupAttempt = DateTime.UtcNow.AddMinutes(1);
                if (!closing) Find<TextBlock>("Status").Text = "备份未完成 · " + error.Message;
                return false;
            } finally { backupTask = null; runningBackupFile = null; }
        }

        void FinishBackups() {
            backupTimer.Stop();
            if (defaultBackupFolder == null || !library.HasBackupContent) return;
            string destination = BackupFile;
            long saved = string.Equals(destination,savedBackupFile,StringComparison.OrdinalIgnoreCase) ? savedBackupRevision : -1;
            var inProgress = backupTask;
            bool sameDestination = string.Equals(destination,runningBackupFile,StringComparison.OrdinalIgnoreCase);
            var scanning = scanTask;
            exitBackup = Task.Run(async () => {
                if (scanning != null) {
                    try { await scanning.ConfigureAwait(false); }
                    catch (Exception) { /* The scan owns its diagnostics. */ }
                }
                try {
                    if (inProgress != null) {
                        try { long result = await inProgress.ConfigureAwait(false); if (sameDestination) saved = result; }
                        catch (Exception) { /* Retry once before exit. */ }
                    }
                    if (saved != library.Revision) library.Backup(destination);
                } catch (Exception error) {
                    try { File.WriteAllText(BackupErrorFile,error.Message); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    return;
                }
                RemoveBackupErrorFile();
            });
        }

        void ClearBackupError() {
            if (backupError != null && !closing && Find<TextBlock>("Status").Text.Contains(backupError))
                Find<TextBlock>("Status").Text = "";
            backupError = null;
            RemoveBackupErrorFile();
        }

        void RemoveBackupErrorFile() {
            try { File.Delete(BackupErrorFile); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        UIElement SettingsLibrary() {
            var panel = new StackPanel();
            var paths = new ListBox { Name = "ScanDirectories", MaxHeight = 156,
                Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4) };
            paths.Style = (Style)Application.Current.FindResource("SettingsNavigation");
            paths.SetResourceReference(Control.ForegroundProperty, "Ink");
            System.Windows.Automation.AutomationProperties.SetName(paths, "扫描目录列表");
            var pathText = new FrameworkElementFactory(typeof(TextBlock));
            pathText.SetBinding(TextBlock.TextProperty, new Binding());
            pathText.SetBinding(FrameworkElement.ToolTipProperty, new Binding());
            pathText.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            paths.ItemTemplate = new DataTemplate { VisualTree = pathText };
            var empty = new TextBlock { Text = "尚未添加扫描目录", Margin = new Thickness(12,10,12,10), TextWrapping = TextWrapping.Wrap };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var listing = new Grid();
            listing.Children.Add(paths);
            listing.Children.Add(empty);
            var listFrame = new Border { Name = "ScanDirectorySurface", Child = listing,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0,0,0,10) };
            listFrame.SetResourceReference(Border.BackgroundProperty, "Base");
            listFrame.SetResourceReference(Border.BorderBrushProperty, "Edge");
            panel.Children.Add(listFrame);
            Action refreshPaths = () => {
                paths.ItemsSource = library.Roots();
                paths.Visibility = paths.HasItems ? Visibility.Visible : Visibility.Collapsed;
                empty.Visibility = paths.HasItems ? Visibility.Collapsed : Visibility.Visible;
            };
            refreshPaths();
            var sources = new WrapPanel();
            var add = new Button { Name = "AddScanDirectory", Content = "添加目录", Style = (Style)Application.Current.FindResource("PrimaryButton") };
            var remove = new Button { Content = "停止扫描", Margin = new Thickness(8,0,0,0), IsEnabled = false };
            var scan = new Button { Content = "重新扫描", Margin = new Thickness(8,0,0,0) };
            sources.Children.Add(add); sources.Children.Add(remove); sources.Children.Add(scan); panel.Children.Add(sources);

            var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,0) };
            feedback.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            feedback.SetBinding(TextBlock.TextProperty, new Binding("Text") { Source = Find<TextBlock>("Status") });
            panel.Children.Add(feedback);
            add.Click += async (s,e) => {
                sources.IsEnabled = false;
                try { await AddDirectoryCore(false); refreshPaths(); }
                catch (Exception error) { MessageBox.Show(this, error.Message, "添加目录"); }
                finally { sources.IsEnabled = true; }
            };
            scan.Click += async (s,e) => {
                sources.IsEnabled = false;
                try { await Scan(); }
                finally { sources.IsEnabled = true; }
            };
            paths.SelectionChanged += (s,e) => remove.IsEnabled = paths.SelectedItem != null;
            remove.Click += (s,e) => ReportErrors(() => {
                var path = paths.SelectedItem as string;
                if (path == null) return;
                if (MessageBox.Show(this,"停止从这个目录收录新图？已入库的图片和收藏会保留。","停止扫描",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return;
                library.RemoveRoot(path);
                refreshPaths();
                UpdateWatches();
            });
            return SettingsCard("扫描目录", "帧集会收录这些目录及其子目录中的图片，不移动原文件。", panel);
        }

        UIElement SettingsBackup() {
            var panel = new StackPanel();
            var backupPath = new TextBlock { Margin = new Thickness(0,8,0,3), TextWrapping = TextWrapping.Wrap };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10) };
            panel.Children.Add(backupPath); panel.Children.Add(status);
            var actions = new WrapPanel();
            var change = new Button { Content = "更改位置…" };
            var save = new Button { Content = "立即备份", Margin = new Thickness(8,0,0,0) };
            var restore = new Button { Content = "从备份恢复…", Margin = new Thickness(8,0,0,0) };
            actions.Children.Add(change); actions.Children.Add(save); actions.Children.Add(restore); panel.Children.Add(actions);
            Action refreshBackup = () => {
                backupPath.Text = BackupFile;
                status.Text = backupError ?? (File.Exists(BackupFile)
                    ? "备份文件更新于 " + File.GetLastWriteTime(BackupFile).ToString("yyyy-MM-dd HH:mm")
                    : "尚未创建备份");
            };
            refreshBackup();
            change.Click += (s,e) => ReportErrors(() => {
                using (var picker = new Forms.FolderBrowserDialog { Description = "选择存放图库备份的文件夹", SelectedPath = BackupFolder }) {
                    if (picker.ShowDialog(new NativeOwner(this)) != Forms.DialogResult.OK) return;
                    if (string.Equals(Path.GetFullPath(picker.SelectedPath).TrimEnd('\\'), Path.GetFullPath(library.Home).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("请选择图库目录以外的位置。");
                    library.SetPref("backupFolder",picker.SelectedPath);
                    backupError = null;
                    savedBackupRevision = -1;
                    refreshBackup();
                }
            });
            save.Click += async (s,e) => {
                actions.IsEnabled = false;
                if (backupTask != null) {
                    status.Text = "正在备份，稍后可以重试。";
                } else {
                    status.Text = "正在备份…";
                    await BackupNow(true);
                    refreshBackup();
                }
                actions.IsEnabled = true;
            };
            restore.Click += async (s,e) => {
                string picked = ChooseBackup(this);
                if (picked == null) return;
                await RestoreBackup(picked);
            };
            return SettingsCard("图库备份", "备份收藏、添加日期和设置。原图请另行备份。", panel);
        }

        UIElement SettingsAbout(Action openUpdates) {
            var panel = new StackPanel();
            string commit = ReleaseSource.BuildCommit;
            string version = "当前版本 " + ReleaseSource.Current + "  ·  " + ReleaseSource.BuildPlatform;
            var versionInfo = new TextBlock {
                Text = version + (commit == null ? "" : "  ·  构建 " + commit.Substring(0,8)),
                TextWrapping = TextWrapping.Wrap
            };
            if (commit != null) versionInfo.ToolTip = commit;
            panel.Children.Add(versionInfo);
            var versionActions = new WrapPanel { Margin = new Thickness(0,9,0,0) };
            var versions = new Button { Content = "版本与更新…" };
            var copyVersion = new Button { Content = "复制版本信息", Margin = new Thickness(8,0,0,0) };
            versionActions.Children.Add(versions); versionActions.Children.Add(copyVersion); panel.Children.Add(versionActions);
            copyVersion.Click += (s,e) => ReportErrors(() => {
                Clipboard.SetText("帧集 FrameShelf · " + version + (commit == null ? "" : Environment.NewLine + "构建 " + commit));
                copyVersion.Content = "已复制";
            });
            versions.Click += (s,e) => openUpdates();
            return SettingsCard("帧集 FrameShelf", "本地图片图库", panel);
        }

        string ChooseBackup(Window owner) {
            var picker = new OpenFileDialog {
                Title = "选择图库备份", Filter = "图库备份 (*.sqlite)|*.sqlite",
                InitialDirectory = Directory.Exists(BackupFolder) ? BackupFolder : Path.GetPathRoot(BackupFolder),
                FileName = BackupName
            };
            return picker.ShowDialog(owner) == true ? picker.FileName : null;
        }

        async Task RestoreBackup(string picked) {
            if (picked == null || restoring) return;
            if (library.HasBackupContent && MessageBox.Show(this,"用选中的备份恢复图库？恢复前会保存当前图库的副本。",
                "恢复图库",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return;
            CloseSettings();
            restoring = true;
            shell.IsEnabled = false;
            var status = Find<TextBlock>("Status");
            status.Text = "正在恢复图库…";
            try {
                if (backupTask != null) {
                    try { await backupTask; }
                    catch (Exception) { /* BackupNow displays the error. */ }
                }
                if (scanTask != null) {
                    try { await scanTask; }
                    catch (Exception) { /* Scan displays the error. */ }
                }
                SaveLocation();
                string previous = await Task.Run(() => library.Restore(picked));
                ClearBackupError();
                savedBackupRevision = -1;
                ResetThumbnailCache();
                RestoreLocation();
                UpdateWatches();
                SignalScan();
                status.Text = "图库已恢复";
                if (previous != null) MessageBox.Show(this,"恢复前的图库副本已保存：\n"+previous,"图库已恢复");
            } catch (Exception error) {
                status.Text = "恢复失败 · " + error.Message;
                MessageBox.Show(this,error.Message,"恢复图库",MessageBoxButton.OK,MessageBoxImage.Warning);
            } finally { restoring = false; shell.IsEnabled = true; }
        }
    }
}
