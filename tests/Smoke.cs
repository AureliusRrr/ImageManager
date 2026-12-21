using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrameShelf {
    internal static class Smoke {
        [STAThread]
        public static int Main(string[] args) {
            if (args.Length == 6 && args[2] == "--desktop-text-process") {
                try { return CaptureDesktopTextProcess(args[0], args[1], args[3], args[4], args[5]); }
                catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            }
            string output = Path.GetFullPath(args[0]);
            string demo = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(output);
            string fixtures = Directory.CreateDirectory(Path.Combine(output, "pictures")).FullName;
            if (args.Length == 3 && args[2] == "--measure-duplicate-sort") {
                MeasureDuplicateSort(output, demo);
                return 0;
            }
            if (args.Length == 3 && args[2] == "--measure-siblings") {
                MeasureSiblings(output);
                return 0;
            }
            if (args.Length == 3 && args[2] == "--measure-thumbnails") {
                MeasureThumbnails(output, demo).GetAwaiter().GetResult();
                return 0;
            }
            if (args.Length == 3 && args[2] == "--measure-idle-scan") {
                MeasureIdleScans(output);
                return 0;
            }
            CheckGalleryQuery();
            CheckWatchPaths(output, demo);
            CheckBatchScan(output);
            CheckSiblings(output);
            CheckDuplicates(output);
            CheckDuplicateAliases(output);
            CheckDuplicateJunction(output);
            if(args.Length == 3 && args[2] == "--data-only"){
                File.Copy(Path.Combine(demo,"study-1.jpg"),Path.Combine(fixtures,"样本-1.jpg"));
                CheckUpgradeAndRecovery(output,fixtures);
                CheckPathReuse(output,fixtures);
                CheckSameMetadataReplacement(output, fixtures);
                CheckBackup(output,fixtures);
                CheckReleaseSource(output);
                return 0;
            }
            string nested = Directory.CreateDirectory(Path.Combine(fixtures, "子目录")).FullName;
            var samples = Directory.GetFiles(demo, "*.jpg");
            var names = Enumerable.Range(1, samples.Length * 9).Select(i => "样本-" + i + ".jpg").OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
            for (int i = 0; i < names.Length; i++) File.Copy(samples[i % samples.Length], Path.Combine(fixtures, names[i]));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Imaging.Decode(Path.Combine(demo, "study-3.jpg"), 160)));
            using (var file = File.Create(Path.Combine(fixtures, "sample.png"))) png.Save(file);
            CheckThumbnailDimensions(output);
            CheckJpegOrientation(output);
            CheckThumbnailCache(output);
            CheckMemoryThumbnails(output).GetAwaiter().GetResult();
            CheckFavoritePreservesWorkflow(output);
            CheckFavoriteUndo(output, fixtures);
            bool checkWebp = args.Length != 3 || args[2] != "--without-webp";
            if (checkWebp) {
                var webpFixtures = new[] {
                    new { Name = "lossy", Width = 640, Height = 96, Bytes = "UklGRrYAAABXRUJQVlA4IKoAAACQEACdASqAAmAAPm02mUmkIyKhICgAgA2JaW7hdrEe3AfgAAAT2Ae+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyHvtk5D32ych77ZOQ99snIe+2TkPfbJyG8AA/v6T3///EM9HqXh///wq3DEMnQAAAAAAAAAAAA==" },
                    new { Name = "lossless-alpha", Width = 96, Height = 384, Bytes = "UklGRiYAAABXRUJQVlA4TBkAAAAvX8BfEAdQ5FIUqmkBIUHC//cmI/qf9r8/AA==" }
                };
                foreach (var fixture in webpFixtures) {
                    var webp = Path.Combine(nested, fixture.Name + ".webp");
                    byte[] originalBytes = Convert.FromBase64String(fixture.Bytes);
                    File.WriteAllBytes(webp, originalBytes);
                    Size originalSize;
                    var original = WebpFallback.Decode(webp, 0, out originalSize);
                    var preview = Imaging.Decode(webp, 320);
                    Assert(originalSize == new Size(fixture.Width, fixture.Height) &&
                        original.PixelWidth == fixture.Width && original.PixelHeight == fixture.Height &&
                        Math.Max(preview.PixelWidth, preview.PixelHeight) == 320, "WebP original and thumbnail size");
                    if (fixture.Name == "lossless-alpha") {
                        var pixel = new byte[4];
                        original.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
                        Assert(pixel.SequenceEqual(new byte[] { 80, 200, 20, 105 }), "WebP preserves transparent BGRA pixels");
                    }
                    Assert(originalBytes.SequenceEqual(File.ReadAllBytes(webp)), "WebP decoding never writes the source");
                    Console.WriteLine("WebP " + fixture.Name + " decoded successfully");
                }
                string corrupt = Path.Combine(output, "corrupt.webp");
                File.WriteAllText(corrupt, "not a WebP file");
                bool rejected = false;
                try { Size ignored; WebpFallback.Decode(corrupt, 320, out ignored); }
                catch (FileFormatException) { rejected = true; }
                Assert(rejected, "invalid WebP is rejected by the fallback decoder");
            }
            File.Copy(Path.Combine(demo, "study-5.jpg"), Path.Combine(nested, "递归扫描.jpg"));

            CheckUpgradeAndRecovery(output,fixtures);
            CheckPathReuse(output,fixtures);
            CheckSameMetadataReplacement(output, fixtures);
            CheckBackup(output,fixtures);
            CheckReleaseSource(output);
            Program.ConfigureDpi();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Apply(); Theme.Styles();
            string data = Path.Combine(output, "data");
            string outsideFolder = Path.Combine(output, "external-viewer");
            Directory.CreateDirectory(outsideFolder);
            string externalPath = Path.Combine(outsideFolder, "外部图片-1.png");
            string neighbor = Path.Combine(outsideFolder, "外部图片-2.jpg");
            File.Copy(Path.Combine(demo, "study-5.jpg"), neighbor);
            File.Copy(neighbor, Path.Combine(outsideFolder, "外部图片-10.jpg"));
            File.WriteAllText(Path.Combine(outsideFolder, "not-an-image.txt"), "ignored");
            File.WriteAllBytes(externalPath, Convert.FromBase64String(WorkflowPng));
            byte[] externalHash = Sha256(externalPath);
            using (var library = new Library(data)) {
                library.AddRoot(fixtures);
                library.Scan(System.Threading.CancellationToken.None);
                Assert(library.List("recent").Count == names.Length + (checkWebp ? 4 : 2), "initial recursive scan");
                string a = library.AddAlbum("壁纸");
                string b = library.AddAlbum("绘画参考");
                string first = library.List("recent")[0].Id;
                library.GroupMany(new[] { a, b }, new[] { first });
                Assert(library.List(a).Single().Id == first && library.List(b).Single().Id == first, "one image in multiple albums");

                string backupFolder = Path.Combine(output,"automatic");
                var w = new MainWindow(library, null, backupFolder) { ShowInTaskbar = false, ShowActivated = false };
                DesktopTextCapture.Prepare(w);
                w.Loaded += async (sender, e) => {
                    try {
                        await CheckSync(w,library,fixtures,output);
                        await CheckWindow(w, library, first);
                        var autoBackup = Path.Combine(backupFolder,"library.sqlite");
                        await WaitFor(()=>File.Exists(autoBackup),"periodic backup runs while the gallery is open",450);
                        w.Close(); w.WaitForWork();
                        using(var recovered=new Library(Path.Combine(output,"automatic-restore"))){
                            recovered.Restore(autoBackup);
                            Assert(recovered.Pref("page")=="favorites" && recovered.Pref("viewer").Length>0,"exit backup contains final viewing location");
                        }
                        var external = new MainWindow(library, externalPath) { ShowInTaskbar = false, ShowActivated = false };
                        external.Loaded += async (s, evt) => {
                            try {
                                var shell = (Grid)external.Content;
                                var strip = (ListBox)shell.FindName("Film");
                                var imageName = (TextBlock)shell.FindName("ImageName");
                                Assert(strip.Items.Count == 1 && imageName.Text == Path.GetFileName(externalPath),
                                    "external viewer opens the requested image before listing its neighbors");
                                await WaitFor(() => ((Image)shell.FindName("FullImage")).Source != null, "external photo loads");
                                var nextPhoto = (Button)shell.FindName("Next");
                                await WaitFor(() => nextPhoto.IsEnabled, "external navigation becomes available");
                                Assert(strip.Items.Count == 3 && imageName.Text == Path.GetFileName(externalPath),
                                    "external scan excludes other file types and keeps the requested image selected");
                                Click(nextPhoto);
                                await WaitFor(() => imageName.Text == Path.GetFileName(neighbor), "next opens image 2 before image 10");
                                Click((Button)shell.FindName("Prev"));
                                await WaitFor(() => imageName.Text == Path.GetFileName(externalPath), "previous returns to the requested image");
                                Assert(library.ByPath(externalPath) == null, "external preview is not indexed");
                                Click((Button)shell.FindName("Heart"));
                                await WaitFor(() => library.ByPath(externalPath)?.Favorite == true && ((Button)shell.FindName("Heart")).IsEnabled, "external favorite is added");
                                external.Close(); external.WaitForWork();
                                using(var settingsLibrary=new Library(Path.Combine(output,"settings-library"))) {
                                    string pickedImage = neighbor;
                                    var settingsWindow=new MainWindow(settingsLibrary,null,backupFolder, () => pickedImage) {ShowInTaskbar=false,ShowActivated=false};
                                    DesktopTextCapture.Prepare(settingsWindow);
                                    settingsWindow.Show();
                                    try {
                                        var settingsShell = (Grid)settingsWindow.Content;
                                        var viewer = (Grid)settingsShell.FindName("ViewerPage");
                                        Assert(settingsShell.FindName("OpenImage") == null && ApplicationCommands.Open.CanExecute(null, settingsWindow),
                                            "the toolbar omits the Open Image button but keeps its command");
                                        ApplicationCommands.Open.Execute(null, settingsWindow);
                                        await WaitFor(() => viewer.IsVisible && ((Image)settingsShell.FindName("FullImage")).Source != null,
                                            "the gallery Open Image command opens the chosen file");
                                        var stage = (Grid)settingsShell.FindName("CanvasArea");
                                        var name = (TextBlock)settingsShell.FindName("ImageName");
                                        var film = (ListBox)settingsShell.FindName("Film");
                                        var handle = new System.Windows.Interop.WindowInteropHelper(settingsWindow).Handle;
                                        Assert(name.Text == Path.GetFileName(neighbor) && settingsLibrary.ByPath(neighbor) == null,
                                            "opening a file from the gallery does not import it");

                                        var openGesture = settingsWindow.InputBindings.OfType<KeyBinding>().Single(b =>
                                            b.Key == Key.O && b.Modifiers == ModifierKeys.Control);
                                        pickedImage = externalPath;
                                        Assert(openGesture.Command == ApplicationCommands.Open && ApplicationCommands.Open.CanExecute(null, stage),
                                            "Ctrl+O is enabled while a photo is displayed");
                                        ApplicationCommands.Open.Execute(null, stage);
                                        Assert(name.Text == Path.GetFileName(externalPath), "the Ctrl+O command opens another photo without leaving the viewer");

                                        string otherFolder = Directory.CreateDirectory(Path.Combine(output, "switch-viewer")).FullName;
                                        string otherPath = Path.Combine(otherFolder, "new-folder.jpg");
                                        string otherNext = Path.Combine(otherFolder, "next.jpg");
                                        File.Copy(neighbor, otherPath);
                                        File.Copy(neighbor, otherNext);
                                        Assert(settingsWindow.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { otherPath })),
                                            "dropping a different file directly replaces the displayed photo");
                                        await WaitFor(() => name.Text == Path.GetFileName(otherPath) && film.Items.Count == 2 &&
                                            film.Items.OfType<Photo>().All(p => Path.GetDirectoryName(p.FilePath) == otherFolder),
                                            "switching folders shows only the latest picture and its neighbors");
                                        await Task.Delay(150);
                                        Assert(film.Items.OfType<Photo>().All(p => Path.GetDirectoryName(p.FilePath) == otherFolder) &&
                                            handle == new System.Windows.Interop.WindowInteropHelper(settingsWindow).Handle && settingsLibrary.ByPath(otherPath) == null,
                                            "the old folder cannot refill the filmstrip and the original window is reused without importing");
                                        Press(stage, Key.Escape);
                                        await WaitFor(() => !viewer.IsVisible, "the opened image returns to the gallery");
                                        var many = new DataObject(DataFormats.FileDrop, new[] { neighbor, externalPath });
                                        var unsupported = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(outsideFolder, "not-an-image.txt") });
                                        var text = new DataObject(DataFormats.UnicodeText, neighbor);
                                        Assert(!settingsWindow.OpenDroppedImage(many) && !settingsWindow.OpenDroppedImage(unsupported)
                                            && !settingsWindow.OpenDroppedImage(text) && !viewer.IsVisible, "drop rejects multiple files, unsupported files and plain text");
                                        var one = new DataObject(DataFormats.FileDrop, new[] { externalPath });
                                        Assert(settingsWindow.OpenDroppedImage(one), "drop opens one supported image");
                                        await WaitFor(() => viewer.IsVisible && ((Image)settingsShell.FindName("FullImage")).Source != null,
                                            "dropped image is decoded in the viewer");
                                        Assert(((TextBlock)settingsShell.FindName("ImageName")).Text == Path.GetFileName(externalPath)
                                            && settingsLibrary.ByPath(externalPath) == null, "dropping an image does not import it");
                                        Press((Grid)settingsShell.FindName("CanvasArea"), Key.Escape);
                                        await WaitFor(() => !viewer.IsVisible, "the dropped image returns to the gallery");
                                        await CheckLargeViewerImage(settingsWindow, output);
                                        string feed=Path.Combine(output,"版本发布");
                                        var next=new Version(ReleaseSource.Current.Major,ReleaseSource.Current.Minor,ReleaseSource.Current.Build+1);
                                        File.WriteAllText(Path.Combine(feed,ReleaseSource.IndexName),next.ToString());
                                        settingsLibrary.SetPref("releaseSource",feed);
                                        settingsWindow.StartUpdateChecks();
                                        var notice=(Button)((Grid)settingsWindow.Content).FindName("UpdateNotice");
                                        await WaitFor(()=>notice.IsVisible && notice.Content.ToString().Contains(next.ToString()),"startup detects a new release and displays the update notice");
                                        await CheckSettings(settingsWindow,settingsLibrary,backupFolder);
                                    }
                                    finally { settingsWindow.Close(); settingsWindow.WaitForWork(); }
                                }
                                app.Shutdown(0);
                            } catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
                        };
                        external.Show();
                    } catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
                };
                int result = app.Run(w);
                if (result != 0) return result;
            }
            using (var reopened = new Library(data)) {
                var favorites = reopened.List("favorites");
                Assert(favorites.Count == 3, "favorites persist");
                Assert(favorites.Any(photo => string.Equals(photo.FilePath, externalPath, StringComparison.OrdinalIgnoreCase)),
                    "the external workflow PNG is still favorited after clicking the viewer heart and reopening the library");
                Assert(externalHash.SequenceEqual(Sha256(externalPath)), "the viewer heart does not rewrite the PNG or its embedded workflow");
                Assert(reopened.Pref("page") == "favorites", "gallery page persists");
                Assert(reopened.Pref("viewer").Length > 0, "last viewed image persists");
            }
            if (DesktopTextCapture.Enabled) {
                var chineseFixture = Directory.CreateDirectory(Path.Combine(output, "字号对照", "图库 与 字体")).FullName;
                File.Copy(Path.Combine(demo, "study-1.jpg"), Path.Combine(chineseFixture, "中文样本.jpg"));
                CaptureDesktopTextMatrix(output, chineseFixture);
                ProbeWindowsDisplaySettings();
            }
            Console.WriteLine("Passed: SQLite, PNG/JPEG" + (checkWebp ? "/WebP" : "") + ", WPF gallery and viewer, albums, external preview and persisted location.");
            return 0;
        }

        // Read-only preflight on the disposable Windows runner. Do not modify
        // registry DPI values or assume a Settings change affects native window DPI.
        static void ProbeWindowsDisplaySettings() {
            const string script = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$uia = [System.Windows.Automation.AutomationElement]
$scope = [System.Windows.Automation.TreeScope]
Start-Process 'ms-settings:display'
$root = $null
for ($i = 0; $i -lt 20 -and !$root; $i++) {
    Start-Sleep -Milliseconds 400
    $settingsIds = @(Get-Process SystemSettings -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
    $children = $uia::RootElement.FindAll($scope::Children, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($node in $children) {
        $c = $node.Current
        if ($c.ProcessId -in $settingsIds -or
            ($c.ClassName -eq 'ApplicationFrameWindow' -and $c.Name -match '^(Settings|Display)
        // identical image root. Never feed one mode's WPF render state into the next.
        static void CaptureDesktopTextMatrix(string output, string sharedPictures) {
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var desktopFolder = Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR");
            var states = new[] { "auto-a", "gray-a", "gray-b", "auto-b" };
            foreach (string theme in new[] { "light", "dark" }) {
                foreach (string state in states) {
                    string run = theme + "-" + state;
                    string data = Path.Combine(output, "desktop-text-library", run);
                    var start = new System.Diagnostics.ProcessStartInfo(exe,
                        "\"" + data + "\" \"" + sharedPictures + "\" --desktop-text-process " + theme + " " +
                        (state.StartsWith("auto-", StringComparison.Ordinal) ? "auto" : "gray") + " " + run) {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    start.EnvironmentVariables["FRAMESHELF_DESKTOP_TEXT_DIR"] = Path.Combine(desktopFolder, "fresh", run);
                    start.EnvironmentVariables.Remove("FRAMESHELF_PREVIEW_DIR");
                    using (var child = System.Diagnostics.Process.Start(start)) {
                        Assert(child != null, "starts independent native text process " + run);
                        var stdout = child.StandardOutput.ReadToEndAsync();
                        var stderr = child.StandardError.ReadToEndAsync();
                        if (!child.WaitForExit(30000)) {
                            child.Kill();
                            throw new TimeoutException("Timed out capturing " + run);
                        }
                        Console.Write(stdout.GetAwaiter().GetResult());
                        Console.Error.Write(stderr.GetAwaiter().GetResult());
                        Assert(child.ExitCode == 0, "independent Windows text capture " + run + " (exit " + child.ExitCode + ")");
                    }
                }
            }
        }

        static int CaptureDesktopTextProcess(string data, string pictures, string theme, string mode, string run) {
            Assert(DesktopTextCapture.Enabled, "fresh capture needs a native desktop output folder");
            Assert(theme == "light" || theme == "dark", "recognized fixed capture theme");
            Assert(mode == "auto" || mode == "gray", "recognized fixed capture rendering mode");
            Assert(!Directory.Exists(data), "fresh capture has isolated library state");
            Program.ConfigureDpi();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Apply(theme == "dark", false);
            Theme.Styles();
            using (var library = new Library(data)) {
                library.SetPref("appearanceTheme", theme);
                library.AddRoot(pictures);
                library.Scan(System.Threading.CancellationToken.None);
                int count = library.List("recent").Count;
                Assert(count > 0, "shared synthetic root is not empty");
                var window = new MainWindow(library, null) { ShowInTaskbar = false, ShowActivated = true };
                Theme.Apply(theme == "dark", false);
                var shell = (Grid)window.Content;
                var rendering = mode == "gray" ? TextRenderingMode.Grayscale : TextRenderingMode.Auto;
                TextOptions.SetTextRenderingMode(shell, rendering);
                DesktopTextCapture.Prepare(window);
                window.Loaded += async (sender, e) => {
                    try {
                        var gallery = (ListBox)shell.FindName("Gallery");
                        var search = (TextBlock)shell.FindName("SearchHint");
                        var title = (TextBlock)shell.FindName("TitleText");
                        var recentButton = (Button)shell.FindName("RecentButton");
                        await WaitFor(() => {
                            window.UpdateLayout();
                            return window.IsActive && gallery.Items.Count == count && search.IsVisible &&
                                search.Text.Length > 0 && Descendant<TextBlock>(recentButton, t => t.Text == "最近添加") != null;
                        }, "fixed gallery view is active, populated, and has both Chinese text labels");
                        var recent = Descendant<TextBlock>(recentButton, t => t.Text == "最近添加");
                        Assert(Theme.Dark == (theme == "dark") && !Theme.HighContrast, "capture preserves requested theme");
                        Assert(TextOptions.GetTextRenderingMode(recent) == rendering &&
                            TextOptions.GetTextRenderingMode(search) == rendering,
                            "both measured small labels inherit the mode fixed before Show");
                        Assert(TextOptions.GetTextRenderingMode(title) == TextRenderingMode.Grayscale,
                            "title stays a candidate-independent control");
                        await Capture(window, "gallery", title, recent, search);
                        SaveFreshRegions(window, run, "gallery", title, recent, search);

                        Click((Button)shell.FindName("SettingsButton"));
                        var host = (ContentControl)shell.FindName("SettingsHost");
                        await WaitFor(() => host.IsVisible && host.Content is Grid, "settings is in the active window");
                        var nav = Logical<ListBox>(host.Content as Grid).Single(x => x.Name == "SettingsNav");
                        nav.SelectedIndex = 1;
                        var paths = Logical<ListBox>(host.Content as Grid).Single(x => x.Name == "ScanDirectories");
                        paths.SelectedItem = pictures;
                        window.UpdateLayout();
                        await WaitFor(() => {
                            window.UpdateLayout();
                            var item = paths.ItemContainerGenerator.ContainerFromItem(pictures);
                            return item != null && Descendant<TextBlock>(item, t => t.Text == pictures) != null;
                        }, "registered directory is realized and measured");
                        var row = (ListBoxItem)paths.ItemContainerGenerator.ContainerFromItem(pictures);
                        var pathLabel = Descendant<TextBlock>(row, t => t.Text == pictures);
                        Assert(pathLabel != null && TextOptions.GetTextRenderingMode(pathLabel) == rendering,
                            "settings path inherits the mode fixed before Show");
                        await Capture(window, "settings", nav, pathLabel);
                        SaveFreshRegions(window, run, "settings", pathLabel);
                        window.Close();
                        window.WaitForWork();
                        app.Shutdown(0);
                    } catch (Exception error) {
                        Console.Error.WriteLine(error);
                        app.Shutdown(1);
                    }
                };
                return app.Run(window);
            }
        }

        static void SaveFreshRegions(Window window, string run, string view, params TextBlock[] labels) {
            Assert(window.IsActive, "captures keep the FrameShelf window active");
            var folder = Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR");
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
                var lines = labels.Select(label => {
                    var corner = label.PointToScreen(new Point(0, 0));
                    var end = label.PointToScreen(new Point(label.ActualWidth, label.ActualHeight));
                    return FormattableString.Invariant($"{label.Name}\t{label.Text}\t{corner.X:F0}\t{corner.Y:F0}\t{end.X:F0}\t{end.Y:F0}");
                });
                File.WriteAllLines(Path.Combine(folder, view + "-regions.tsv"),
                    new[] { run + "\t" + process.Id, "name\ttext\tleft\ttop\tright\tbottom" }.Concat(lines));
            }
        }

        // Optional measurement, not a time threshold that can make CI flaky.
        static void MeasureIdleScans(string output) {
            const int count = 10000;
            byte[] photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aY2kAAAAASUVORK5CYII=");
            string root = Directory.CreateDirectory(Path.Combine(output, "pictures")).FullName;
            for (int group = 0; group < 20; group++) {
                string directory = Directory.CreateDirectory(Path.Combine(root, "batch-" + group)).FullName;
                for (int i = 0; i < count / 20; i++)
                    File.WriteAllBytes(Path.Combine(directory, "image-" + i + ".png"), photo);
            }
            using (var lib = new Library(Path.Combine(output, "benchmark-library")))
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
                lib.AddRoot(root);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Assert(!lib.Scan(System.Threading.CancellationToken.None), "initial benchmark scan completes");
                Console.WriteLine(FormattableString.Invariant($"idle-scan seed: {count} files, {clock.Elapsed.TotalMilliseconds:F1} ms"));
                Assert(lib.List("recent").Count == count, "benchmark has its full image count");
                long revision = lib.Revision;
                for (int i = 0; i < 10; i++) {
                    bool baseline = i % 2 == 0;
                    process.Refresh();
                    var cpu = process.TotalProcessorTime;
                    clock.Restart();
                    bool retry = lib.Scan(System.Threading.CancellationToken.None, verifyEveryRow: baseline);
                    clock.Stop();
                    process.Refresh();
                    var used = process.TotalProcessorTime - cpu;
                    Assert(!retry && lib.Revision == revision, "unchanged scan neither writes nor schedules retries");
                    Console.WriteLine(FormattableString.Invariant(
                        $"idle-scan {(baseline ? "baseline" : "candidate")} {i / 2}: {count} files, wall={clock.Elapsed.TotalMilliseconds:F1} ms, cpu={used.TotalMilliseconds:F1} ms"));
                }
            }
        }

        static void MeasureDuplicateSort(string output, string demo) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "repeat-pictures")).FullName;
            string[] samples = Directory.GetFiles(demo, "*.jpg");
            var token = System.Threading.CancellationToken.None;
            using (var library = new Library(Path.Combine(output, "sort-library"))) {
                for (int i = 0; i < 360; i++) File.Copy(samples[i % samples.Length], Path.Combine(folder, "picture-" + i + ".jpg"));
                library.AddRoot(folder);
                library.Scan(token);
                var photos = library.List("recent");
                var snapshot = DuplicateSearch.Run(photos, token);
                Assert(photos.Count == 360 && snapshot.Photos.Count == photos.Count, "benchmark compares 360 indexed copies");
                snapshot.Reorder(photos, GallerySort.Name);
                foreach (var sort in new[] {GallerySort.Name, GallerySort.Modified, GallerySort.Oldest, GallerySort.Largest, GallerySort.Newest}) {
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var full = DuplicateSearch.Run(GalleryQuery.Apply(photos, "", sort, FileAvailability.Duplicates), token);
                    double fullMs = timer.Elapsed.TotalMilliseconds;
                    timer.Restart();
                    snapshot = snapshot.Reorder(photos, sort);
                    double sortMs = timer.Elapsed.TotalMilliseconds;
                    Assert(snapshot.Photos.Select(p => p.Id).SequenceEqual(full.Photos.Select(p => p.Id)) &&
                        snapshot.Photos.Select(p => p.DuplicateGroup).SequenceEqual(full.Photos.Select(p => p.DuplicateGroup)) &&
                        snapshot.ExtraCopies.Select(p => p.Id).SequenceEqual(full.ExtraCopies.Select(p => p.Id)),
                        "in-memory order, groups and suggestions match a full scan for " + sort);
                    Console.WriteLine("duplicate sort {0}: rescan={1:F3} ms, reorder={2:F3} ms", sort, fullMs, sortMs);
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr reserved);

        static void CheckDuplicateJunction(string output) {
            string alias = Path.Combine(output, "duplicate-root-junction");
            if (Environment.GetEnvironmentVariable("FRAMESHELF_TEST_JUNCTION") != "1") return;
            string original = Path.Combine(output, "duplicate-real-root");
            Assert(Directory.Exists(original) && (File.GetAttributes(alias) & FileAttributes.ReparsePoint) != 0,
                "Windows smoke fixture has an actual directory junction");
            var token = System.Threading.CancellationToken.None;
            var path = Path.Combine(original, "only-copy.png");
            File.WriteAllBytes(path, new byte[] { 11, 4, 71 });
            var hash = Sha256(path);
            using (var lib = new Library(Path.Combine(output, "duplicate-junction-library"))) {
                lib.AddRoot(original);
                lib.AddRoot(alias);
                lib.Scan(token);
                var indexed = lib.List("recent");
                Assert(indexed.Count == 2 && indexed.Select(p => p.Id).Distinct().Count() == 2 &&
                    !string.IsNullOrEmpty(indexed[0].Identity) && indexed[0].Identity == indexed[1].Identity,
                    "explicit real and junction roots index two paths to one physical file");
                var review = DuplicateSearch.Run(indexed, token, indexedAliases: lib.AmbiguousFileIdentities());
                Assert(review.Groups == 0 && review.Skipped == 2,
                    "a Windows junction does not create a retained duplicate");
                bool refused = false;
                try { lib.Recycle(indexed[0].InDuplicateGroup(1)); }
                catch (IOException error) { refused = error.Message.Contains("其他路径"); }
                Assert(refused && Sha256(path).SequenceEqual(hash) &&
                    Sha256(Path.Combine(alias, "only-copy.png")).SequenceEqual(hash),
                    "rejecting a junction alias keeps the only original byte-for-byte");
            }
        }

        static void CheckDuplicateAliases(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "duplicate-aliases")).FullName;
            var token = System.Threading.CancellationToken.None;
            using (var lib = new Library(Path.Combine(output, "duplicate-aliases-library"))) {
                string source = Path.Combine(root, "source.png"), alias = Path.Combine(root, "alias.png"),
                    other = Path.Combine(root, "independent.png");
                File.WriteAllBytes(source, new byte[] {17, 31, 5});
                Assert(CreateHardLink(alias, source, IntPtr.Zero), "test fixture creates an NTFS hard link");
                File.Copy(source, other);
                var original = lib.Track(source);
                var linked = lib.Track(alias);
                var independent = lib.Track(other);
                Assert(original.Id != linked.Id && original.Identity == linked.Identity &&
                    original.Identity != independent.Identity, "separate indexed paths can share a physical identity");
                var all = DuplicateSearch.Run(new List<Photo> { original, linked, independent }, token);
                Assert(all.Groups == 0 && all.Skipped == 2, "aliases never count as independent keepers or excess copies");
                var scoped = new List<Photo> { independent, original };
                var filtered = DuplicateSearch.Run(scoped, token, indexedAliases: lib.AmbiguousFileIdentities());
                Assert(filtered.Groups == 0 && filtered.Skipped == 1, "the review also excludes aliases outside the current filter");
                filtered = DuplicateSearch.Run(scoped, token); // Simulate stale knowledge of the global index.
                Assert(filtered.Groups == 1 && filtered.ExtraCopies.Single().Id == original.Id,
                    "the indexed alias may be outside the current comparison scope");
                filtered.VerifyForRecycle(filtered.ExtraCopies, token);
                bool refused = false;
                try { lib.Recycle(filtered.ExtraCopies.Single()); }
                catch (IOException error) { refused = error.Message.Contains("其他路径"); }
                Assert(refused && File.Exists(source) && File.Exists(alias) && File.Exists(other),
                    "filesystem recycle rejects an alias hidden from the filtered review without modifying files");
            }
        }

        static void CheckDuplicates(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "duplicates")).FullName;
            var token = System.Threading.CancellationToken.None;
            using (var lib = new Library(Path.Combine(output, "duplicates-library"))) {
                var originals = new List<Photo>();
                foreach (int value in new[] { 9, 4, 1, 4, 9, 9, 4 }) {
                    string path = Path.Combine(root, "image-" + originals.Count + ".png");
                    var bytes = new byte[130000];
                    bytes[bytes.Length - 1] = (byte)value;
                    File.WriteAllBytes(path, bytes);
                    originals.Add(lib.Track(path));
                }
                File.Delete(originals[5].FilePath);
                originals[6].Missing = true;
                var found = DuplicateSearch.Run(originals, token);
                Assert(found.Groups == 2 && found.Skipped == 1 && found.Photos.Select(p => p.Id)
                    .SequenceEqual(new[] { 0, 4, 1, 3 }.Select(i => originals[i].Id)),
                    "duplicates group by full contents in input order, skipping missing and unreadable paths");
                Assert(found.Photos.Select(p => p.DuplicateGroup).SequenceEqual(new[] { 1, 1, 2, 2 }) &&
                    originals.All(p => p.DuplicateGroup == 0), "duplicate numbers never leak into the unfiltered gallery");
                Assert(MainWindow.RecyclePrompt(found.Photos.Take(3).ToList(), found.Photos).Contains("1 组") &&
                    !MainWindow.RecyclePrompt(found.Photos.Take(1).ToList(), found.Photos).Contains("全部副本"),
                    "recycle prompt warns only when all displayed copies of a group are selected");
                Assert(found.ExtraCopies.Select(p => p.Id).SequenceEqual(new[] { originals[4].Id, originals[3].Id }),
                    "copy suggestions leave the first item of each unstarred group alone");
                found.VerifyForRecycle(found.ExtraCopies, token);
                found.VerifyForRecycle(found.Photos, token); // A confirmed whole group of independent files remains valid.
                originals[4].Favorite = originals[1].Favorite = originals[3].Favorite = true;
                var starred = found.Reorder(originals, GallerySort.Newest);
                Assert(starred.ExtraCopies.Single().Id == originals[0].Id && !starred.ExtraCopies.Any(p => p.Favorite),
                    "all favorites are kept even when the first copy is not a favorite");
                originals[4].Favorite = originals[1].Favorite = originals[3].Favorite = false;
                using (File.Open(originals[0].FilePath, FileMode.Open, FileAccess.Write, FileShare.None)) {
                    var reversed = found.Reorder(originals.AsEnumerable().Reverse().ToList(), GallerySort.Newest);
                    Assert(reversed.Skipped == 1 && reversed.Photos.Count == 4 &&
                        reversed.ExtraCopies.Select(p => p.Id).SequenceEqual(new[] { originals[0].Id, originals[1].Id }),
                        "reordering uses the completed comparison without opening locked files");
                    bool unavailable = false;
                    try { found.VerifyForRecycle(found.ExtraCopies, token); }
                    catch (IOException) { unavailable = true; }
                    Assert(unavailable, "recycle preflight refuses an unreadable last keeper");
                    var locked = DuplicateSearch.Run(originals, token);
                    Assert(locked.Groups == 1 && locked.Skipped == 2, "a locked file cannot make a false duplicate pair");
                }
                var edited = originals[4];
                byte[] originalBytes = File.ReadAllBytes(edited.FilePath);
                var changedBytes = (byte[])originalBytes.Clone();
                changedBytes[0] ^= 1;
                File.WriteAllBytes(edited.FilePath, changedBytes);
                File.SetLastWriteTimeUtc(edited.FilePath, new DateTime(edited.Stamp, DateTimeKind.Utc));
                bool editedRejected = false;
                try { found.VerifyForRecycle(found.ExtraCopies, token); }
                catch (IOException) { editedRejected = true; }
                Assert(editedRejected && File.ReadAllBytes(edited.FilePath).SequenceEqual(changedBytes),
                    "preflight detects a changed selected file even with the same size and timestamp");
                File.WriteAllBytes(edited.FilePath, originalBytes);
                File.SetLastWriteTimeUtc(edited.FilePath, new DateTime(edited.Stamp, DateTimeKind.Utc));
                var reordered = found.Reorder(originals, GallerySort.Name);
                reordered.VerifyForRecycle(reordered.ExtraCopies, token);
                bool stopped = false;
                try { found.VerifyForRecycle(found.ExtraCopies, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { stopped = true; }
                Assert(stopped && File.Exists(edited.FilePath), "canceling duplicate preflight does not modify files");
                string replaced = originals[1].FilePath;
                File.Move(replaced, replaced + ".bak");
                File.Copy(replaced + ".bak", replaced);
                File.SetLastWriteTimeUtc(replaced, new DateTime(originals[1].Stamp, DateTimeKind.Utc));
                var stale = DuplicateSearch.Run(originals, token);
                Assert(stale.Groups == 1 && stale.Skipped == 2, "replaced files with matching metadata are skipped");
                bool canceled = false;
                try { DuplicateSearch.Run(originals, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled && lib.List("recent").Count == originals.Count, "a canceled comparison leaves library records intact");
            }
        }

        static void CheckSiblings(string output) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "preview-目录")).FullName;
            var token = System.Threading.CancellationToken.None;
            var paths = Enumerable.Range(0, 140).Select(i => Path.Combine(folder, "it's-" + i + ".png")).ToArray();
            byte[] image = Convert.FromBase64String(WorkflowPng);
            foreach (var path in paths) File.WriteAllBytes(path, image);
            File.WriteAllText(Path.Combine(folder, "skip.txt"), "ignored");
            using (var lib = new Library(Path.Combine(output, "preview-index"))) {
                var first = lib.PreviewFile(paths[10]);
                var favorite = lib.SetFavorite(lib.PreviewFile(paths[139]), true);
                var old = lib.SetFavorite(lib.PreviewFile(paths[2]), true);
                File.Move(paths[2], paths[2] + ".bak");
                File.Copy(paths[2] + ".bak", paths[2]);
                long before = lib.Revision;
                var items = lib.PreviewSiblings(first, token);
                Assert(items.Select(p => p.FilePath).SequenceEqual(paths) && ReferenceEquals(first, items[10]),
                    "multiple preview batches retain natural order, ignore non-images and keep the active photo");
                Assert(items[139].Favorite && items[139].Id == favorite.Id && items[2].Id == null && !items[2].Favorite,
                    "preview batches preserve indexed favorites but never transfer them to replacement files");
                Assert(items[1].Size == image.Length && items[1].Stamp == File.GetLastWriteTimeUtc(paths[1]).Ticks &&
                    lib.Revision == before && lib.List("recent").Count == 2 && lib.ById(old.Id).Favorite,
                    "preview metadata is accurate and opening neighbors never imports them");
                bool canceled = false;
                try { lib.PreviewSiblings(first, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled, "navigating away cancels sibling enumeration");
            }
        }

        static void MeasureSiblings(string output) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "preview-benchmark")).FullName;
            var token = System.Threading.CancellationToken.None;
            byte[] image = Convert.FromBase64String(WorkflowPng);
            for (int i = 0; i < 2000; i++) File.WriteAllBytes(Path.Combine(folder, i + ".png"), image);
            using (var lib = new Library(Path.Combine(output, "preview-benchmark-index"))) {
                var first = lib.PreviewFile(Path.Combine(folder, "0.png"));
                for (int pass = 0; pass < 10; pass++) {
                    bool baseline = pass % 2 == 0;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var photos = baseline ? Directory.EnumerateFiles(folder).Where(Library.Supported)
                        .OrderBy(Path.GetFileName, FileNameOrder.Logical).ThenBy(p => p, StringComparer.Ordinal)
                        .Select(p => p == first.FilePath ? first : lib.PreviewFile(p)).ToList()
                        : lib.PreviewSiblings(first, token);
                    timer.Stop();
                    Assert(photos.Count == 2000 && photos[10].Name == "10.png", "complete ordered filmstrip");
                    Console.WriteLine(FormattableString.Invariant(
                        $"siblings {(baseline ? "individual" : "batch")} {pass / 2}: wall={timer.Elapsed.TotalMilliseconds:F1} ms"));
                }
            }
        }

        static void CheckBatchScan(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "batch-import")).FullName;
            string home = Path.Combine(output, "batch-import-library");
            var token = System.Threading.CancellationToken.None;
            var paths = Enumerable.Range(0, 70).Select(i => Path.Combine(root, i + ".png")).ToArray();
            byte[] bytes = Convert.FromBase64String(WorkflowPng);
            foreach (string path in paths) File.WriteAllBytes(path, bytes);
            using (var lib = new Library(home)) {
                lib.AddRoot(root);
                using (File.Open(paths[10], FileMode.Open, FileAccess.Write, FileShare.None)) {
                    Assert(lib.Scan(token), "an unfinished file requests another scan");
                    Assert(lib.List("recent").Count == paths.Length - 1 && lib.ByPath(paths[10]) == null,
                        "other files import exactly once across batch boundaries and a locked file");
                }
                Assert(!lib.Scan(token) && lib.List("recent").Count == paths.Length, "retry imports only the previously locked file");
                long version = lib.Revision;
                Assert(!lib.Scan(token) && version == lib.Revision, "an unchanged batched library stays idle");
                bool canceled = false;
                try { lib.Scan(new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled && version == lib.Revision, "a canceled scan leaves the library unchanged");
            }
        }

        static void CheckWatchPaths(string output, string demo) {
            string home = Path.Combine(output, "watch-library");
            string root = Directory.CreateDirectory(Path.Combine(output, "watch-root")).FullName;
            string nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
            string outside = Directory.CreateDirectory(root + "-other").FullName;
            string source = Path.Combine(demo, "study-1.jpg");
            string inside = Path.Combine(nested, "inside.jpg");
            string external = Path.Combine(outside, "outside.jpg");
            File.Copy(source, inside);
            File.Copy(source, external);
            using (var lib = new Library(home)) {
                lib.AddRoot(root);
                lib.Track(inside);
                var initial = lib.WatchPaths();
                Assert(initial.Count == 1 && initial[root], "a recursive watcher covers all nested pictures");
                long before = lib.Revision;
                lib.SetPref("viewer", "test-id");
                Assert(lib.Revision != before && ReferenceEquals(initial, lib.WatchPaths()),
                    "viewing preferences still trigger backups without rebuilding watch paths");
                lib.Track(external);
                var expanded = lib.WatchPaths();
                Assert(expanded.Count == 2 && !expanded[outside], "a sibling with a common prefix needs its own nonrecursive watcher");
                File.Delete(external);
                lib.Scan(System.Threading.CancellationToken.None);
                Assert(lib.ByPath(external).Missing && !lib.WatchPaths()[outside], "missing external pictures keep a watcher");
                using (var other = new Library(home)) {
                    other.RemoveRoot(root);
                    var reduced = lib.WatchPaths();
                    Assert(!reduced.ContainsKey(root) && !reduced[nested], "another connection changing roots invalidates the watch list");
                    other.ForgetMissing(other.ByPath(external).Id);
                    Assert(!lib.WatchPaths().ContainsKey(outside), "removing a directory's last record releases its watch");
                }
            }
        }

        static void CheckGalleryQuery() {
            var newest = new Photo { FilePath = Path.Combine("旅行", "Sunrise.JPG"), Added = 3, Stamp = 10, Size = 11 };
            var portrait = new Photo { FilePath = Path.Combine("旅行", "Portrait.jpg"), Added = 2, Stamp = 20, Size = 30, Missing = true };
            var oldest = new Photo { FilePath = Path.Combine("参考", "Archive.png"), Added = 1, Stamp = 30, Size = 20 };
            var numbered = new List<Photo> {
                new Photo { FilePath = Path.Combine("旅行", "相册-10.jpg") },
                new Photo { FilePath = Path.Combine("旅行", "相册-2.jpg") },
                new Photo { FilePath = Path.Combine("旅行", "相册-1.jpg") }
            };
            Assert(GalleryQuery.Apply(numbered, "", GallerySort.Name, FileAvailability.All)
                .SequenceEqual(new[] { numbered[2], numbered[1], numbered[0] }), "gallery sorts numbered file names as 1, 2, 10");
            var city = new Photo { FilePath = @"D:\旅行\Tokyo Night 01.JPG" };
            var other = new Photo { FilePath = @"D:\Tokyo Night\旅行 01.jpg.png" };
            var split = new Photo { FilePath = @"D:\旅行\Tokyo 01 Night.jpg" };
            var album = new List<Photo> { city, other, split };
            Assert(GalleryQuery.Apply(album, "folder:旅行 NAME:\"tokyo night\" ext:.jpg 01", GallerySort.Newest, FileAvailability.All).Single() == city,
                "scoped search combines phrases, extension and plain terms");
            Assert(GalleryQuery.Apply(album, "name:旅行 folder:\"Tokyo Night\" ext:png", GallerySort.Newest, FileAvailability.All).Single() == other,
                "file and folder terms search separate parts of the path");
            Assert(GalleryQuery.Apply(album, "ext:jpg", GallerySort.Newest, FileAvailability.All).SequenceEqual(new[] { city, split }),
                "extension matches only the final suffix");
            Assert(GalleryQuery.Apply(album, "\"Tokyo Night", GallerySort.Newest, FileAvailability.All).SequenceEqual(new[] { city, other }),
                "typing an unfinished phrase keeps contiguous matches");
            Assert(GalleryQuery.Apply(album, @"""D:\旅行\Tokyo Night 01.JPG""", GallerySort.Newest, FileAvailability.All).Single() == city,
                "quoted Windows paths retain the drive letter");
            var photos = new List<Photo> { newest, portrait, oldest };
            Assert(GalleryQuery.Apply(photos, "  .jpg  旅行\t", GallerySort.Name, FileAvailability.All).SequenceEqual(new[] { portrait, newest }),
                "gallery search combines folder and file terms independently of case and sorts by name");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Oldest, FileAvailability.Available).SequenceEqual(new[] { oldest, newest }), "gallery filters available files before sorting");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Largest, FileAvailability.Missing).Single() == portrait, "gallery finds missing originals");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Largest, FileAvailability.All).SequenceEqual(new[] { portrait, oldest, newest }), "gallery sorts by length");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Modified, FileAvailability.All).SequenceEqual(new[] { oldest, portrait, newest }), "gallery sorts by modification date");
        }

        static void CheckThumbnailDimensions(string output) {
            var path = Path.Combine(output, "portrait.png");
            var tall = BitmapSource.Create(80, 1280, 96, 96, PixelFormats.Gray8, null, new byte[80 * 1280], 80);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(tall));
            using (var stream = File.Create(path)) encoder.Save(stream);
            var thumb = Imaging.Decode(path, 320);
            Assert(thumb.PixelHeight == 320 && thumb.PixelWidth == 20, "portrait thumbnail constrains its long edge and keeps aspect ratio");
            Assert(Imaging.Decode(path, 0).PixelHeight == 1280, "large viewer decodes the original resolution");
        }

        static void CheckJpegOrientation(string output) {
            // Eight orientations on asymmetric luminance quadrants; both dimensions and flips matter.
            const int width = 640, height = 480;
            byte[] pixels = new byte[width * height];
            byte[] shades = { 32, 82, 163, 227 };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = shades[(y < height / 2 ? 0 : 2) + (x < width / 2 ? 0 : 1)];
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, pixels, width);
            int[,] cornerOrder = {{0,1,2,3},{1,0,3,2},{3,2,1,0},{2,3,0,1},{0,2,1,3},{2,0,3,1},{3,1,2,0},{1,3,0,2}};
            for (ushort orientation = 1; orientation <= 8; orientation++) {
                string path = Path.Combine(output, "exif-" + orientation + ".jpg");
                var metadata = new BitmapMetadata("jpg");
                metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
                var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
                encoder.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
                using (var file = File.Create(path)) encoder.Save(file);
                var original = Sha256(path);
                foreach (int edge in new[] { 0, 320 }) {
                    var bitmap = new FormatConvertedBitmap(Imaging.Decode(path, edge), PixelFormats.Gray8, null, 0);
                    int longSide = edge == 0 ? width : edge, shortSide = edge == 0 ? height : 240;
                    Assert(bitmap.PixelWidth == (orientation >= 5 ? shortSide : longSide)
                        && bitmap.PixelHeight == (orientation >= 5 ? longSide : shortSide), "EXIF dimensions " + orientation + " at " + edge);
                    var pixel = new byte[1];
                    for (int corner = 0; corner < 4; corner++) {
                        int x = bitmap.PixelWidth * (corner % 2 == 0 ? 1 : 3) / 4;
                        int y = bitmap.PixelHeight * (corner < 2 ? 1 : 3) / 4;
                        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 1, 0);
                        Assert(Math.Abs(pixel[0] - shades[cornerOrder[orientation - 1, corner]]) <= 6,
                            "EXIF corner " + corner + " maps correctly in orientation " + orientation + " at " + edge);
                    }
                }
                Assert(original.SequenceEqual(Sha256(path)), "EXIF display leaves the original JPEG untouched");
            }
        }

        static async Task MeasureThumbnails(string output, string demo) {
            var token = System.Threading.CancellationToken.None;
            var root = Path.Combine(output, "thumbs");
            var cache = new ThumbnailCache(root);
            var photos = Directory.GetFiles(demo, "*.jpg").Select(Photo.Temporary).ToArray();
            Assert(photos.Length > 0, "thumbnail benchmark has sample files");
            foreach (var photo in photos) {
                photo.Id = Guid.NewGuid().ToString("N");
                await cache.Load(photo, token);
                await Imaging.LoadThumbnail(photo, root, token);
            }
            // Compare repeat visits with a warm disk cache, excluding the initial decode and writes.
            for (int pass = 0; pass < 10; pass++) {
                bool memory = pass % 2 != 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int repeat = 0; repeat < 20; repeat++) {
                    foreach (var photo in photos) {
                        var bitmap = memory ? await cache.Load(photo, token) : await Imaging.LoadThumbnail(photo, root, token);
                        if (bitmap == null) throw new InvalidOperationException("Missing thumbnail");
                    }
                }
                clock.Stop();
                Console.WriteLine(FormattableString.Invariant(
                    $"thumbnails {(memory ? "memory" : "disk")} {pass / 2}: {photos.Length * 20} loads, wall={clock.Elapsed.TotalMilliseconds:F3} ms"));
            }
        }

        static async Task CheckMemoryThumbnails(string output) {
            string root = Path.Combine(output, "memory-thumbnails");
            var token = System.Threading.CancellationToken.None;
            var photos = Enumerable.Range(0, 3).Select(i => {
                var photo = Photo.Temporary(Path.Combine(output, "portrait.png"));
                photo.Id = Guid.NewGuid().ToString("N");
                return photo;
            }).ToArray();
            var cache = new ThumbnailCache(root, 2 * 20 * 320 * 4);
            var first = await cache.Load(photos[0], token);
            var second = await cache.Load(photos[1], token);
            photos[0].Favorite = true;
            Assert(ReferenceEquals(first, await cache.Load(photos[0], token)), "favorite changes reuse decoded thumbnails");
            await cache.Load(photos[2], token);
            Assert(ReferenceEquals(first, await cache.Load(photos[0], token)), "recent thumbnail survives cache pressure");
            Assert(!ReferenceEquals(second, await cache.Load(photos[1], token)), "least recently used thumbnail is evicted");
            photos[0].Stamp++;
            var updated = await cache.Load(photos[0], token);
            Assert(!ReferenceEquals(first, updated), "new file version invalidates decoded thumbnail");
            bool canceled = false;
            try { await cache.Load(photos[0], new System.Threading.CancellationToken(true)); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled, "cancellation wins even on a thumbnail memory hit");
            photos[0].Missing = true;
            Assert(!ReferenceEquals(updated, await cache.Load(photos[0], token)), "missing originals use durable previews");
            photos[0].Missing = false;
            var small = new ThumbnailCache(root, 1);
            Assert(!ReferenceEquals(await small.Load(photos[0], token), await small.Load(photos[0], token)),
                "oversized thumbnails bypass the memory cache");
        }

        static void CheckThumbnailCache(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "thumbnail-cache")).FullName;
            string original = Path.Combine(output, "portrait.png");
            string id = Guid.NewGuid().ToString("N");
            var photo = Photo.Temporary(original);
            photo.Id = id;
            photo.Stamp = 1;
            string legacy = Path.Combine(root, id + "-1.png");
            File.Copy(original, legacy);
            var token = System.Threading.CancellationToken.None;
            photo.Missing = true;
            Assert(Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult()?.PixelHeight == 320,
                "a missing image keeps its legacy cached preview");
            photo.Missing = false;
            var first = Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            string directory = Path.Combine(root, id);
            string old = Directory.GetFiles(directory, "1-*.png").Single();
            Assert(first.PixelHeight == 320 && !File.Exists(legacy), "thumbnail upgrades into its own directory");
            photo.Stamp = 2;
            var next = Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            string current = Directory.GetFiles(directory, "2-*.png").Single();
            Assert(next.PixelHeight == 320 && File.Exists(current) && !File.Exists(old), "updated thumbnails remove older versions");
            photo.Stamp = 1;
            Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            Assert(File.Exists(current), "an older queued decode cannot remove a newer thumbnail");
        }

        // 1x1 PNG with a ComfyUI-style workflow tEXt chunk and valid PNG CRCs.
        const string WorkflowPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAALnRFWHR3b3JrZmxvdwB7Im5vZGVzIjpbXSwibGlua3MiOltdLCJ2ZXJzaW9uIjowLjR950QdDAAAAAxJREFUeJxj+M/AAAADAQEAyf6S7wAAAABJRU5ErkJggg==";

        static byte[] Sha256(string path) {
            using (var stream = File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return sha.ComputeHash(stream);
        }

        static void CheckFavoriteUndo(string output, string fixtures) {
            using (var library = new Library(Path.Combine(output, "favorite-undo"))) {
                string first = library.Track(Path.Combine(fixtures, "样本-1.jpg")).Id;
                string second = library.Track(Path.Combine(fixtures, "样本-2.jpg")).Id;
                string album = library.AddAlbum("作品");
                string removed = library.AddAlbum("临时");
                library.GroupMany(new[] { album, removed }, new[] { first });
                var added = library.Favorite(new[] { first, second }, true);
                Assert(library.UndoFavorite(added) && !library.ById(second).Favorite && library.ById(first).Favorite &&
                    library.List(album).Single().Id == first, "undo of mixed selection leaves pre-existing favorites untouched");
                var unstar = library.Favorite(new[] { first }, false);
                library.DeleteAlbum(removed);
                Assert(library.UndoFavorite(unstar) && library.List(album).Single().Id == first && library.Albums().Count == 1,
                    "undo restores remaining album membership without recreating deleted albums");
                var another = library.Favorite(new[] { second }, true);
                using (var other = new Library(library.Home)) other.Group(album, new[] { second }, true);
                Assert(!library.UndoFavorite(another) && library.List(album).Count == 2,
                    "undo never removes a newer album assignment from another window");
            }
        }

        static void CheckFavoritePreservesWorkflow(string output) {
            string original = Path.Combine(output, "workflow.png");
            File.WriteAllBytes(original, Convert.FromBase64String(WorkflowPng));
            byte[] before = Sha256(original);
            string data = Path.Combine(output, "workflow-library");
            string id;
            using (var library = new Library(data)) {
                var photo = library.SetFavorite(Photo.Temporary(original), true);
                id = photo.Id;
                Assert(photo.Favorite, "external workflow PNG can be favorited");
                Imaging.LoadThumbnail(photo, Path.Combine(data, "thumbs"), System.Threading.CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            using (var library = new Library(data))
                Assert(library.List("favorites").Single().Id == id, "workflow PNG favorite persists after reopening");
            Assert(before.SequenceEqual(Sha256(original)),
                "favoriting and generating a thumbnail preserve the PNG byte for byte, including its workflow");
        }

        static void CheckReleaseSource(string output){
            string folder=Directory.CreateDirectory(Path.Combine(output,"版本发布")).FullName;
            var source=new ReleaseSource(folder);
            string index=Path.Combine(folder,ReleaseSource.IndexName);
            Version next=new Version(ReleaseSource.Current.Major,ReleaseSource.Current.Minor,ReleaseSource.Current.Build+1);
            File.WriteAllText(index,next.ToString());
            try {source.ReadAsync().GetAwaiter().GetResult();throw new InvalidOperationException("Missing package accepted.");}
            catch(FileNotFoundException){}
            File.WriteAllBytes(source.Package(next),new byte[]{1});
            Assert(source.ReadAsync().GetAwaiter().GetResult()>ReleaseSource.Current,"newer release is detected in the configured folder");
            File.WriteAllText(index,ReleaseSource.Current.ToString());
            File.WriteAllBytes(source.Package(ReleaseSource.Current),new byte[]{1});
            Assert(source.ReadAsync().GetAwaiter().GetResult()==ReleaseSource.Current,"current release will not prompt");
            File.WriteAllText(index,"invalid");
            try {source.ReadAsync().GetAwaiter().GetResult();throw new InvalidOperationException("Invalid release accepted.");}
            catch(IOException){}
            var https=new ReleaseSource("https://example.invalid/releases/"+ReleaseSource.IndexName);
            Assert(https.Package(new Version(1, 1, 8)) == "https://example.invalid/releases/FrameShelf-1.1.8-x64.msi",
                "legacy releases keep their MSI path");
            Assert(https.Package(new Version(1, 1, 9)) == "https://example.invalid/releases/FrameShelf-1.1.9-x64-Setup.exe" &&
                   https.Package(new Version(1, 1, 10)) == "https://example.invalid/releases/FrameShelf-1.1.10-x64-Setup.exe",
                "Inno launches stay on the configured release origin");
        }

        static IEnumerable<T> Logical<T>(DependencyObject root) where T : DependencyObject {
            if (root is T match) yield return match;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var descendant in Logical<T>(child)) yield return descendant;
        }

        static async Task CheckSettings(MainWindow owner, Library library, string backupFolder) {
            var shell = (Grid)owner.Content;
            var settings = (Button)shell.FindName("SettingsButton");
            var host = (ContentControl)shell.FindName("SettingsHost");
            var galleryPage = (Grid)shell.FindName("LibraryPage");
            var handle = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            Click(settings);
            await WaitFor(() => host.IsVisible && host.Content is Grid, "Settings replaces the gallery in the main window");
            var layout = (Grid)host.Content;
            Assert(!ApplicationCommands.Open.CanExecute(null, host), "the picture-open shortcut is ignored while Settings is active");
            Assert(layout.Name == "SettingsLayout" && !galleryPage.IsVisible &&
                new System.Windows.Interop.WindowInteropHelper(owner).Handle == handle &&
                !owner.OwnedWindows.OfType<Window>().Any(x => x.IsVisible), "Settings uses the original native window, not a dialog");
            var nav=Logical<ListBox>(layout).Single(x => x.Name == "SettingsNav");
            var body=Logical<ContentControl>(layout).Single(x => x.Name == "SettingsBody");
            Assert(nav.Items.Count==5 && nav.SelectedIndex==0, "settings opens on Appearance with five categories");
            var theme=Logical<ListBox>(body).Single(x => x.Name == "AppearanceTheme");
            var density=Logical<ListBox>(body).Single(x => x.Name == "AppearanceDensity");
            var film=Logical<CheckBox>(body).Single(x => x.Name == "AppearanceFilm");
            theme.SelectedIndex=2;
            Assert(Theme.Dark && library.Pref("appearanceTheme")=="dark","dark theme applies immediately and is saved");
            await Capture(owner, "settings-dark");
            theme.SelectedIndex=1;
            density.SelectedIndex=2;
            ((IToggleProvider)new CheckBoxAutomationPeer(film).GetPattern(PatternInterface.Toggle)).Toggle();
            await WaitFor(() => library.Pref("viewerFilm")=="0", "filmstrip preference applies and is saved");
            Assert(!Theme.Dark && library.Pref("appearanceTheme")=="light" && library.Pref("galleryDensity")=="2",
                "light theme and gallery density persist from Appearance");
            Assert(((ListBox)((Grid)owner.Content).FindName("Film")).Visibility == Visibility.Collapsed,
                "filmstrip preference takes effect immediately");
            Assert(((SolidColorBrush)layout.Background).Color == Colors.White,
                "the settings canvas shares the gallery background");
            await Capture(owner, "settings-light");
            var captions = Logical<CheckBox>(body).Single(x => x.Name == "AppearanceCaptions");
            var automation = (IToggleProvider)new CheckBoxAutomationPeer(captions).GetPattern(PatternInterface.Toggle);
            automation.Toggle();
            Assert(library.Pref("photosOnly") == "1", "settings switch and gallery use the same caption preference");
            automation.Toggle();
            Assert(library.Pref("photosOnly") == "0", "settings can return to normal gallery captions");
            var root = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(backupFolder), new string('长', 85))).FullName;
            library.AddRoot(root);
            nav.SelectedIndex=1;
            var paths = Logical<ListBox>(body).Single(x => x.Name == "ScanDirectories");
            var surface = Logical<Border>(body).Single(x => x.Name == "ScanDirectorySurface");
            var add = Logical<Button>(body).Single(b => b.Name == "AddScanDirectory");
            Assert(add.IsEnabled && paths.Items.Cast<string>().Contains(root), "Library category includes the Add Folder control and shows registered sources");
            paths.SelectedItem = root;
            owner.UpdateLayout();
            var row = (ListBoxItem)paths.ItemContainerGenerator.ContainerFromItem(root);
            var pathText = Descendant<TextBlock>(row);
            Assert(pathText.TextWrapping == TextWrapping.Wrap && Equals(pathText.ToolTip, root), "scan directory paths wrap and expose their full text");
            Assert(Equals(surface.Background, Theme.Brush("Base")) && Equals(row.Foreground, Theme.Brush("Ink")), "source list matches the light settings palette");
            Theme.Apply(true, false);
            Assert(Equals(surface.Background, Theme.Brush("Base")) && Equals(paths.Background, Brushes.Transparent) &&
                Equals(row.Foreground, Theme.Brush("Ink")), "scan directory panel and selected path follow the dark palette without a white surface");
            await Capture(owner, "settings-sources-dark", nav, pathText);
            if (DesktopTextCapture.Enabled && pathText != null) {
                var measured = new FrameworkElement[] { nav, pathText };
                await CaptureVariant(owner, "settings-sources-dark-gray", new FrameworkElement[] { pathText },
                    TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, measured);
                await Capture(owner, "settings-sources-dark-restored", measured);
            }
            Theme.Apply(false, true);
            Assert(((SolidColorBrush)surface.Background).Color == SystemColors.WindowColor &&
                ((SolidColorBrush)row.Foreground).Color == SystemColors.WindowTextColor, "scan directory controls follow Windows high contrast");
            Theme.Apply(false, false);
            nav.SelectedIndex=2;
            var buttons=Logical<Button>(body).Select(b=>b.Content as string).ToList();
            Assert(buttons.Contains("立即备份") && buttons.Contains("从备份恢复…") && buttons.Contains("更改位置…"),"backup category exposes backup and restore controls");
            Assert(Logical<TextBlock>(body).Any(t=>t.Text==Path.Combine(backupFolder,"library.sqlite")),"settings shows configured backup path");
            nav.SelectedIndex=4;
            var text = Logical<TextBlock>(body).Single(t => t.Text.StartsWith("当前版本 "));
            string sha = Environment.GetEnvironmentVariable("GITHUB_SHA");
            Assert(text.Text.Contains(ReleaseSource.Current.ToString()) && text.Text.Contains("Windows x64"),
                "About shows the local executable version and architecture without checking for updates");
            if (sha != null && System.Text.RegularExpressions.Regex.IsMatch(sha, "^[a-fA-F0-9]{40}$"))
                Assert((string)text.ToolTip == sha.ToLowerInvariant() && text.Text.Contains(sha.Substring(0,8).ToLowerInvariant()),
                    "About identifies the exact CI build");
            Assert(Logical<Button>(body).Any(b=>Equals(b.Content,"复制版本信息")), "About offers version copying");
            Click(Logical<Button>(body).Single(b=>Equals(b.Content,"版本与更新…")));
            await WaitFor(() => nav.SelectedIndex==3, "About opens Updates in the same window");
            Assert(Logical<Button>(body).Any(b=>Equals(b.Content,"保存并检查")), "Updates exposes the source and check controls");
            nav.SelectedIndex=0;
            Assert(theme.SelectedIndex==1 && density.SelectedIndex==2 && film.IsChecked==false,"category navigation retains appearance choices");
            theme.SelectedIndex=0;
            double wide = owner.Width;
            try {
                owner.Width = owner.MinWidth;
                owner.UpdateLayout();
                var navBounds = nav.TransformToAncestor(layout).TransformBounds(new Rect(nav.RenderSize));
                var bodyBounds = body.TransformToAncestor(layout).TransformBounds(new Rect(body.RenderSize));
                Assert(navBounds.Right <= bodyBounds.Left && bodyBounds.Right <= layout.ActualWidth && bodyBounds.Width >= 325,
                    "minimum width keeps the settings navigation and controls side by side");
            } finally { owner.Width = wide; owner.UpdateLayout(); }
            var back = Logical<Button>(layout).Single(x => x.Name == "SettingsBack");
            Click(back);
            await WaitFor(() => !host.IsVisible && galleryPage.IsVisible, "Back returns to the same gallery");
            Click((Button)shell.FindName("UpdateNotice"));
            await WaitFor(() => host.IsVisible && Logical<ListBox>((Grid)host.Content).Any(x => x.Name == "SettingsNav" && x.SelectedIndex == 3),
                "the gallery update notice opens the embedded Updates category");
            var updateNav = Logical<ListBox>((Grid)host.Content).Single(x => x.Name == "SettingsNav");
            updateNav.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(updateNav),
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
            await WaitFor(() => !host.IsVisible && galleryPage.IsVisible, "Escape returns from the embedded settings page");
        }

        static async Task CheckSettingsReturn(Grid shell, ListBox gallery) {
            var search = (TextBox)shell.FindName("SearchBox");
            var host = (ContentControl)shell.FindName("SettingsHost");
            search.Text = "样本";
            await WaitFor(() => gallery.Items.Count > 20 && gallery.Items.OfType<Photo>().All(p => p.Name.Contains("样本")),
                "gallery has a multi-row search result");
            Press(gallery, Key.End);
            var selected = gallery.SelectedItem as Photo;
            var tiles = Descendant<Tiles>(gallery);
            await WaitFor(() => selected != null && tiles.FirstIndex > 0, "gallery is scrolled before opening settings");
            await Task.Delay(110);
            int first = tiles.FirstIndex;
            string selectedId = selected.Id;
            Click((Button)shell.FindName("SettingsButton"));
            await WaitFor(() => host.IsVisible, "settings opens over an already scrolled and filtered gallery");
            Click(Logical<Button>((Grid)host.Content).Single(x => x.Name == "SettingsBack"));
            await WaitFor(() => !host.IsVisible, "the gallery becomes visible after leaving settings");
            await WaitFor(() => search.Text == "样本" && (gallery.SelectedItem as Photo)?.Id == selectedId,
                "returning from settings preserves gallery search and selection");
            await WaitFor(() => Descendant<Tiles>(gallery)?.FirstIndex == first,
                "returning from settings preserves scrolled gallery position");
            Click((Button)shell.FindName("ClearSearch"));
        }

        static void CheckBackup(string output,string fixtureRoot){
            string file=Path.Combine(fixtureRoot,"样本-1.jpg");
            string backup=Path.Combine(output,"E盘备份示例","library.sqlite");
            string id, album, second;
            long date;
            using(var lib=new Library(Path.Combine(output,"backup-source"))){
                var photo=lib.Track(file);id=photo.Id;date=photo.Added;
                album=lib.AddAlbum("已备份收藏夹");
                second=lib.AddAlbum("另一个收藏夹");
                lib.GroupMany(new[]{album,second},new[]{id});
                lib.AddRoot(fixtureRoot);
                lib.SetPref("page",album);lib.SetPref("viewer",id);lib.SetPref("anchor:"+album,id);
                long saved=lib.Backup(backup);
                Assert(saved==lib.Revision,"backup revision matches the committed snapshot");
                lib.SetPref("viewer","");
                lib.Backup(backup);
                var before=File.ReadAllBytes(backup);
                lib.SetPref("viewer",id);
                using(var locked=new FileStream(backup,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    try { lib.Backup(backup); throw new InvalidOperationException("Backup should fail while destination is locked."); }
                    catch(IOException) { }
                    Assert(before.SequenceEqual(File.ReadAllBytes(backup)),"failed backup retains previous bytes");
                }
                lib.Backup(backup);
                Assert(!Directory.GetFiles(Path.GetDirectoryName(backup),"*.tmp").Any(),"backup retries leave no temporary files");
            }
            using(var clean=new Library(Path.Combine(output,"backup-reinstalled"))){
                Assert(!clean.HasBackupContent,"fresh library is skipped by automatic backup");
                var originalBackup=File.ReadAllBytes(backup);
                clean.AddAlbum("本地收藏夹");
                try { clean.Backup(backup);throw new InvalidOperationException("Foreign backup should be protected."); }
                catch(IOException) { }
                Assert(originalBackup.SequenceEqual(File.ReadAllBytes(backup)),"fresh installation protects an existing backup");
                string invalid=Path.Combine(output,"invalid.sqlite");File.WriteAllText(invalid,"invalid");
                try { clean.Restore(invalid);throw new InvalidOperationException("Invalid restore should fail."); }
                catch(IOException) { }
                Assert(clean.Albums().Single()[1]=="本地收藏夹","corrupt backup leaves live library intact");
                string previous=clean.Restore(backup);
                Assert(File.Exists(previous),"replacing a library retains a pre-restore snapshot");
                Assert(originalBackup.SequenceEqual(File.ReadAllBytes(backup)),"restoring leaves the source snapshot intact");
                Assert(clean.List(album).Single().Id==id && clean.List(second).Single().Id==id && clean.ById(id).Added==date
                    && clean.ById(id).Favorite && clean.ById(id).FilePath==file,"restore retains original path, date, favorites, and both album links");
                Assert(clean.Roots().Single()==fixtureRoot && clean.Pref("page")==album && clean.Pref("viewer")==id
                    && clean.Pref("anchor:"+album)==id,"restore retains root and browsing location");
                clean.Backup(backup);
                using(var old=new Library(Path.Combine(output,"backup-check-previous"))){
                    old.Restore(previous);
                    Assert(old.Albums().Single()[1]=="本地收藏夹","pre-restore snapshot opens independently");
                }
            }
        }

        static void CheckUpgradeAndRecovery(string output,string fixtureRoot) {
            string home=Directory.CreateDirectory(Path.Combine(output,"legacy")).FullName;
            string oldPath=Path.Combine(home,"legacy.jpg");
            File.Copy(Path.Combine(fixtureRoot,"样本-1.jpg"),oldPath);
            string dbPath=Path.Combine(home,"library.sqlite");
            string id, album;
            long added;
            using(var lib=new Library(home)){
                var pic=lib.Track(oldPath);id=pic.Id;added=pic.Added;
                album=lib.AddAlbum("迁移测试");lib.Group(album,new[]{id},true);
            }
            using(var db=new Database(dbPath)){
                db.Run("PRAGMA foreign_keys=OFF");
                db.Transaction(delegate{
                    db.Run("CREATE TABLE legacy(id TEXT PRIMARY KEY,path TEXT COLLATE NOCASE UNIQUE NOT NULL,favorite INTEGER NOT NULL DEFAULT 0,missing INTEGER NOT NULL DEFAULT 0,stamp INTEGER,size INTEGER,added INTEGER,identity TEXT)");
                    db.Run("INSERT INTO legacy SELECT * FROM photos");db.Run("DROP TABLE photos");
                    db.Run("ALTER TABLE legacy RENAME TO photos");db.Run("PRAGMA user_version=1");
                });
            }
            using(var migrated=new Library(home)){
                var member=migrated.List(album).Single();
                Assert(member.Id==id && member.Favorite && member.Added==added,"v1 schema upgrade preserves album membership and dates");
            }
            string destination=Path.Combine(home,"moved.jpg");
            using(var db=new Database(dbPath))db.Run("INSERT INTO pending VALUES(?,?,?)",id,oldPath,destination);
            File.Move(oldPath,destination);
            using(var busy=new FileStream(destination,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            using(var waiting=new Library(home)){
                Assert(waiting.List(album).Single().Id==id,"busy file does not prevent opening the library");
            }
            using(var reopened=new Library(home)){
                Assert(reopened.ByPath(destination)?.Id==id && reopened.List(album).Single().Added==added,"restart reconciles interrupted physical move");
            }
        }

        static void CheckPathReuse(string output, string fixtureRoot) {
            string directory = Directory.CreateDirectory(Path.Combine(output, "path-reuse")).FullName;
            string path = Path.Combine(directory, "photo.jpg");
            string renamed = Path.Combine(directory, "renamed.jpg");
            string source = Path.Combine(fixtureRoot, "样本-1.jpg");
            File.Copy(source, path);
            using (var lib = new Library(Path.Combine(output, "path-reuse-library"))) {
                var original = lib.Track(path);
                var album = lib.AddAlbum("文件身份");
                lib.Group(album, new[] { original.Id }, true);
                File.Move(path, renamed);
                File.Copy(source, path);

                using (var db = new Database(Path.Combine(lib.Home, "library.sqlite"))) {
                    db.Run("CREATE TRIGGER reject_replacement BEFORE INSERT ON photos BEGIN SELECT RAISE(ABORT,'test write failure'); END");
                    bool failed = false;
                    try { lib.Track(path); }
                    catch (IOException) { failed = true; }
                    Assert(failed && !lib.ById(original.Id).Missing, "failed insert rolls back retiring the original record");
                    db.Run("DROP TRIGGER reject_replacement");
                }

                lib.Scan(System.Threading.CancellationToken.None);
                var recovered = lib.List(album).Single();
                Assert(recovered.Id == original.Id && recovered.FilePath == renamed && recovered.Favorite && recovered.Added == original.Added,
                    "rename is found outside scan roots even when the former path was reused");
                Assert(lib.ByPath(path) == null, "an unrelated replacement outside scan roots is not imported");

                var replacement = lib.Track(path);
                File.Delete(path);
                lib.Scan(System.Threading.CancellationToken.None);
                Assert(lib.ById(replacement.Id).Missing, "the removed replacement remains as a missing record");
                lib.Move(recovered, path);
                Assert(lib.ByPath(path).Id == original.Id && lib.ById(replacement.Id).Missing && lib.List(album).Single().Favorite,
                    "a managed move can reuse a path held only by a missing record");
            }
        }

        static void CheckSameMetadataReplacement(string output, string fixtureRoot) {
            string directory = Directory.CreateDirectory(Path.Combine(output, "same-metadata")).FullName;
            string path = Path.Combine(directory, "image.jpg");
            string renamed = Path.Combine(directory, "moved.jpg");
            string home = Path.Combine(output, "same-metadata-library");
            File.Copy(Path.Combine(fixtureRoot, "样本-1.jpg"), path);
            using (var lib = new Library(home))
            using (var peer = new Library(home)) {
                lib.AddRoot(directory);
                lib.Scan(System.Threading.CancellationToken.None);
                var original = lib.ByPath(path);
                var album = lib.AddAlbum("同名替换");
                lib.Group(album, new[] { original.Id }, true);
                File.Move(path, renamed);
                File.Copy(renamed, path);
                File.SetLastWriteTimeUtc(path, new DateTime(original.Stamp, DateTimeKind.Utc));
                Assert(new FileInfo(path).Length == original.Size && File.GetLastWriteTimeUtc(path).Ticks == original.Stamp,
                    "replacement has exactly the same size and timestamp");
                lib.Scan(System.Threading.CancellationToken.None);
                var replacement = peer.ByPath(path);
                var moved = peer.List(album).Single();
                Assert(replacement != null && replacement.Id != original.Id && !replacement.Favorite &&
                    moved.Id == original.Id && moved.FilePath == renamed && moved.Favorite && moved.Added == original.Added,
                    "identity check reconciles a same-metadata replacement without transferring favorites");
            }
        }

        static async Task CheckSync(MainWindow w, Library lib,string root,string output) {
            var gallery=(ListBox)((Grid)w.Content).FindName("Gallery");
            string source=Path.Combine(root,"样本-1.jpg");
            string path=Path.Combine(root,"新图.png");
            var bytes=File.ReadAllBytes(Path.Combine(root,"sample.png"));
            using(var writer=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                writer.Write(bytes,0,bytes.Length); writer.Flush();
                await Task.Delay(750);
                Assert(lib.ByPath(path)==null,"unfinished output waits for writer");
            }
            await WaitFor(()=>gallery.Items.Cast<Photo>().Any(p=>p.FilePath==path),"watcher imports completed output");
            var pic=lib.ByPath(path);
            var group=lib.AddAlbum("同步测试");
            lib.Group(group,new[]{pic.Id},true);
            string renamed=Path.Combine(root,"新名称.png");
            File.Move(path,renamed);
            File.Copy(source,path);
            await WaitFor(()=>lib.ByPath(renamed)?.Id==pic.Id && lib.ByPath(path)?.Id!=pic.Id && lib.ByPath(path)!=null,"rename and path reuse keep distinct records");
            Assert(lib.List(group).Single().FilePath==renamed && lib.ByPath(renamed).Added==pic.Added,"external rename preserves group and added date");
            var staleMove=Path.Combine(output,"stale.png");
            try{lib.Move(pic,staleMove);}catch(IOException){}
            Assert(File.Exists(path)&&!File.Exists(staleMove),"stale action cannot move a replacement file");
            string outside=Directory.CreateDirectory(Path.Combine(output,"outside")).FullName;
            var unrelated=Path.Combine(outside,"其他.jpg");File.Copy(source,unrelated);
            var target=Path.Combine(outside,"新名称.png");
            File.Copy(source,target);
            try{lib.Move(lib.ById(pic.Id),target);}catch(IOException){}
            Assert(File.Exists(renamed)&&File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(source)),"destination conflict retains both originals");
            target=Path.Combine(outside,"保留.png");
            lib.Move(lib.ById(pic.Id),target);
            await WaitFor(()=>gallery.Items.Cast<Photo>().Any(p=>p.FilePath==target),"managed move refreshes grid");
            Assert(lib.ByPath(unrelated)==null && lib.ByPath(target).Favorite,"outside move only tracks selected photo");
            string next=Path.Combine(outside,"外部改名.png");
            File.Move(target,next);
            await WaitFor(()=>lib.ByPath(next)?.Id==pic.Id,"recognizes renamed tracked file outside roots");
            var elsewhere=Directory.CreateDirectory(Path.Combine(output,"elsewhere")).FullName;
            string unknown=Path.Combine(elsewhere,"不可发现.png");
            File.Move(next,unknown);
            await WaitFor(()=>lib.ById(pic.Id).Missing,"missing original stays indexed");
            Assert(lib.List(group).Single().Id==pic.Id,"missing original retains album");
            var filter = (ComboBox)((Grid)w.Content).FindName("FilterFiles");
            filter.SelectedIndex = (int)FileAvailability.Missing;
            await WaitFor(() => gallery.Items.OfType<Photo>().Any(p => p.Id == pic.Id), "missing filter finds the missing original");
            Assert(gallery.Items.Cast<Photo>().All(p => p.Missing), "missing filter excludes available originals");
            filter.SelectedIndex = (int)FileAvailability.All;
            lib.Relink(lib.ById(pic.Id),unknown);
            Assert(lib.ByPath(unknown).Id==pic.Id && !lib.ById(pic.Id).Missing,"manual relocation preserves original record");
            lib.Recycle(lib.ById(pic.Id));
            Assert(!File.Exists(unknown)&&lib.ById(pic.Id)==null,"Windows recycle succeeds before removing index record");
            lib.DeleteAlbum(group);
            lib.Recycle(lib.ByPath(path));
            await WaitFor(()=>!gallery.Items.Cast<Photo>().Any(p=>p.FilePath==path||p.Id==pic.Id),"grid reflects completed operations");
            await CheckBatchProgress(w, lib, root, output);
        }

        static async Task CheckBatchProgress(MainWindow window, Library library, string root, string output) {
            var shell = (Grid)window.Content;
            var overlay = (Grid)shell.FindName("BatchOverlay");
            var gallery = (ListBox)shell.FindName("Gallery");
            var stop = (Button)shell.FindName("StopBatch");
            var bar = (ProgressBar)shell.FindName("BatchProgress");
            var target = Directory.CreateDirectory(Path.Combine(output, "batch-target")).FullName;
            var items = new[] { "样本-1.jpg", "样本-2.jpg" }.Select(name => library.ByPath(Path.Combine(root, name))).ToList();
            var hashes = items.Select(p => Sha256(p.FilePath)).ToList();
            var canceled = window.RunBatch(items, target);
            Assert(overlay.IsVisible && !gallery.IsHitTestVisible && stop.IsEnabled && bar.Maximum == 2,
                "batch overlay blocks underlying input and shows the correct number of files");
            Press(stop, Key.Escape);
            await canceled;
            Assert(!overlay.IsVisible && gallery.IsHitTestVisible && !Directory.EnumerateFiles(target).Any() &&
                items.All(p => File.Exists(p.FilePath)), "Escape before the first move leaves files untouched and restores the gallery");
            RoutedPropertyChangedEventHandler<double> stopAfterOne = (s,e) => {
                if (e.NewValue != 1) return;
                window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => {
                    SavePreview(shell, "batch-progress");
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
            };
            bar.ValueChanged += stopAfterOne;
            try { await window.RunBatch(items, target); }
            finally { bar.ValueChanged -= stopAfterOne; }
            var firstMove = library.ById(items[0].Id);
            Assert(bar.Value == 1 && Path.GetDirectoryName(firstMove.FilePath) == target &&
                library.ById(items[1].Id).FilePath == items[1].FilePath && File.Exists(items[1].FilePath),
                "stopping after one file keeps the completed move and leaves the next file alone");
            await window.RunBatch(new List<Photo> { firstMove }, root);
            await window.RunBatch(items, target);
            var moved = items.Select(p => library.ById(p.Id)).ToList();
            Assert(bar.Value == 2 && moved.All(p => Path.GetDirectoryName(p.FilePath) == target) &&
                moved.Select((p,i) => Sha256(p.FilePath).SequenceEqual(hashes[i])).All(match => match),
                "batch progress reaches completion on a fresh request and moves both files unchanged");
            await window.RunBatch(moved, root);
            Assert(items.All(p => library.ById(p.Id).FilePath == p.FilePath) && gallery.IsHitTestVisible,
                "moving temporary samples back restores their paths and clears batch state");
            ((TextBlock)shell.FindName("Status")).Text = "";
        }

        static async Task CheckWindow(MainWindow w, Library library, string albumPhoto) {
            var shell = (Grid)w.Content;
            var gallery = (ListBox)shell.FindName("Gallery");
            var title = (TextBlock)shell.FindName("TitleText");
            await WaitFor(() => Descendant<Tiles>(gallery) != null && gallery.Items.Count > 50, "virtualized gallery loads");
            var panel = Descendant<Tiles>(gallery);
            Assert(VisualTreeHelper.GetChildrenCount(panel) < gallery.Items.Count, "gallery realizes only visible tiles");
            await WaitFor(() => Descendant<Thumb>(gallery)?.Source != null, "thumbnail loads");
            await CheckAppearance(w, gallery);
            await CheckGalleryKeys(w, gallery);
            await CheckWorkspace(w, shell, gallery, library);
            await CheckCommands(w, shell, gallery);
            await CheckContextMenu(shell, gallery);
            await CheckSelection(shell, gallery, library);
            await CheckTextEditorMenu((TextBox)shell.FindName("SearchBox"));
            int unfiltered = gallery.Items.Count;
            await CheckSettingsReturn(shell, gallery);
            await WaitFor(() => gallery.Items.Count == unfiltered, "gallery clears the return-test filter");
            int total = gallery.Items.Count;
            var search = (TextBox)shell.FindName("SearchBox");
            var state = (ComboBox)shell.FindName("FilterFiles");
            state.SelectedIndex = (int)FileAvailability.Duplicates;
            state.SelectedIndex = (int)FileAvailability.All;
            await Task.Delay(250);
            Assert(gallery.Items.Count == total, "cancelled duplicate results cannot overwrite a later filter");
            int samples = gallery.Items.Cast<Photo>().Count(p => p.Name.StartsWith("样本-") && p.Name.EndsWith(".jpg"));
            search.Text = "name:样本 ext:jpg";
            await WaitFor(() => samples > 0 && gallery.Items.Count == samples && gallery.Items.Cast<Photo>().All(p => p.Name.StartsWith("样本-")),
                "scoped filename search excludes codec fixtures");
            await Capture(w, "gallery-search", search);
            state.SelectedIndex = (int)FileAvailability.Duplicates;
            await WaitFor(() => gallery.Items.Count > 0 && gallery.Items.Cast<Photo>().All(p => p.DuplicateGroup > 0),
                "duplicate filter groups matching originals");
            Assert(gallery.Items.Cast<Photo>().All(p => p.Name.Contains("样本")) &&
                gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup).All(g => g.Count() == 9),
                "duplicate groups respect the current search and keep all nine copies");
            await Capture(w, "duplicate-groups");
            await CheckDuplicateReview(w, shell, gallery, library);
            var firstGroup = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup)
                .Single(group => group.Any(p => p.Name == "样本-1.jpg"))
                .OrderBy(p => p.Name, FileNameOrder.Logical).Select(p => p.Id).ToArray();
            var order = (ComboBox)shell.FindName("SortPhotos");
            order.SelectedIndex = (int)GallerySort.Name;
            await WaitFor(() => gallery.Items.Cast<Photo>().Take(firstGroup.Length).Select(p => p.Id).SequenceEqual(firstGroup),
                "name sorting keeps duplicate groups together in logical order");
            gallery.SelectedIndex = 0;
            Press(gallery, Key.Enter);
            var duplicateImage = (Image)shell.FindName("FullImage");
            await WaitFor(() => duplicateImage.Source != null, "duplicate opens in viewer");
            Press(gallery, Key.End);
            var lastCopy = (Photo)gallery.Items[gallery.Items.Count - 1];
            await WaitFor(() => duplicateImage.Source != null && ((TextBlock)shell.FindName("ImageName")).Text == lastCopy.Name,
                "duplicate viewer follows grouped order");
            string temporaryAlbum = library.AddAlbum("触发图库更新");
            library.DeleteAlbum(temporaryAlbum);
            Press(gallery, Key.Escape);
            await WaitFor(() => (gallery.SelectedItem as Photo)?.Id == lastCopy.Id &&
                gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) != null,
                "after a duplicate rescan the last viewed copy is selected and visible");
            order.SelectedIndex = (int)GallerySort.Newest;
            search.Text = "name:sample ext:png";
            await WaitFor(() => ((TextBlock)shell.FindName("EmptyTitle")).Text == "未找到重复图片",
                "unique file shows a dedicated empty result");
            Click((Button)shell.FindName("ResetFilters"));
            await WaitFor(() => gallery.Items.Count == total && gallery.Items.Cast<Photo>().All(p => p.DuplicateGroup == 0),
                "clearing duplicates restores the full gallery and its original labels");
            search.Text = "folder:pictures ext:png name:sample";
            await WaitFor(() => gallery.Items.Count == 1 && ((Photo)gallery.Items[0]).Name == "sample.png", "scoped search updates the gallery");
            search.Text = "name:sample ext:jpg";
            await WaitFor(() => gallery.Items.Count == 0, "nonmatching extension clears results");
            search.Text = "pictures SAMPLE.PNG";
            await WaitFor(() => gallery.Items.Count == 1 && ((Photo)gallery.Items[0]).Name == "sample.png", "gallery search matches folder and file name");
            gallery.SelectedIndex = 0;
            var full = (Image)shell.FindName("FullImage");
            Press(gallery, Key.Enter);

            await WaitFor(() => full.Source != null, "search result opens in the viewer");
            Assert(((ListBox)shell.FindName("Film")).Items.Count == 1, "viewer follows the filtered gallery sequence");
            Press(gallery, Key.Escape);
            // Re-opening an unchanged result should not rebuild the gallery.
            var filteredSource = gallery.ItemsSource;
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "reopen the selected search result");
            Press(gallery, Key.Escape);
            Assert(ReferenceEquals(filteredSource, gallery.ItemsSource), "returning from an unchanged viewer reuses the filtered grid");
            Click((Button)shell.FindName("ClearSearch"));
            await WaitFor(() => gallery.Items.Count == total, "clearing search restores the view");
            var density = (ListBox)shell.FindName("Density");
            density.SelectedIndex = 0;
            Assert(Tiles.GetTileWidth(gallery) == 140 && library.Pref("galleryDensity") == "0", "compact thumbnail density applies and persists");
            density.SelectedIndex = 2;
            Assert(Tiles.GetTileWidth(gallery) == 265 && library.Pref("galleryDensity") == "2", "spacious thumbnail density applies and persists");
            density.SelectedIndex = 1;
            var sort = (ComboBox)shell.FindName("SortPhotos");
            sort.IsDropDownOpen = true;
            var popup = (System.Windows.Controls.Primitives.Popup)sort.Template.FindName("PART_Popup", sort);
            await WaitFor(() => popup.IsOpen && popup.Child.IsVisible, "sorting dropdown opens with the themed template");
            sort.IsDropDownOpen = false;
            sort.SelectedIndex = (int)GallerySort.Largest;
            var sizes = gallery.Items.Cast<Photo>().Select(p => p.Size).ToArray();
            Assert(sizes.SequenceEqual(sizes.OrderByDescending(size => size)) && library.Pref("gallerySort") == "Largest", "gallery applies and saves the chosen sort");
            sort.SelectedIndex = (int)GallerySort.Newest;
            gallery.SelectedIndex = gallery.Items.IndexOf(gallery.Items.Cast<Photo>().First(p => !p.Favorite && p.Name.StartsWith("样本-")));
            var photo = (Photo)gallery.SelectedItem;
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "large image loads");
            Assert(((TextBlock)shell.FindName("ImageName")).Text == photo.Name, "the selected photo opens");
            await Capture(w, "viewer");
            var information = (Border)shell.FindName("InfoPanel");
            var infoPath = (TextBlock)shell.FindName("InfoPath");
            var canvas = (Grid)shell.FindName("CanvasArea");
            double canvasWidth = canvas.ActualWidth;
            Press(canvas, Key.I);
            await WaitFor(() => information.IsVisible && canvas.ActualWidth < canvasWidth && infoPath.Text == photo.FilePath &&
                ((TextBlock)shell.FindName("InfoDimensions")).Text.Contains("像素"), "information panel shows original dimensions and path");
            await Capture(w, "viewer-information");
            Press(canvas, Key.Right);
            await WaitFor(() => infoPath.Text != photo.FilePath && full.Source != null, "information follows navigation");
            Press(canvas, Key.Left);
            await WaitFor(() => infoPath.Text == photo.FilePath && full.Source != null, "returning restores the previous file information");
            await CheckFullscreen(w, shell);
            Assert(information.IsVisible, "exiting fullscreen restores the information panel");
            Click((Button)shell.FindName("InfoClose"));
            await WaitFor(() => !information.IsVisible && canvas.ActualWidth == canvasWidth, "closing information gives space back to the picture");
            var zoomScale = ((TransformGroup)full.RenderTransform).Children.OfType<ScaleTransform>().Single();
            Click((Button)shell.FindName("ZoomIn"));
            await WaitFor(() => Math.Abs(zoomScale.ScaleX - 1.18) < .001, "zoom-in control matches wheel zoom");
            Click((Button)shell.FindName("ZoomOut"));
            await WaitFor(() => Math.Abs(zoomScale.ScaleX - 1) < .001, "zoom-out control returns to fit");
            await CheckActualDrag(w, () => (Grid)shell.FindName("CanvasArea"),
                area => new Point(area.ActualWidth / 2, area.ActualHeight / 2),
                new[] { photo.FilePath }, "native fitted-image drag");
            var heart = (Button)shell.FindName("Heart");
            Click(heart);
            await WaitFor(() => library.ByPath(photo.FilePath)?.Favorite == true && heart.IsEnabled, "favorite updates");
            Assert(((TextBlock)shell.FindName("ImageName")).Text == photo.Name, "favorite stays on current photo");
            var stage = (Grid)shell.FindName("CanvasArea");
            var fit = (Button)shell.FindName("Fit");
            var zoom = ((TransformGroup)full.RenderTransform).Children.OfType<ScaleTransform>().Single();
            Wheel(stage, 120);
            Assert(Math.Abs(zoom.ScaleX - 1.18) < 0.001, "wheel over the image zooms");
            Press(stage, Key.Subtract);
            Assert(Math.Abs(zoom.ScaleX - 1) < 0.001, "keyboard minus undoes wheel zoom");
            Press(stage, Key.Add);
            Assert(Math.Abs(zoom.ScaleX - 1.18) < 0.001, "keyboard plus zooms without a mouse");
            var decoded = full.Source;
            using (var other = new Library(library.Home)) {
                other.SetFavorite(other.ById(photo.Id), false);
                await WaitFor(() => (string)heart.ToolTip == "收藏 (F)", "an open viewer reflects unfavoriting from another library connection");
                Assert(ReferenceEquals(decoded, full.Source) && Math.Abs(zoom.ScaleX - 1.18) < 0.001,
                    "synchronizing a favorite never reloads the picture or resets zoom");
                other.SetFavorite(other.ById(photo.Id), true);
                await WaitFor(() => (string)heart.ToolTip == "取消收藏 (F)", "an open viewer reflects favoriting from another library connection");
            }
            Press(gallery, Key.Right);
            await WaitFor(() => full.Source != null && ((TextBlock)shell.FindName("ImageName")).Text != photo.Name, "arrow key advances");
            Assert((string)fit.Content == "适应窗口", "next photo begins at fit");
            var film = (ListBox)shell.FindName("Film");
            var filmScroll = Descendant<ScrollViewer>(film);
            int current = film.SelectedIndex;
            var beforeScroll = filmScroll.HorizontalOffset;
            Wheel(film, -120);
            await WaitFor(() => filmScroll.HorizontalOffset > beforeScroll, "wheel over the filmstrip scrolls horizontally");
            Assert(film.SelectedIndex == current && (string)fit.Content == "适应窗口", "filmstrip wheel keeps the photo and zoom");
            film.SelectedIndex = current + 1;
            await WaitFor(() => full.Source != null && ((TextBlock)shell.FindName("ImageName")).Text == ((Photo)film.SelectedItem).Name, "selecting a filmstrip thumbnail switches photos");
            string shown = ((Photo)film.SelectedItem).Id;
            Press(gallery, Key.Escape);
            Assert(((Grid)shell.FindName("ViewerPage")).Visibility == Visibility.Collapsed && ((Photo)gallery.SelectedItem)?.Id == shown,
                "Escape returns to the grid and selects the photo just viewed");
            Click((Button)shell.FindName("FavoritesButton"));
            await WaitFor(() => gallery.Items.Count == 2 && title.Text == "我的收藏", "favorites filters the grid");
            gallery.SelectedItem = gallery.Items.Cast<Photo>().Single(p => p.Id == albumPhoto);
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "image opens from favorites");
        }

        static async Task CheckLargeViewerImage(MainWindow window, string output) {
            const int width = 6000, height = 1200;
            string folder = Directory.CreateDirectory(Path.Combine(output, "large-viewer")).FullName;
            string path = Path.Combine(folder, "panorama.png");
            var fixture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(fixture));
            using (var file = File.Create(path)) encoder.Save(file);
            byte[] original = Sha256(path);
            var shell = (Grid)window.Content;
            var image = (Image)shell.FindName("FullImage");
            var stage = (Grid)shell.FindName("CanvasArea");
            var full = (Grid)shell.FindName("ViewerPage");
            var label = (TextBlock)shell.FindName("ImageIndex");
            var fit = (Button)shell.FindName("Fit");
            var actual = (Button)shell.FindName("ActualPixels");
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { path })), "large image is accepted by the viewer");
            await WaitFor(() => image.Source is BitmapSource, "large image first renders a fit-size bitmap");
            Assert(((BitmapSource)image.Source).PixelWidth < width && label.Text.Contains("6000 × 1200"), "first paint limits decoded size but reports original dimensions");
            Wheel(stage, 120);
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == width, "zoom switches to the original pixels");
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { path })), "reopen panorama to test a transient lock");
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth < width, "reopened panorama uses a preview");
            var preview = image.Source;
            using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None)) {
                Wheel(stage, 120);
                await WaitFor(() => label.Text.Contains("重试"), "a locked original offers a 1:1 retry");
                Assert(ReferenceEquals(image.Source, preview), "failed original decode keeps the visible preview");
            }
            Click(actual);
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == width && !label.Text.Contains("重试"),
                "1:1 retries after the lock is released without reopening the file");
            Click(actual);
            await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - width) < 4 &&
                ((string)fit.Content).StartsWith("100%"), "1:1 renders the decoded panorama at its original device pixel scale");
            double originalWindowWidth = window.Width;
            try {
                window.Width = originalWindowWidth - 90;
                window.UpdateLayout();
                await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - width) < 4, "resizing keeps the panorama at 1:1");
            } finally { window.Width = originalWindowWidth; window.UpdateLayout(); }
            Click(fit);
            await WaitFor(() => (string)fit.Content == "适应窗口" && DrawnDeviceWidth(image, stage) < width,
                "fit restores the full panorama after 1:1");
            Assert(original.SequenceEqual(Sha256(path)), "preview and original decode leave the file unchanged");
            Press(stage, Key.Escape);
            await WaitFor(() => !full.IsVisible, "large image returns to the gallery");

            string smallPath = Path.Combine(folder, "small.png");
            var smallEncoder = new PngBitmapEncoder();
            smallEncoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 16, 96, 96, PixelFormats.Gray8, null, new byte[512], 32)));
            using (var file = File.Create(smallPath)) smallEncoder.Save(file);
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { smallPath })), "small image opens");
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == 32 && actual.IsEnabled, "small image is ready");
            Click(actual);
            await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - 32) < 1, "1:1 shrinks an upscaled small image back to 32 pixels");
            Press(stage, Key.Escape);
            await WaitFor(() => !full.IsVisible, "small image returns to the gallery");
        }

        static async Task CheckDuplicateReview(MainWindow window, Grid shell, ListBox gallery, Library library) {
            var select = (Button)shell.FindName("SelectCopies");
            var bar = (Border)shell.FindName("DuplicateBar");
            var policy = (TextBlock)shell.FindName("CopiesPolicy");
            var summary = (TextBlock)shell.FindName("CopiesSummary");
            var sort = (ComboBox)shell.FindName("SortPhotos");
            var groups = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup).ToList();
            int expected = groups.Sum(g => g.Count() - Math.Max(1, g.Count(p => p.Favorite)));
            Assert(bar.IsVisible && select.IsEnabled && summary.Text.Contains(expected.ToString()),
                "review bar offers only nonessential copies in the active search");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected && window.SelectionActive,
                "suggestions enter selection mode without opening or deleting files");
            var selected = new HashSet<string>(gallery.SelectedItems.Cast<Photo>().Select(p => p.Id));
            Assert(groups.All(g => g.Any(p => !selected.Contains(p.Id))) &&
                gallery.SelectedItems.Cast<Photo>().All(p => !p.Favorite && File.Exists(p.FilePath)),
                "every group retains a copy and no favorite is auto-selected");
            await Capture(window, "duplicate-selection");
            var width = window.Width;
            try {
                window.Width = window.MinWidth;
                window.UpdateLayout();
                var bounds = select.TransformToAncestor(bar).TransformBounds(new Rect(select.RenderSize));
                Assert(bounds.Right <= bar.ActualWidth && bounds.Width > 60 && policy.ActualWidth > 160,
                    "compact duplicate review keeps its action and retention rule visible");
                await Capture(window, "duplicate-selection-compact");
            } finally { window.Width = width; window.UpdateLayout(); }
            foreach (var photo in groups.First().Where(p => !selected.Contains(p.Id))) gallery.SelectedItems.Add(photo);
            Assert(policy.Text.Contains("全部选中"), "the review warns immediately about a fully selected group");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == 0, "review clears the checked copies in one step");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected, "suggestions can be applied again");
            sort.SelectedIndex = (int)GallerySort.Oldest;
            Assert(bar.IsVisible && selected.SetEquals(gallery.SelectedItems.Cast<Photo>().Select(p => p.Id)),
                "sorting duplicate results keeps the selection without a new async scan");
            Press(gallery, Key.Escape);
            Assert(!window.SelectionActive && gallery.SelectedItems.Count == 0, "Escape leaves duplicate selection");
            var previous = gallery.ItemsSource;
            Click((Button)shell.FindName("RefreshDuplicates"));
            await WaitFor(() => bar.IsVisible && gallery.ItemsSource != previous && gallery.Items.Count == groups.Sum(g => g.Count()),
                "explicit duplicate retry recomputes the result");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected, "auto-selection also works after a fresh comparison");
            var changedFavorite = (Photo)gallery.SelectedItems[0];
            using (var otherWindow = new Library(library.Home)) {
                otherWindow.Favorite(new[] { changedFavorite.Id }, true);
                Click((Button)shell.FindName("RefreshDuplicates"));
                await WaitFor(() => bar.IsVisible && gallery.Items.Cast<Photo>().Any(p => p.Id == changedFavorite.Id && p.Favorite),
                    "review refresh reflects a favorite from a different connection");
                Assert(gallery.SelectedItems.Count == 0 && File.Exists(changedFavorite.FilePath),
                    "new favorite invalidates previously checked duplicate copies");
                var freshGroups = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup);
                int freshCount = freshGroups.Sum(g => g.Count() - Math.Max(1, g.Count(p => p.Favorite)));
                Assert(select.IsEnabled == (freshCount > 0), "suggestions button reflects remaining nonessential copies");
                if (freshCount > 0) {
                    Click(select);
                    await WaitFor(() => gallery.SelectedItems.Count == freshCount, "fresh suggestions apply after UI Automation dispatches the button");
                }
                Assert(gallery.SelectedItems.Count == freshCount && gallery.SelectedItems.Cast<Photo>().All(p => !p.Favorite),
                    "fresh suggestions never check a new favorite, even when none remain");
                otherWindow.Favorite(new[] { changedFavorite.Id }, false);
            }
            var filter = (ComboBox)shell.FindName("FilterFiles");
            filter.SelectedIndex = (int)FileAvailability.All;
            Assert(!bar.IsVisible && !window.SelectionActive && gallery.SelectedItems.Count == 0,
                "leaving duplicates clears the bulk selection along with its warnings");
            filter.SelectedIndex = (int)FileAvailability.Duplicates;
            await WaitFor(() => bar.IsVisible && gallery.Items.Count == groups.Sum(g => g.Count()), "re-entering duplicates uses the same query");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct ScreenPoint {
            public int X, Y;
            public ScreenPoint(Point point) { X = (int)Math.Round(point.X); Y = (int)Math.Round(point.Y); }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(ScreenPoint point);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr window, uint flags);
        static bool InWindow(Window window, ScreenPoint point) {
            return GetAncestor(WindowFromPoint(point), 2) == new System.Windows.Interop.WindowInteropHelper(window).Handle;
        }
        static void MovePointer(ScreenPoint point) {
            Assert(SetCursorPos(point.X, point.Y), "interactive Windows desktop permits pointer movement");
        }
        static async Task CheckActualDrag(Window owner, Func<FrameworkElement> source, Func<FrameworkElement, Point> anchor,
            string[] paths, string label, Func<bool> retained = null) {
            if (Environment.GetEnvironmentVariable("FRAMESHELF_TEST_NATIVE_DRAG") != "1") return;
            var area = SystemParameters.WorkArea;
            var previous = new Rect(owner.Left, owner.Top, owner.Width, owner.Height);
            Assert(area.Width >= owner.MinWidth + 170 && area.Height >= owner.MinHeight, "interactive desktop fits two windows");
            var target = new Border { AllowDrop = true, Background = Brushes.White };
            var second = new Window { Left = area.Right - 154, Top = area.Top + 150, Width = 150, Height = 220,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, WindowStyle = WindowStyle.ToolWindow,
                WindowStartupLocation = WindowStartupLocation.Manual, Content = target };
            var hashes = paths.Select(Sha256).ToArray();
            string copies = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "frameshelf-drag-check-" + Guid.NewGuid().ToString("N"))).FullName;
            string[] received = null;
            DragDropEffects effects = DragDropEffects.None;
            target.DragOver += (s, e) => {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop, false) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            target.Drop += (s, e) => {
                received = e.Data.GetData(DataFormats.FileDrop, false) as string[];
                effects = e.AllowedEffects;
                e.Effects = DragDropEffects.None;
                if (received != null && new HashSet<string>(received).SetEquals(paths) && received.Length == paths.Length) {
                    foreach (var path in received) File.Copy(path, Path.Combine(copies, Path.GetFileName(path)));
                    e.Effects = DragDropEffects.Copy;
                }
                e.Handled = true;
            };
            try {
                owner.Left = area.Left; owner.Top = area.Top;
                owner.Width = Math.Min(owner.Width, area.Width - 170);
                owner.Height = Math.Min(owner.Height, area.Height);
                second.Show();
                await Task.Delay(350);
                owner.UpdateLayout();
                var control = source();
                Assert(control != null && control.IsVisible, label + " source is visible");
                var origin = anchor(control);
                var start = new ScreenPoint(control.PointToScreen(origin));
                var threshold = new ScreenPoint(control.PointToScreen(new Point(origin.X + 24, origin.Y + 18)));
                var finish = new ScreenPoint(target.PointToScreen(new Point(65, 75)));
                Assert(InWindow(owner, start) && InWindow(owner, threshold) && InWindow(second, finish),
                    "source and destination pointer positions resolve to separate visible native windows");
                await Task.Run(async () => {
                    MovePointer(start);
                    await Task.Delay(140);
                    mouse_event(2, 0, 0, 0, IntPtr.Zero);
                    try {
                        await Task.Delay(240);
                        MovePointer(threshold);
                        await Task.Delay(800);
                        MovePointer(finish);
                        await Task.Delay(450);
                    } finally { mouse_event(4, 0, 0, 0, IntPtr.Zero); }
                });
                await WaitFor(() => received != null, label + " reaches the other window");
                Assert(received.Length == paths.Length && new HashSet<string>(received).SetEquals(paths) &&
                    (effects & DragDropEffects.Copy) != 0 && (effects & DragDropEffects.Move) == 0,
                    label + " delivers the expected files with Copy and no Move");
                if (retained != null) Assert(retained(), "native drag retains both selections");
                Assert(paths.Select((path, i) => File.Exists(path) && Sha256(path).SequenceEqual(hashes[i]) &&
                    Sha256(Path.Combine(copies, Path.GetFileName(path))).SequenceEqual(hashes[i])).All(ok => ok),
                    label + " leaves matching copies and unchanged originals");
            } finally {
                second.Close();
                owner.Left = previous.Left; owner.Top = previous.Top;
                owner.Width = previous.Width; owner.Height = previous.Height;
                Directory.Delete(copies, true);
            }
        }

        static async Task CheckSelection(Grid shell, ListBox gallery, Library library) {
            var toggle = (Button)shell.FindName("SelectionToggle");
            var favorite = (Button)shell.FindName("BatchFavorite");
            var move = (Button)shell.FindName("BatchMove");
            var delete = (Button)shell.FindName("BatchDelete");
            var viewer = (Grid)shell.FindName("ViewerPage");
            gallery.UnselectAll();
            Click(toggle);
            await WaitFor(() => gallery.SelectionMode == SelectionMode.Multiple && favorite.IsVisible && move.IsVisible && delete.IsVisible,
                "Select switches to a visible batch toolbar");
            Assert(!favorite.IsEnabled && !move.IsEnabled && !delete.IsEnabled, "batch actions require a selection");
            var photos = gallery.Items.OfType<Photo>().Where(p => !p.Missing && !p.Favorite && File.Exists(p.FilePath)).Take(2).ToArray();
            foreach (var photo in photos) gallery.SelectedItems.Add(photo);
            Assert(gallery.SelectedItems.Count == 2 && favorite.IsEnabled && move.IsEnabled && delete.IsEnabled,
                "two independent tiles enable batch favorite, move and delete");
            await CheckActualDrag(Window.GetWindow(gallery), () => {
                gallery.ScrollIntoView(photos[0]);
                gallery.UpdateLayout();
                return gallery.ItemContainerGenerator.ContainerFromItem(photos[0]) as FrameworkElement;
            }, _ => new Point(42, 40), photos.Select(p => p.FilePath).ToArray(), "native multi-tile drag",
                () => gallery.SelectedItems.Count == photos.Length &&
                    new HashSet<string>(gallery.SelectedItems.OfType<Photo>().Select(p => p.Id)).SetEquals(photos.Select(p => p.Id)));
            await Capture(Window.GetWindow(gallery), "gallery-selection");
            var owner = Window.GetWindow(gallery);
            var width = owner.Width;
            try {
                owner.Width = owner.MinWidth;
                owner.UpdateLayout();
                foreach (var button in new[] { favorite, move, delete, toggle }) {
                    var bounds = button.TransformToAncestor(shell).TransformBounds(new Rect(button.RenderSize));
                    Assert(bounds.Left >= 0 && bounds.Right <= shell.ActualWidth + 1 && bounds.Width >= 44,
                        button.Name + " remains usable in a narrow window");
                }
                await Capture(owner, "gallery-selection-compact");
            } finally { owner.Width = width; owner.UpdateLayout(); }
            Press(gallery, Key.Enter);
            Assert(!viewer.IsVisible, "Enter does not open a photo while selecting");
            foreach (var photo in photos.Where(p => !gallery.SelectedItems.Contains(p))) gallery.SelectedItems.Add(photo);
            var hashes = photos.Select(p => File.ReadAllBytes(p.FilePath)).ToArray();
            var missing = new Photo { FilePath = photos[0].FilePath, Missing = true };
            var export = MainWindow.CreateFileExportData(new[] { photos[0], photos[1], photos[0], missing });
            Assert(export != null && export.GetDataPresent(DataFormats.FileDrop, false) &&
                ((string[])export.GetData(DataFormats.FileDrop, false)).SequenceEqual(photos.Select(p => p.FilePath)) &&
                MainWindow.FileExportEffect == DragDropEffects.Copy &&
                MainWindow.CreateFileExportData(new[] { missing }) == null, "drag-out emits original Windows file paths once, using Copy only and omitting missing images");
            Click(favorite);
            await WaitFor(() => photos.All(p => library.ByPath(p.FilePath)?.Favorite == true), "Batch Favorite applies to both pictures");
            Assert(photos.Select((p, i) => File.ReadAllBytes(p.FilePath).SequenceEqual(hashes[i])).All(same => same),
                "batch favorite and drag-out data preparation leave original bytes untouched");
            if (gallery.SelectionMode == SelectionMode.Multiple) Press(gallery, Key.Escape);
            Assert(gallery.SelectionMode == SelectionMode.Single && !favorite.IsVisible && !move.IsVisible && !delete.IsVisible,
                "leaving selection mode restores single-item browsing");
            Click((Button)shell.FindName("UndoFavorite"));
            await WaitFor(() => photos.All(p => !library.ById(p.Id).Favorite) && !((Border)shell.FindName("FavoriteNotice")).IsVisible,
                "the batch action can be undone even after leaving selection mode");
        }

        static async Task CheckContextMenu(Grid shell, ListBox gallery) {
            if (gallery.SelectedItem == null) gallery.SelectedIndex = 0;
            ContextMenu menu = null;
            try {
                Theme.Apply(false, false);
                Press(gallery, Key.Apps);
                await WaitFor(() => {
                    menu = PresentationSource.CurrentSources.OfType<PresentationSource>()
                        .Where(source => source.RootVisual != null)
                        .Select(source => source.RootVisual as ContextMenu ?? Descendant<ContextMenu>(source.RootVisual))
                        .FirstOrDefault(candidate => candidate != null && candidate.IsOpen && (candidate.PlacementTarget == gallery || candidate.PlacementTarget is ListBoxItem));
                    return menu != null;
                }, "the real gallery action menu opens");
                menu.ApplyTemplate();
                var surface = menu.Template.FindName("MenuSurface", menu) as Border;
                Assert(surface != null && surface.CornerRadius.TopLeft >= 8 && Equals(surface.Background, Theme.Brush("MenuGlass")),
                    "gallery menu uses the rounded themed surface");
                await CaptureSurface(menu, "menu-light");
                var light = ((SolidColorBrush)surface.Background).Color;
                Theme.Apply(true, false);
                await WaitFor(() => Equals(surface.Background, Theme.Brush("MenuGlass")) &&
                    ((SolidColorBrush)surface.Background).Color != light &&
                    menu.Items.OfType<MenuItem>().Any(x => Equals(x.Foreground, Theme.Brush("MenuInk"))), "already-open menu follows dark colors and readable text");
                await CaptureSurface(menu, "menu-dark");
                var move = menu.Items.OfType<MenuItem>().First(x => x.HasItems);
                move.ApplyTemplate();
                move.IsSubmenuOpen = true;
                var popup = move.Template.FindName("PART_Popup", move) as System.Windows.Controls.Primitives.Popup;
                await WaitFor(() => popup?.IsOpen == true && popup.Child.IsVisible, "nested gallery action opens as a separate popup");
                var flyout = Logical<Border>(popup.Child).FirstOrDefault(b => b.Name == "SubmenuSurface") ??
                    (popup.Child as Border);
                Assert(flyout != null && flyout.CornerRadius.TopLeft >= 8 && Equals(flyout.Background, Theme.Brush("MenuGlass")),
                    "nested menu uses the same rounded dark surface");
                await CaptureSurface(flyout, "submenu-dark");
                move.IsSubmenuOpen = false;
                Theme.Apply(false, true);
                await WaitFor(() => ((SolidColorBrush)surface.Background).Color == SystemColors.MenuColor &&
                    menu.Items.OfType<MenuItem>().Any(x => ((SolidColorBrush)x.Foreground).Color == SystemColors.MenuTextColor),
                    "menu adopts Windows high-contrast colors instead of translucent theme colors");
            } finally {
                if (menu != null) menu.IsOpen = false;
                Theme.Apply();
            }
        }

        static async Task CheckTextEditorMenu(TextBox search) {
            ContextMenu menu = null;
            try {
                Theme.Apply(true, false);
                Keyboard.Focus(search);
                Assert(Keyboard.FocusedElement == search, "the search field has keyboard focus");
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(search), Environment.TickCount, Key.Apps) {
                    RoutedEvent = Keyboard.KeyUpEvent, Source = search
                });
                await WaitFor(() => {
                    menu = PresentationSource.CurrentSources.OfType<PresentationSource>()
                        .Where(source => source.RootVisual != null)
                        .Select(source => source.RootVisual as ContextMenu ?? Descendant<ContextMenu>(source.RootVisual))
                        .FirstOrDefault(candidate => candidate != null && candidate.IsOpen && candidate.PlacementTarget == search);
                    return menu != null;
                }, "the search field opens its native editing menu from the menu key");
                menu.ApplyTemplate();
                Assert(menu.GetType().Assembly == typeof(TextBox).Assembly && menu.GetType() != typeof(ContextMenu) &&
                    menu.Items.OfType<MenuItem>().Any(item => item.Command == ApplicationCommands.Copy),
                    "the editing popup retains the WPF text menu and its native commands");
                var surface = menu.Template.FindName("MenuSurface", menu) as Border;
                Assert(surface != null && surface.CornerRadius.TopLeft >= 8 && Equals(surface.Background, Theme.Brush("MenuGlass")),
                    "native search text menu uses the shared rounded dark surface");
                await WaitFor(() => {
                    menu.UpdateLayout();
                    return menu.Items.OfType<MenuItem>().All(item => {
                        item.ApplyTemplate();
                        return item.Template?.FindName("MenuRow", item) is Border;
                    });
                }, "native editing menu entries use the shared row template");
                await CaptureSurface(menu, "text-menu-dark");
                Theme.Apply(false, true);
                await WaitFor(() => ((SolidColorBrush)surface.Background).Color == SystemColors.MenuColor,
                    "native editing menu adopts opaque Windows high-contrast colors");
            } finally {
                if (menu != null) menu.IsOpen = false;
                Theme.Apply();
            }
        }

        static double DrawnDeviceWidth(Image image, FrameworkElement stage) {
            var drawing = VisualTreeHelper.GetContentBounds(image);
            return drawing.IsEmpty ? 0 : image.TransformToAncestor(stage).TransformBounds(drawing).Width * VisualTreeHelper.GetDpi(stage).DpiScaleX;
        }

        static async Task CheckFullscreen(MainWindow window, Grid shell) {
            var stage = (Grid)shell.FindName("CanvasArea");
            var film = (ListBox)shell.FindName("Film");
            var currentImage = ((Image)shell.FindName("FullImage")).Source;
            var previousState = window.WindowState;
            var previousStyle = window.WindowStyle;
            var previousMode = window.ResizeMode;
            var previousFilm = film.Visibility;
            var fullscreen = (Button)shell.FindName("Fullscreen");
            Press(stage, Key.F11);
            await WaitFor(() => window.WindowState == WindowState.Maximized && window.WindowStyle == WindowStyle.None && !film.IsVisible,
                "F11 enters borderless viewing and hides the filmstrip");
            Assert(!((Border)shell.FindName("InfoPanel")).IsVisible, "fullscreen hides image details");
            await Capture(window, "viewer-fullscreen");
            Press(stage, Key.Escape);
            await WaitFor(() => window.WindowState == previousState && window.WindowStyle == previousStyle
                && window.ResizeMode == previousMode && film.Visibility == previousFilm, "Escape restores the previous window and filmstrip");
            Assert(ReferenceEquals(currentImage, ((Image)shell.FindName("FullImage")).Source),
                "leaving fullscreen keeps the same decoded image visible");
            Click(fullscreen);
            await WaitFor(() => window.WindowStyle == WindowStyle.None, "fullscreen button enters fullscreen");
            Click(fullscreen);
            await WaitFor(() => window.WindowStyle == previousStyle && film.Visibility == previousFilm,
                "fullscreen button also returns to the previous viewer layout");
        }

        static async Task CheckCommands(MainWindow window, Grid shell, ListBox gallery) {
            var commands = (Grid)shell.FindName("CommandPanel");
            var list = (ListBox)shell.FindName("CommandList");
            var text = (TextBox)shell.FindName("CommandQuery");
            var trigger = (Button)shell.FindName("QuickActions");
            var original = gallery.ItemsSource;
            Click(trigger);
            await WaitFor(() => commands.IsVisible && list.Items.Count >= 10, "quick actions list library tools and albums");
            Assert(!gallery.IsHitTestVisible && gallery.IsEnabled && !ApplicationCommands.Open.CanExecute(null, text), "command overlay blocks input to the underlying library");
            await Capture(window, "commands");
            Press(text, Key.Down);
            Assert(list.SelectedIndex == 1, "down changes the command selection");
            text.Text = "no matching command";
            Assert(list.Items.Count == 0 && ((TextBlock)shell.FindName("CommandEmpty")).IsVisible, "commands explain empty search results");
            Press(text, Key.Escape);
            Assert(!commands.IsVisible && gallery.IsHitTestVisible && gallery.ItemsSource == original, "Escape closes commands without changing the grid");
            Click(trigger);
            await WaitFor(() => commands.IsVisible && text.Text == "", "opening quick actions starts a new search");
            text.Text = "绘画参考";
            Assert(list.Items.Count == 1, "search finds a named album");
            Press(text, Key.Enter);
            await WaitFor(() => !commands.IsVisible && ((TextBlock)shell.FindName("TitleText")).Text == "绘画参考" &&
                gallery.Items.Count == 1, "Enter jumps to a matching album");
            Click((Button)shell.FindName("RecentButton"));
            await WaitFor(() => gallery.Items.Count > 50, "recent page returns after a palette jump");
        }

        static async Task CheckWorkspace(MainWindow window, Grid shell, ListBox gallery, Library library) {
            var sidebar = (Border)shell.FindName("Sidebar");
            var bar = (Grid)shell.FindName("TopBar");
            var icon = (Image)shell.FindName("BrandIcon");
            var panel = Descendant<Tiles>(gallery);
            var photosOnly = (CheckBox)shell.FindName("PhotosOnly");
            var captionsHeight = panel.ExtentHeight;
            Assert((icon.Source as BitmapSource)?.PixelWidth == 64, "sidebar uses the embedded high-DPI app icon");
            photosOnly.IsChecked = true;
            window.UpdateLayout();
            await WaitFor(() => panel.ExtentHeight < captionsHeight && library.Pref("photosOnly") == "1",
                "photos-only view reclaims caption height");
            double width = bar.ActualWidth;
            Click((Button)shell.FindName("HidePanel"));
            await WaitFor(() => !sidebar.IsVisible && bar.ActualWidth > width && library.Pref("showSidebar") == "0",
                "collapsing the sidebar expands the workspace and persists");
            await Capture(window, "gallery-photos-only");
            Click((Button)shell.FindName("ShowPanel"));
            await WaitFor(() => sidebar.IsVisible && library.Pref("showSidebar") == "1", "sidebar can be restored");
            photosOnly.IsChecked = false;
            await WaitFor(() => library.Pref("photosOnly") == "0" && panel.ExtentHeight == captionsHeight,
                "returning to caption mode restores the original row height");
            var favorite = gallery.Items.Cast<Photo>().First(p => p.Favorite);
            var container = gallery.ItemContainerGenerator.ContainerFromItem(favorite) as ListBoxItem;
            if (container == null) {
                panel.RevealIndex(gallery.Items.IndexOf(favorite));
                window.UpdateLayout();
                container = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(favorite);
            }
            var heart = Descendant<Button>(container);
            Assert(heart != null && heart.Name == "QuickHeart" && heart.IsVisible, "favorited photo exposes quick toggle");
            var undo = (Button)shell.FindName("UndoFavorite");
            panel.SetVerticalOffset(panel.VerticalOffset + 22);
            window.UpdateLayout();
            var offset = panel.VerticalOffset;
            Click(heart);
            await WaitFor(() => undo.IsVisible && !library.ById(favorite.Id).Favorite, "unfavoriting offers undo in the gallery");
            await Capture(window, "gallery-undo");
            Assert(panel.VerticalOffset == offset, "toggling a heart preserves a partially scrolled row");
            Click(undo);
            await WaitFor(() => !undo.IsVisible && library.ById(favorite.Id).Favorite &&
                library.Albums().All(a => library.List(a[0]).Any(p => p.Id == favorite.Id)),
                "undo in the gallery restores both album assignments");
            window.UpdateLayout();
            var plain = gallery.Items.Cast<Photo>().First(p => !p.Favorite && !p.Missing &&
                gallery.ItemContainerGenerator.ContainerFromItem(p) != null);
            var target = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(plain);
            Click(Descendant<Button>(target));
            await WaitFor(() => library.ById(plain.Id).Favorite, "tile heart adds favorite without opening the viewer");
            await WaitFor(() => gallery.Items.Cast<Photo>().Any(p => p.Id == plain.Id && p.Favorite), "gallery updates the favorite marker");
            window.UpdateLayout();
            var saved = gallery.Items.Cast<Photo>().Single(p => p.Id == plain.Id);
            var savedItem = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(saved);
            Click(Descendant<Button>(savedItem));
            await WaitFor(() => !library.ById(plain.Id).Favorite, "tile heart removes the favorite");
            Press(gallery, Key.Home);
            await WaitFor(() => panel.FirstIndex == 0, "home reveals first tile after gallery actions");
        }

        static async Task CheckGalleryKeys(MainWindow window, ListBox gallery) {
            double wide = window.Width;
            window.UpdateLayout();
            int wideColumns = Descendant<Tiles>(gallery).ColumnCount;
            try {
                window.Width = window.MinWidth;
                window.UpdateLayout();
                var tiles = Descendant<Tiles>(gallery);
                int columns = tiles.ColumnCount;
                Assert(columns > 1 && columns < wideColumns, "narrow gallery lays out fewer columns");
                Press(gallery, Key.Home);
                Assert(gallery.SelectedIndex == 0, "Home selects the first gallery item");
                Press(gallery, Key.Right);
                Assert(gallery.SelectedIndex == 1, "Right selects the next gallery tile");
                Press(gallery, Key.Down);
                Assert(gallery.SelectedIndex == 1 + columns, "Down keeps the visual column after resizing");
                Press(gallery, Key.Up);
                Assert(gallery.SelectedIndex == 1, "Up returns to the previous row in the same column");
                Press(gallery, Key.End);
                var last = gallery.Items[gallery.Items.Count - 1];
                await WaitFor(() => gallery.SelectedItem == last && gallery.ItemContainerGenerator.ContainerFromItem(last) != null,
                    "End reveals the final virtualized gallery tile");
                Press(gallery, Key.Home);
                await WaitFor(() => gallery.SelectedIndex == 0 && tiles.FirstIndex == 0, "Home returns to the top of the virtualized gallery");
            } finally { window.Width = wide; window.UpdateLayout(); }
        }

        static async Task CheckAppearance(MainWindow w, ListBox gallery) {
            var shell = (Grid)w.Content;
            double width = w.Width, height = w.Height;
            try {
                Theme.Apply(false, false);
                Assert(((SolidColorBrush)shell.Background).Color == Colors.White, "light appearance uses the updated gallery background");
                var searchHint = (TextBlock)shell.FindName("SearchHint");
                var searchShortcut = (Border)shell.FindName("SearchShortcut");
                var searchBox = (TextBox)shell.FindName("SearchBox");
                Assert(searchHint.Text == "搜索文件名或路径" && searchShortcut.IsVisible,
                    "wide search explains what it matches and shows its shortcut");
                var recent = Descendant<TextBlock>((Button)shell.FindName("RecentButton"), t => t.Text == "最近添加");
                Assert(recent != null, "capture the recent label, not the sidebar count");
                await Capture(w, "gallery-light", (TextBlock)shell.FindName("TitleText"), recent, searchHint);
                if (DesktopTextCapture.Enabled) {
                    var measured = new FrameworkElement[] { (TextBlock)shell.FindName("TitleText"), recent, searchHint };
                    await CaptureVariant(w, "gallery-light-gray-small", new FrameworkElement[] { recent, searchHint },
                        TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, measured);
                    await Capture(w, "gallery-light-restored", measured);
                }
                Theme.Apply(true, false);
                Assert(((SolidColorBrush)shell.Background).Color == Color.FromRgb(28, 28, 28), "dark appearance applies to the existing gallery");
                await Capture(w, "gallery-dark", (TextBlock)shell.FindName("TitleText"), recent, searchHint);
                if (DesktopTextCapture.Enabled) {
                    var headingForCapture = (TextBlock)shell.FindName("TitleText");
                    var labels = new FrameworkElement[] { headingForCapture, recent, searchHint };
                    // Change only the three measured text elements; do not switch UI culture,
                    // font, theme, active window, or text-formatting mode between variants.
                    await CaptureVariant(w, "gallery-dark-zh-cn", labels, FrameworkElement.LanguageProperty,
                        System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"));
                    // The headline is already grayscale. Change only the two smaller labels.
                    await CaptureVariant(w, "gallery-dark-gray-small", new FrameworkElement[] { recent, searchHint },
                        TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, labels);
                    await Capture(w, "gallery-dark-restored", labels);
                }

                Theme.Apply(false, true);
                Assert(Theme.HighContrast && ((SolidColorBrush)shell.Background).Color == SystemColors.WindowColor,
                    "contrast schemes override the app theme for the gallery background");
                var viewer = (Grid)shell.FindName("ViewerPage");
                Assert(((SolidColorBrush)viewer.Background).Color == SystemColors.WindowColor &&
                    ((SolidColorBrush)Theme.Brush("ViewerInk")).Color == SystemColors.WindowTextColor,
                    "viewer uses Windows contrast colors");
                Assert(((SolidColorBrush)Theme.Brush("FavoriteBadge")).Color == SystemColors.HighlightColor &&
                    ((SolidColorBrush)Theme.Brush("FavoriteBadgeInk")).Color == SystemColors.HighlightTextColor,
                    "favorite marker keeps the system contrast color pair");
                Theme.Apply(true, false);
                Assert(!Theme.HighContrast && ((SolidColorBrush)shell.Background).Color == Color.FromRgb(28,28,28),
                    "leaving system contrast restores the chosen app theme");

                w.Width = w.MinWidth; w.Height = w.MinHeight;
                w.UpdateLayout();
                Assert(shell.FindName("AddRoot") == null && shell.FindName("BatchMenu") == null &&
                    shell.FindName("OpenImage") == null, "old toolbar actions are replaced by selection");
                var heading = (TextBlock)shell.FindName("TitleText");
                Assert(TextOptions.GetTextFormattingMode(heading) == TextFormattingMode.Ideal &&
                    TextOptions.GetTextRenderingMode(heading) == TextRenderingMode.Grayscale, "gallery heading uses grayscale anti-aliasing with smooth outline measurement");
                foreach (var name in new[] { "SearchBox", "SelectionToggle", "SortPhotos", "FilterFiles" }) {
                    var control = (FrameworkElement)shell.FindName(name);
                    var rect = control.TransformToAncestor(shell).TransformBounds(new Rect(control.RenderSize));
                    Assert(rect.Left >= 0 && rect.Right <= shell.ActualWidth + 1 && rect.Width >= 52, name + " fits at minimum width");
                }
                bool compact = searchBox.ActualWidth < 215;
                Assert(searchHint.Text == (compact ? "搜索图片" : "搜索文件名或路径") && searchShortcut.IsVisible != compact,
                    "narrow-window search shows the complete label appropriate to its available width");
                var hintWidth = new FormattedText(searchHint.Text, System.Globalization.CultureInfo.CurrentUICulture,
                    searchHint.FlowDirection, new Typeface(searchHint.FontFamily, searchHint.FontStyle, searchHint.FontWeight, searchHint.FontStretch),
                    searchHint.FontSize, searchHint.Foreground, VisualTreeHelper.GetDpi(searchHint).PixelsPerDip).Width;
                Assert(searchHint.ActualWidth + 1 >= hintWidth, "the compact search hint fits its actual text");
                var tip = (string)searchBox.ToolTip;
                Assert(tip.StartsWith("搜索文件名或路径 (Ctrl+F)", StringComparison.Ordinal) &&
                    tip.Contains("folder:旅行 name:\"Tokyo Night\" ext:jpg"), "compact search explains scope, shortcut and query syntax");
                Assert(gallery.ActualHeight > 250, "compact layout preserves room for photos");
                await Capture(w, "gallery-compact", heading, recent, searchHint);
            } finally {
                w.Width = width; w.Height = height;
                Theme.Apply();
                w.UpdateLayout();
            }
        }

        static async Task CaptureVariant(Window window, string name, FrameworkElement[] changed,
            DependencyProperty property, object candidate, FrameworkElement[] measured = null) {
            var originals = changed.Select(x => x.ReadLocalValue(property)).ToArray();
            var effective = changed.Select(x => x.GetValue(property)).ToArray();
            var focused = Keyboard.FocusedElement;
            var source = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            try {
                for (int i = 0; i < changed.Length; i++) {
                    changed[i].SetValue(property, candidate);
                    changed[i].InvalidateMeasure();
                    changed[i].InvalidateVisual();
                }
                window.UpdateLayout();
                Assert(changed.All(x => Equals(x.GetValue(property), candidate)), name + " applies the requested variant");
                await Capture(window, name, measured ?? changed);
                Assert(ReferenceEquals(Keyboard.FocusedElement, focused) &&
                    new System.Windows.Interop.WindowInteropHelper(window).Handle == source,
                    name + " keeps the same focus and native window");
            } finally {
                for (int i = 0; i < changed.Length; i++) {
                    if (originals[i] == DependencyProperty.UnsetValue) changed[i].ClearValue(property);
                    else changed[i].SetValue(property, originals[i]);
                    // Restore the display list as well as the dependency property value.
                    changed[i].InvalidateMeasure();
                    changed[i].InvalidateVisual();
                }
                window.UpdateLayout();
            }
            Assert(changed.Select(x => x.GetValue(property)).SequenceEqual(effective), name + " restores the baseline");
        }

        static Task Capture(Window window, string name, params FrameworkElement[] controls) {
            window.UpdateLayout();
            return CaptureSurface((FrameworkElement)window.Content, name, controls);
        }

        static async Task CaptureSurface(FrameworkElement target, string name, params FrameworkElement[] controls) {
            string folder = Environment.GetEnvironmentVariable("FRAMESHELF_PREVIEW_DIR");
            bool desktop = DesktopTextCapture.Enabled &&
                (controls.Length > 0 || new[] { "menu-light", "menu-dark", "submenu-dark", "text-menu-dark" }.Contains(name));
            if (!desktop && string.IsNullOrEmpty(folder)) return;
            target.UpdateLayout();
            await Task.Delay(280);
            if (desktop) DesktopTextCapture.Save(target, name, controls.Where(x => x != null).ToArray());
            SavePreview(target, name);
        }

        static void SavePreview(FrameworkElement target, string name) {
            string folder = Environment.GetEnvironmentVariable("FRAMESHELF_PREVIEW_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            target.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth), (int)Math.Ceiling(target.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(target);
            var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(Directory.CreateDirectory(folder).FullName, name + ".jpg"))) encoder.Save(file);
        }

        static void Click(Button button) {
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        }
        static void Press(UIElement target, Key key) {
            target.Focus();
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
        }
        static void Wheel(UIElement target, int delta) {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            target.RaiseEvent(args);
        }
        static T Descendant<T>(DependencyObject parent, Func<T, bool> match = null) where T : DependencyObject {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
                var child = VisualTreeHelper.GetChild(parent, i);
                var candidate = child as T;
                var found = candidate != null && (match == null || match(candidate)) ? candidate : Descendant<T>(child, match);
                if (found != null) return found;
            }
            return null;
        }
        static async Task WaitFor(Func<bool> condition, string detail,int attempts=120) {
            for (int i = 0; i < attempts && !condition(); i++) await Task.Delay(25);
            Assert(condition(), detail);
        }
        static void Assert(bool condition, string detail) {
            if (!condition) throw new InvalidOperationException("Failed: " + detail);
            Console.WriteLine("OK " + detail);
        }
    }
}
)) {
            $root = $node; break
        }
    }
}
if (!$root) { 'No Windows Settings window in this desktop session.'; return }
'Settings root: ' + $root.Current.Name + ' | ' + $root.Current.ClassName
$elements = $root.FindAll($scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
foreach ($node in $elements) {
    $c = $node.Current
    if ($c.Name -match '(?i)scale|scaling|display resolution|display settings|100%|125%|150%' -or
        $c.AutomationId -match '(?i)scale|scaling') {
        $patterns = ($node.GetSupportedPatterns() | ForEach-Object ProgrammaticName) -join ', '
        '{0} | {1} | id={2} | enabled={3} | {4}' -f $c.Name,$c.ControlType.ProgrammaticName,$c.AutomationId,$c.IsEnabled,$patterns
    }
}
";
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            var exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var info = new System.Diagnostics.ProcessStartInfo(exe, "-NoLogo -NoProfile -NonInteractive -STA -EncodedCommand " + encoded) {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            var report = new List<string>();
            try {
                using (var process = System.Diagnostics.Process.Start(info)) {
                    var stdout = process.StandardOutput.ReadToEndAsync();
                    var stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(18000)) {
                        process.Kill();
                        report.Add("Settings inspection expired; no scale change attempted.");
                    } else report.Add("Settings probe exit code " + process.ExitCode);
                    report.Add(stdout.GetAwaiter().GetResult());
                    report.Add(stderr.GetAwaiter().GetResult());
                }
            } catch (Exception error) { report.Add("Settings inspection unavailable: " + error.Message); }
            foreach (string line in report) Console.WriteLine(line);
            File.WriteAllLines(Path.Combine(Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR"),
                "display-settings-capabilities.txt"), report);
        }

        // Keep capture modes in independent processes, with repeated controls and an
        // identical image root. Never feed one mode's WPF render state into the next.
        static void CaptureDesktopTextMatrix(string output, string sharedPictures) {
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var desktopFolder = Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR");
            var states = new[] { "auto-a", "gray-a", "gray-b", "auto-b" };
            foreach (string theme in new[] { "light", "dark" }) {
                foreach (string state in states) {
                    string run = theme + "-" + state;
                    string data = Path.Combine(output, "desktop-text-library", run);
                    var start = new System.Diagnostics.ProcessStartInfo(exe,
                        "\"" + data + "\" \"" + sharedPictures + "\" --desktop-text-process " + theme + " " +
                        (state.StartsWith("auto-", StringComparison.Ordinal) ? "auto" : "gray") + " " + run) {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    start.EnvironmentVariables["FRAMESHELF_DESKTOP_TEXT_DIR"] = Path.Combine(desktopFolder, "fresh", run);
                    start.EnvironmentVariables.Remove("FRAMESHELF_PREVIEW_DIR");
                    using (var child = System.Diagnostics.Process.Start(start)) {
                        Assert(child != null, "starts independent native text process " + run);
                        var stdout = child.StandardOutput.ReadToEndAsync();
                        var stderr = child.StandardError.ReadToEndAsync();
                        if (!child.WaitForExit(30000)) {
                            child.Kill();
                            throw new TimeoutException("Timed out capturing " + run);
                        }
                        Console.Write(stdout.GetAwaiter().GetResult());
                        Console.Error.Write(stderr.GetAwaiter().GetResult());
                        Assert(child.ExitCode == 0, "independent Windows text capture " + run + " (exit " + child.ExitCode + ")");
                    }
                }
            }
        }

        static int CaptureDesktopTextProcess(string data, string pictures, string theme, string mode, string run) {
            Assert(DesktopTextCapture.Enabled, "fresh capture needs a native desktop output folder");
            Assert(theme == "light" || theme == "dark", "recognized fixed capture theme");
            Assert(mode == "auto" || mode == "gray", "recognized fixed capture rendering mode");
            Assert(!Directory.Exists(data), "fresh capture has isolated library state");
            Program.ConfigureDpi();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Apply(theme == "dark", false);
            Theme.Styles();
            using (var library = new Library(data)) {
                library.SetPref("appearanceTheme", theme);
                library.AddRoot(pictures);
                library.Scan(System.Threading.CancellationToken.None);
                int count = library.List("recent").Count;
                Assert(count > 0, "shared synthetic root is not empty");
                var window = new MainWindow(library, null) { ShowInTaskbar = false, ShowActivated = true };
                Theme.Apply(theme == "dark", false);
                var shell = (Grid)window.Content;
                var rendering = mode == "gray" ? TextRenderingMode.Grayscale : TextRenderingMode.Auto;
                TextOptions.SetTextRenderingMode(shell, rendering);
                DesktopTextCapture.Prepare(window);
                window.Loaded += async (sender, e) => {
                    try {
                        var gallery = (ListBox)shell.FindName("Gallery");
                        var search = (TextBlock)shell.FindName("SearchHint");
                        var title = (TextBlock)shell.FindName("TitleText");
                        var recentButton = (Button)shell.FindName("RecentButton");
                        await WaitFor(() => {
                            window.UpdateLayout();
                            return window.IsActive && gallery.Items.Count == count && search.IsVisible &&
                                search.Text.Length > 0 && Descendant<TextBlock>(recentButton, t => t.Text == "最近添加") != null;
                        }, "fixed gallery view is active, populated, and has both Chinese text labels");
                        var recent = Descendant<TextBlock>(recentButton, t => t.Text == "最近添加");
                        Assert(Theme.Dark == (theme == "dark") && !Theme.HighContrast, "capture preserves requested theme");
                        Assert(TextOptions.GetTextRenderingMode(recent) == rendering &&
                            TextOptions.GetTextRenderingMode(search) == rendering,
                            "both measured small labels inherit the mode fixed before Show");
                        Assert(TextOptions.GetTextRenderingMode(title) == TextRenderingMode.Grayscale,
                            "title stays a candidate-independent control");
                        await Capture(window, "gallery", title, recent, search);
                        SaveFreshRegions(window, run, "gallery", title, recent, search);

                        Click((Button)shell.FindName("SettingsButton"));
                        var host = (ContentControl)shell.FindName("SettingsHost");
                        await WaitFor(() => host.IsVisible && host.Content is Grid, "settings is in the active window");
                        var nav = Logical<ListBox>(host.Content as Grid).Single(x => x.Name == "SettingsNav");
                        nav.SelectedIndex = 1;
                        var paths = Logical<ListBox>(host.Content as Grid).Single(x => x.Name == "ScanDirectories");
                        paths.SelectedItem = pictures;
                        window.UpdateLayout();
                        await WaitFor(() => {
                            window.UpdateLayout();
                            var item = paths.ItemContainerGenerator.ContainerFromItem(pictures);
                            return item != null && Descendant<TextBlock>(item, t => t.Text == pictures) != null;
                        }, "registered directory is realized and measured");
                        var row = (ListBoxItem)paths.ItemContainerGenerator.ContainerFromItem(pictures);
                        var pathLabel = Descendant<TextBlock>(row, t => t.Text == pictures);
                        Assert(pathLabel != null && TextOptions.GetTextRenderingMode(pathLabel) == rendering,
                            "settings path inherits the mode fixed before Show");
                        await Capture(window, "settings", nav, pathLabel);
                        SaveFreshRegions(window, run, "settings", pathLabel);
                        window.Close();
                        window.WaitForWork();
                        app.Shutdown(0);
                    } catch (Exception error) {
                        Console.Error.WriteLine(error);
                        app.Shutdown(1);
                    }
                };
                return app.Run(window);
            }
        }

        static void SaveFreshRegions(Window window, string run, string view, params TextBlock[] labels) {
            Assert(window.IsActive, "captures keep the FrameShelf window active");
            var folder = Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR");
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
                var lines = labels.Select(label => {
                    var corner = label.PointToScreen(new Point(0, 0));
                    var end = label.PointToScreen(new Point(label.ActualWidth, label.ActualHeight));
                    return FormattableString.Invariant($"{label.Name}\t{label.Text}\t{corner.X:F0}\t{corner.Y:F0}\t{end.X:F0}\t{end.Y:F0}");
                });
                File.WriteAllLines(Path.Combine(folder, view + "-regions.tsv"),
                    new[] { run + "\t" + process.Id, "name\ttext\tleft\ttop\tright\tbottom" }.Concat(lines));
            }
        }

        // Optional measurement, not a time threshold that can make CI flaky.
        static void MeasureIdleScans(string output) {
            const int count = 10000;
            byte[] photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aY2kAAAAASUVORK5CYII=");
            string root = Directory.CreateDirectory(Path.Combine(output, "pictures")).FullName;
            for (int group = 0; group < 20; group++) {
                string directory = Directory.CreateDirectory(Path.Combine(root, "batch-" + group)).FullName;
                for (int i = 0; i < count / 20; i++)
                    File.WriteAllBytes(Path.Combine(directory, "image-" + i + ".png"), photo);
            }
            using (var lib = new Library(Path.Combine(output, "benchmark-library")))
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
                lib.AddRoot(root);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Assert(!lib.Scan(System.Threading.CancellationToken.None), "initial benchmark scan completes");
                Console.WriteLine(FormattableString.Invariant($"idle-scan seed: {count} files, {clock.Elapsed.TotalMilliseconds:F1} ms"));
                Assert(lib.List("recent").Count == count, "benchmark has its full image count");
                long revision = lib.Revision;
                for (int i = 0; i < 10; i++) {
                    bool baseline = i % 2 == 0;
                    process.Refresh();
                    var cpu = process.TotalProcessorTime;
                    clock.Restart();
                    bool retry = lib.Scan(System.Threading.CancellationToken.None, verifyEveryRow: baseline);
                    clock.Stop();
                    process.Refresh();
                    var used = process.TotalProcessorTime - cpu;
                    Assert(!retry && lib.Revision == revision, "unchanged scan neither writes nor schedules retries");
                    Console.WriteLine(FormattableString.Invariant(
                        $"idle-scan {(baseline ? "baseline" : "candidate")} {i / 2}: {count} files, wall={clock.Elapsed.TotalMilliseconds:F1} ms, cpu={used.TotalMilliseconds:F1} ms"));
                }
            }
        }

        static void MeasureDuplicateSort(string output, string demo) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "repeat-pictures")).FullName;
            string[] samples = Directory.GetFiles(demo, "*.jpg");
            var token = System.Threading.CancellationToken.None;
            using (var library = new Library(Path.Combine(output, "sort-library"))) {
                for (int i = 0; i < 360; i++) File.Copy(samples[i % samples.Length], Path.Combine(folder, "picture-" + i + ".jpg"));
                library.AddRoot(folder);
                library.Scan(token);
                var photos = library.List("recent");
                var snapshot = DuplicateSearch.Run(photos, token);
                Assert(photos.Count == 360 && snapshot.Photos.Count == photos.Count, "benchmark compares 360 indexed copies");
                snapshot.Reorder(photos, GallerySort.Name);
                foreach (var sort in new[] {GallerySort.Name, GallerySort.Modified, GallerySort.Oldest, GallerySort.Largest, GallerySort.Newest}) {
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var full = DuplicateSearch.Run(GalleryQuery.Apply(photos, "", sort, FileAvailability.Duplicates), token);
                    double fullMs = timer.Elapsed.TotalMilliseconds;
                    timer.Restart();
                    snapshot = snapshot.Reorder(photos, sort);
                    double sortMs = timer.Elapsed.TotalMilliseconds;
                    Assert(snapshot.Photos.Select(p => p.Id).SequenceEqual(full.Photos.Select(p => p.Id)) &&
                        snapshot.Photos.Select(p => p.DuplicateGroup).SequenceEqual(full.Photos.Select(p => p.DuplicateGroup)) &&
                        snapshot.ExtraCopies.Select(p => p.Id).SequenceEqual(full.ExtraCopies.Select(p => p.Id)),
                        "in-memory order, groups and suggestions match a full scan for " + sort);
                    Console.WriteLine("duplicate sort {0}: rescan={1:F3} ms, reorder={2:F3} ms", sort, fullMs, sortMs);
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr reserved);

        static void CheckDuplicateJunction(string output) {
            string alias = Path.Combine(output, "duplicate-root-junction");
            if (Environment.GetEnvironmentVariable("FRAMESHELF_TEST_JUNCTION") != "1") return;
            string original = Path.Combine(output, "duplicate-real-root");
            Assert(Directory.Exists(original) && (File.GetAttributes(alias) & FileAttributes.ReparsePoint) != 0,
                "Windows smoke fixture has an actual directory junction");
            var token = System.Threading.CancellationToken.None;
            var path = Path.Combine(original, "only-copy.png");
            File.WriteAllBytes(path, new byte[] { 11, 4, 71 });
            var hash = Sha256(path);
            using (var lib = new Library(Path.Combine(output, "duplicate-junction-library"))) {
                lib.AddRoot(original);
                lib.AddRoot(alias);
                lib.Scan(token);
                var indexed = lib.List("recent");
                Assert(indexed.Count == 2 && indexed.Select(p => p.Id).Distinct().Count() == 2 &&
                    !string.IsNullOrEmpty(indexed[0].Identity) && indexed[0].Identity == indexed[1].Identity,
                    "explicit real and junction roots index two paths to one physical file");
                var review = DuplicateSearch.Run(indexed, token, indexedAliases: lib.AmbiguousFileIdentities());
                Assert(review.Groups == 0 && review.Skipped == 2,
                    "a Windows junction does not create a retained duplicate");
                bool refused = false;
                try { lib.Recycle(indexed[0].InDuplicateGroup(1)); }
                catch (IOException error) { refused = error.Message.Contains("其他路径"); }
                Assert(refused && Sha256(path).SequenceEqual(hash) &&
                    Sha256(Path.Combine(alias, "only-copy.png")).SequenceEqual(hash),
                    "rejecting a junction alias keeps the only original byte-for-byte");
            }
        }

        static void CheckDuplicateAliases(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "duplicate-aliases")).FullName;
            var token = System.Threading.CancellationToken.None;
            using (var lib = new Library(Path.Combine(output, "duplicate-aliases-library"))) {
                string source = Path.Combine(root, "source.png"), alias = Path.Combine(root, "alias.png"),
                    other = Path.Combine(root, "independent.png");
                File.WriteAllBytes(source, new byte[] {17, 31, 5});
                Assert(CreateHardLink(alias, source, IntPtr.Zero), "test fixture creates an NTFS hard link");
                File.Copy(source, other);
                var original = lib.Track(source);
                var linked = lib.Track(alias);
                var independent = lib.Track(other);
                Assert(original.Id != linked.Id && original.Identity == linked.Identity &&
                    original.Identity != independent.Identity, "separate indexed paths can share a physical identity");
                var all = DuplicateSearch.Run(new List<Photo> { original, linked, independent }, token);
                Assert(all.Groups == 0 && all.Skipped == 2, "aliases never count as independent keepers or excess copies");
                var scoped = new List<Photo> { independent, original };
                var filtered = DuplicateSearch.Run(scoped, token, indexedAliases: lib.AmbiguousFileIdentities());
                Assert(filtered.Groups == 0 && filtered.Skipped == 1, "the review also excludes aliases outside the current filter");
                filtered = DuplicateSearch.Run(scoped, token); // Simulate stale knowledge of the global index.
                Assert(filtered.Groups == 1 && filtered.ExtraCopies.Single().Id == original.Id,
                    "the indexed alias may be outside the current comparison scope");
                filtered.VerifyForRecycle(filtered.ExtraCopies, token);
                bool refused = false;
                try { lib.Recycle(filtered.ExtraCopies.Single()); }
                catch (IOException error) { refused = error.Message.Contains("其他路径"); }
                Assert(refused && File.Exists(source) && File.Exists(alias) && File.Exists(other),
                    "filesystem recycle rejects an alias hidden from the filtered review without modifying files");
            }
        }

        static void CheckDuplicates(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "duplicates")).FullName;
            var token = System.Threading.CancellationToken.None;
            using (var lib = new Library(Path.Combine(output, "duplicates-library"))) {
                var originals = new List<Photo>();
                foreach (int value in new[] { 9, 4, 1, 4, 9, 9, 4 }) {
                    string path = Path.Combine(root, "image-" + originals.Count + ".png");
                    var bytes = new byte[130000];
                    bytes[bytes.Length - 1] = (byte)value;
                    File.WriteAllBytes(path, bytes);
                    originals.Add(lib.Track(path));
                }
                File.Delete(originals[5].FilePath);
                originals[6].Missing = true;
                var found = DuplicateSearch.Run(originals, token);
                Assert(found.Groups == 2 && found.Skipped == 1 && found.Photos.Select(p => p.Id)
                    .SequenceEqual(new[] { 0, 4, 1, 3 }.Select(i => originals[i].Id)),
                    "duplicates group by full contents in input order, skipping missing and unreadable paths");
                Assert(found.Photos.Select(p => p.DuplicateGroup).SequenceEqual(new[] { 1, 1, 2, 2 }) &&
                    originals.All(p => p.DuplicateGroup == 0), "duplicate numbers never leak into the unfiltered gallery");
                Assert(MainWindow.RecyclePrompt(found.Photos.Take(3).ToList(), found.Photos).Contains("1 组") &&
                    !MainWindow.RecyclePrompt(found.Photos.Take(1).ToList(), found.Photos).Contains("全部副本"),
                    "recycle prompt warns only when all displayed copies of a group are selected");
                Assert(found.ExtraCopies.Select(p => p.Id).SequenceEqual(new[] { originals[4].Id, originals[3].Id }),
                    "copy suggestions leave the first item of each unstarred group alone");
                found.VerifyForRecycle(found.ExtraCopies, token);
                found.VerifyForRecycle(found.Photos, token); // A confirmed whole group of independent files remains valid.
                originals[4].Favorite = originals[1].Favorite = originals[3].Favorite = true;
                var starred = found.Reorder(originals, GallerySort.Newest);
                Assert(starred.ExtraCopies.Single().Id == originals[0].Id && !starred.ExtraCopies.Any(p => p.Favorite),
                    "all favorites are kept even when the first copy is not a favorite");
                originals[4].Favorite = originals[1].Favorite = originals[3].Favorite = false;
                using (File.Open(originals[0].FilePath, FileMode.Open, FileAccess.Write, FileShare.None)) {
                    var reversed = found.Reorder(originals.AsEnumerable().Reverse().ToList(), GallerySort.Newest);
                    Assert(reversed.Skipped == 1 && reversed.Photos.Count == 4 &&
                        reversed.ExtraCopies.Select(p => p.Id).SequenceEqual(new[] { originals[0].Id, originals[1].Id }),
                        "reordering uses the completed comparison without opening locked files");
                    bool unavailable = false;
                    try { found.VerifyForRecycle(found.ExtraCopies, token); }
                    catch (IOException) { unavailable = true; }
                    Assert(unavailable, "recycle preflight refuses an unreadable last keeper");
                    var locked = DuplicateSearch.Run(originals, token);
                    Assert(locked.Groups == 1 && locked.Skipped == 2, "a locked file cannot make a false duplicate pair");
                }
                var edited = originals[4];
                byte[] originalBytes = File.ReadAllBytes(edited.FilePath);
                var changedBytes = (byte[])originalBytes.Clone();
                changedBytes[0] ^= 1;
                File.WriteAllBytes(edited.FilePath, changedBytes);
                File.SetLastWriteTimeUtc(edited.FilePath, new DateTime(edited.Stamp, DateTimeKind.Utc));
                bool editedRejected = false;
                try { found.VerifyForRecycle(found.ExtraCopies, token); }
                catch (IOException) { editedRejected = true; }
                Assert(editedRejected && File.ReadAllBytes(edited.FilePath).SequenceEqual(changedBytes),
                    "preflight detects a changed selected file even with the same size and timestamp");
                File.WriteAllBytes(edited.FilePath, originalBytes);
                File.SetLastWriteTimeUtc(edited.FilePath, new DateTime(edited.Stamp, DateTimeKind.Utc));
                var reordered = found.Reorder(originals, GallerySort.Name);
                reordered.VerifyForRecycle(reordered.ExtraCopies, token);
                bool stopped = false;
                try { found.VerifyForRecycle(found.ExtraCopies, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { stopped = true; }
                Assert(stopped && File.Exists(edited.FilePath), "canceling duplicate preflight does not modify files");
                string replaced = originals[1].FilePath;
                File.Move(replaced, replaced + ".bak");
                File.Copy(replaced + ".bak", replaced);
                File.SetLastWriteTimeUtc(replaced, new DateTime(originals[1].Stamp, DateTimeKind.Utc));
                var stale = DuplicateSearch.Run(originals, token);
                Assert(stale.Groups == 1 && stale.Skipped == 2, "replaced files with matching metadata are skipped");
                bool canceled = false;
                try { DuplicateSearch.Run(originals, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled && lib.List("recent").Count == originals.Count, "a canceled comparison leaves library records intact");
            }
        }

        static void CheckSiblings(string output) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "preview-目录")).FullName;
            var token = System.Threading.CancellationToken.None;
            var paths = Enumerable.Range(0, 140).Select(i => Path.Combine(folder, "it's-" + i + ".png")).ToArray();
            byte[] image = Convert.FromBase64String(WorkflowPng);
            foreach (var path in paths) File.WriteAllBytes(path, image);
            File.WriteAllText(Path.Combine(folder, "skip.txt"), "ignored");
            using (var lib = new Library(Path.Combine(output, "preview-index"))) {
                var first = lib.PreviewFile(paths[10]);
                var favorite = lib.SetFavorite(lib.PreviewFile(paths[139]), true);
                var old = lib.SetFavorite(lib.PreviewFile(paths[2]), true);
                File.Move(paths[2], paths[2] + ".bak");
                File.Copy(paths[2] + ".bak", paths[2]);
                long before = lib.Revision;
                var items = lib.PreviewSiblings(first, token);
                Assert(items.Select(p => p.FilePath).SequenceEqual(paths) && ReferenceEquals(first, items[10]),
                    "multiple preview batches retain natural order, ignore non-images and keep the active photo");
                Assert(items[139].Favorite && items[139].Id == favorite.Id && items[2].Id == null && !items[2].Favorite,
                    "preview batches preserve indexed favorites but never transfer them to replacement files");
                Assert(items[1].Size == image.Length && items[1].Stamp == File.GetLastWriteTimeUtc(paths[1]).Ticks &&
                    lib.Revision == before && lib.List("recent").Count == 2 && lib.ById(old.Id).Favorite,
                    "preview metadata is accurate and opening neighbors never imports them");
                bool canceled = false;
                try { lib.PreviewSiblings(first, new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled, "navigating away cancels sibling enumeration");
            }
        }

        static void MeasureSiblings(string output) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "preview-benchmark")).FullName;
            var token = System.Threading.CancellationToken.None;
            byte[] image = Convert.FromBase64String(WorkflowPng);
            for (int i = 0; i < 2000; i++) File.WriteAllBytes(Path.Combine(folder, i + ".png"), image);
            using (var lib = new Library(Path.Combine(output, "preview-benchmark-index"))) {
                var first = lib.PreviewFile(Path.Combine(folder, "0.png"));
                for (int pass = 0; pass < 10; pass++) {
                    bool baseline = pass % 2 == 0;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var photos = baseline ? Directory.EnumerateFiles(folder).Where(Library.Supported)
                        .OrderBy(Path.GetFileName, FileNameOrder.Logical).ThenBy(p => p, StringComparer.Ordinal)
                        .Select(p => p == first.FilePath ? first : lib.PreviewFile(p)).ToList()
                        : lib.PreviewSiblings(first, token);
                    timer.Stop();
                    Assert(photos.Count == 2000 && photos[10].Name == "10.png", "complete ordered filmstrip");
                    Console.WriteLine(FormattableString.Invariant(
                        $"siblings {(baseline ? "individual" : "batch")} {pass / 2}: wall={timer.Elapsed.TotalMilliseconds:F1} ms"));
                }
            }
        }

        static void CheckBatchScan(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "batch-import")).FullName;
            string home = Path.Combine(output, "batch-import-library");
            var token = System.Threading.CancellationToken.None;
            var paths = Enumerable.Range(0, 70).Select(i => Path.Combine(root, i + ".png")).ToArray();
            byte[] bytes = Convert.FromBase64String(WorkflowPng);
            foreach (string path in paths) File.WriteAllBytes(path, bytes);
            using (var lib = new Library(home)) {
                lib.AddRoot(root);
                using (File.Open(paths[10], FileMode.Open, FileAccess.Write, FileShare.None)) {
                    Assert(lib.Scan(token), "an unfinished file requests another scan");
                    Assert(lib.List("recent").Count == paths.Length - 1 && lib.ByPath(paths[10]) == null,
                        "other files import exactly once across batch boundaries and a locked file");
                }
                Assert(!lib.Scan(token) && lib.List("recent").Count == paths.Length, "retry imports only the previously locked file");
                long version = lib.Revision;
                Assert(!lib.Scan(token) && version == lib.Revision, "an unchanged batched library stays idle");
                bool canceled = false;
                try { lib.Scan(new System.Threading.CancellationToken(true)); }
                catch (OperationCanceledException) { canceled = true; }
                Assert(canceled && version == lib.Revision, "a canceled scan leaves the library unchanged");
            }
        }

        static void CheckWatchPaths(string output, string demo) {
            string home = Path.Combine(output, "watch-library");
            string root = Directory.CreateDirectory(Path.Combine(output, "watch-root")).FullName;
            string nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
            string outside = Directory.CreateDirectory(root + "-other").FullName;
            string source = Path.Combine(demo, "study-1.jpg");
            string inside = Path.Combine(nested, "inside.jpg");
            string external = Path.Combine(outside, "outside.jpg");
            File.Copy(source, inside);
            File.Copy(source, external);
            using (var lib = new Library(home)) {
                lib.AddRoot(root);
                lib.Track(inside);
                var initial = lib.WatchPaths();
                Assert(initial.Count == 1 && initial[root], "a recursive watcher covers all nested pictures");
                long before = lib.Revision;
                lib.SetPref("viewer", "test-id");
                Assert(lib.Revision != before && ReferenceEquals(initial, lib.WatchPaths()),
                    "viewing preferences still trigger backups without rebuilding watch paths");
                lib.Track(external);
                var expanded = lib.WatchPaths();
                Assert(expanded.Count == 2 && !expanded[outside], "a sibling with a common prefix needs its own nonrecursive watcher");
                File.Delete(external);
                lib.Scan(System.Threading.CancellationToken.None);
                Assert(lib.ByPath(external).Missing && !lib.WatchPaths()[outside], "missing external pictures keep a watcher");
                using (var other = new Library(home)) {
                    other.RemoveRoot(root);
                    var reduced = lib.WatchPaths();
                    Assert(!reduced.ContainsKey(root) && !reduced[nested], "another connection changing roots invalidates the watch list");
                    other.ForgetMissing(other.ByPath(external).Id);
                    Assert(!lib.WatchPaths().ContainsKey(outside), "removing a directory's last record releases its watch");
                }
            }
        }

        static void CheckGalleryQuery() {
            var newest = new Photo { FilePath = Path.Combine("旅行", "Sunrise.JPG"), Added = 3, Stamp = 10, Size = 11 };
            var portrait = new Photo { FilePath = Path.Combine("旅行", "Portrait.jpg"), Added = 2, Stamp = 20, Size = 30, Missing = true };
            var oldest = new Photo { FilePath = Path.Combine("参考", "Archive.png"), Added = 1, Stamp = 30, Size = 20 };
            var numbered = new List<Photo> {
                new Photo { FilePath = Path.Combine("旅行", "相册-10.jpg") },
                new Photo { FilePath = Path.Combine("旅行", "相册-2.jpg") },
                new Photo { FilePath = Path.Combine("旅行", "相册-1.jpg") }
            };
            Assert(GalleryQuery.Apply(numbered, "", GallerySort.Name, FileAvailability.All)
                .SequenceEqual(new[] { numbered[2], numbered[1], numbered[0] }), "gallery sorts numbered file names as 1, 2, 10");
            var city = new Photo { FilePath = @"D:\旅行\Tokyo Night 01.JPG" };
            var other = new Photo { FilePath = @"D:\Tokyo Night\旅行 01.jpg.png" };
            var split = new Photo { FilePath = @"D:\旅行\Tokyo 01 Night.jpg" };
            var album = new List<Photo> { city, other, split };
            Assert(GalleryQuery.Apply(album, "folder:旅行 NAME:\"tokyo night\" ext:.jpg 01", GallerySort.Newest, FileAvailability.All).Single() == city,
                "scoped search combines phrases, extension and plain terms");
            Assert(GalleryQuery.Apply(album, "name:旅行 folder:\"Tokyo Night\" ext:png", GallerySort.Newest, FileAvailability.All).Single() == other,
                "file and folder terms search separate parts of the path");
            Assert(GalleryQuery.Apply(album, "ext:jpg", GallerySort.Newest, FileAvailability.All).SequenceEqual(new[] { city, split }),
                "extension matches only the final suffix");
            Assert(GalleryQuery.Apply(album, "\"Tokyo Night", GallerySort.Newest, FileAvailability.All).SequenceEqual(new[] { city, other }),
                "typing an unfinished phrase keeps contiguous matches");
            Assert(GalleryQuery.Apply(album, @"""D:\旅行\Tokyo Night 01.JPG""", GallerySort.Newest, FileAvailability.All).Single() == city,
                "quoted Windows paths retain the drive letter");
            var photos = new List<Photo> { newest, portrait, oldest };
            Assert(GalleryQuery.Apply(photos, "  .jpg  旅行\t", GallerySort.Name, FileAvailability.All).SequenceEqual(new[] { portrait, newest }),
                "gallery search combines folder and file terms independently of case and sorts by name");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Oldest, FileAvailability.Available).SequenceEqual(new[] { oldest, newest }), "gallery filters available files before sorting");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Largest, FileAvailability.Missing).Single() == portrait, "gallery finds missing originals");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Largest, FileAvailability.All).SequenceEqual(new[] { portrait, oldest, newest }), "gallery sorts by length");
            Assert(GalleryQuery.Apply(photos, "", GallerySort.Modified, FileAvailability.All).SequenceEqual(new[] { oldest, portrait, newest }), "gallery sorts by modification date");
        }

        static void CheckThumbnailDimensions(string output) {
            var path = Path.Combine(output, "portrait.png");
            var tall = BitmapSource.Create(80, 1280, 96, 96, PixelFormats.Gray8, null, new byte[80 * 1280], 80);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(tall));
            using (var stream = File.Create(path)) encoder.Save(stream);
            var thumb = Imaging.Decode(path, 320);
            Assert(thumb.PixelHeight == 320 && thumb.PixelWidth == 20, "portrait thumbnail constrains its long edge and keeps aspect ratio");
            Assert(Imaging.Decode(path, 0).PixelHeight == 1280, "large viewer decodes the original resolution");
        }

        static void CheckJpegOrientation(string output) {
            // Eight orientations on asymmetric luminance quadrants; both dimensions and flips matter.
            const int width = 640, height = 480;
            byte[] pixels = new byte[width * height];
            byte[] shades = { 32, 82, 163, 227 };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = shades[(y < height / 2 ? 0 : 2) + (x < width / 2 ? 0 : 1)];
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, pixels, width);
            int[,] cornerOrder = {{0,1,2,3},{1,0,3,2},{3,2,1,0},{2,3,0,1},{0,2,1,3},{2,0,3,1},{3,1,2,0},{1,3,0,2}};
            for (ushort orientation = 1; orientation <= 8; orientation++) {
                string path = Path.Combine(output, "exif-" + orientation + ".jpg");
                var metadata = new BitmapMetadata("jpg");
                metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
                var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
                encoder.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
                using (var file = File.Create(path)) encoder.Save(file);
                var original = Sha256(path);
                foreach (int edge in new[] { 0, 320 }) {
                    var bitmap = new FormatConvertedBitmap(Imaging.Decode(path, edge), PixelFormats.Gray8, null, 0);
                    int longSide = edge == 0 ? width : edge, shortSide = edge == 0 ? height : 240;
                    Assert(bitmap.PixelWidth == (orientation >= 5 ? shortSide : longSide)
                        && bitmap.PixelHeight == (orientation >= 5 ? longSide : shortSide), "EXIF dimensions " + orientation + " at " + edge);
                    var pixel = new byte[1];
                    for (int corner = 0; corner < 4; corner++) {
                        int x = bitmap.PixelWidth * (corner % 2 == 0 ? 1 : 3) / 4;
                        int y = bitmap.PixelHeight * (corner < 2 ? 1 : 3) / 4;
                        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 1, 0);
                        Assert(Math.Abs(pixel[0] - shades[cornerOrder[orientation - 1, corner]]) <= 6,
                            "EXIF corner " + corner + " maps correctly in orientation " + orientation + " at " + edge);
                    }
                }
                Assert(original.SequenceEqual(Sha256(path)), "EXIF display leaves the original JPEG untouched");
            }
        }

        static async Task MeasureThumbnails(string output, string demo) {
            var token = System.Threading.CancellationToken.None;
            var root = Path.Combine(output, "thumbs");
            var cache = new ThumbnailCache(root);
            var photos = Directory.GetFiles(demo, "*.jpg").Select(Photo.Temporary).ToArray();
            Assert(photos.Length > 0, "thumbnail benchmark has sample files");
            foreach (var photo in photos) {
                photo.Id = Guid.NewGuid().ToString("N");
                await cache.Load(photo, token);
                await Imaging.LoadThumbnail(photo, root, token);
            }
            // Compare repeat visits with a warm disk cache, excluding the initial decode and writes.
            for (int pass = 0; pass < 10; pass++) {
                bool memory = pass % 2 != 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int repeat = 0; repeat < 20; repeat++) {
                    foreach (var photo in photos) {
                        var bitmap = memory ? await cache.Load(photo, token) : await Imaging.LoadThumbnail(photo, root, token);
                        if (bitmap == null) throw new InvalidOperationException("Missing thumbnail");
                    }
                }
                clock.Stop();
                Console.WriteLine(FormattableString.Invariant(
                    $"thumbnails {(memory ? "memory" : "disk")} {pass / 2}: {photos.Length * 20} loads, wall={clock.Elapsed.TotalMilliseconds:F3} ms"));
            }
        }

        static async Task CheckMemoryThumbnails(string output) {
            string root = Path.Combine(output, "memory-thumbnails");
            var token = System.Threading.CancellationToken.None;
            var photos = Enumerable.Range(0, 3).Select(i => {
                var photo = Photo.Temporary(Path.Combine(output, "portrait.png"));
                photo.Id = Guid.NewGuid().ToString("N");
                return photo;
            }).ToArray();
            var cache = new ThumbnailCache(root, 2 * 20 * 320 * 4);
            var first = await cache.Load(photos[0], token);
            var second = await cache.Load(photos[1], token);
            photos[0].Favorite = true;
            Assert(ReferenceEquals(first, await cache.Load(photos[0], token)), "favorite changes reuse decoded thumbnails");
            await cache.Load(photos[2], token);
            Assert(ReferenceEquals(first, await cache.Load(photos[0], token)), "recent thumbnail survives cache pressure");
            Assert(!ReferenceEquals(second, await cache.Load(photos[1], token)), "least recently used thumbnail is evicted");
            photos[0].Stamp++;
            var updated = await cache.Load(photos[0], token);
            Assert(!ReferenceEquals(first, updated), "new file version invalidates decoded thumbnail");
            bool canceled = false;
            try { await cache.Load(photos[0], new System.Threading.CancellationToken(true)); }
            catch (OperationCanceledException) { canceled = true; }
            Assert(canceled, "cancellation wins even on a thumbnail memory hit");
            photos[0].Missing = true;
            Assert(!ReferenceEquals(updated, await cache.Load(photos[0], token)), "missing originals use durable previews");
            photos[0].Missing = false;
            var small = new ThumbnailCache(root, 1);
            Assert(!ReferenceEquals(await small.Load(photos[0], token), await small.Load(photos[0], token)),
                "oversized thumbnails bypass the memory cache");
        }

        static void CheckThumbnailCache(string output) {
            string root = Directory.CreateDirectory(Path.Combine(output, "thumbnail-cache")).FullName;
            string original = Path.Combine(output, "portrait.png");
            string id = Guid.NewGuid().ToString("N");
            var photo = Photo.Temporary(original);
            photo.Id = id;
            photo.Stamp = 1;
            string legacy = Path.Combine(root, id + "-1.png");
            File.Copy(original, legacy);
            var token = System.Threading.CancellationToken.None;
            photo.Missing = true;
            Assert(Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult()?.PixelHeight == 320,
                "a missing image keeps its legacy cached preview");
            photo.Missing = false;
            var first = Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            string directory = Path.Combine(root, id);
            string old = Directory.GetFiles(directory, "1-*.png").Single();
            Assert(first.PixelHeight == 320 && !File.Exists(legacy), "thumbnail upgrades into its own directory");
            photo.Stamp = 2;
            var next = Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            string current = Directory.GetFiles(directory, "2-*.png").Single();
            Assert(next.PixelHeight == 320 && File.Exists(current) && !File.Exists(old), "updated thumbnails remove older versions");
            photo.Stamp = 1;
            Imaging.LoadThumbnail(photo, root, token).GetAwaiter().GetResult();
            Assert(File.Exists(current), "an older queued decode cannot remove a newer thumbnail");
        }

        // 1x1 PNG with a ComfyUI-style workflow tEXt chunk and valid PNG CRCs.
        const string WorkflowPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAALnRFWHR3b3JrZmxvdwB7Im5vZGVzIjpbXSwibGlua3MiOltdLCJ2ZXJzaW9uIjowLjR950QdDAAAAAxJREFUeJxj+M/AAAADAQEAyf6S7wAAAABJRU5ErkJggg==";

        static byte[] Sha256(string path) {
            using (var stream = File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return sha.ComputeHash(stream);
        }

        static void CheckFavoriteUndo(string output, string fixtures) {
            using (var library = new Library(Path.Combine(output, "favorite-undo"))) {
                string first = library.Track(Path.Combine(fixtures, "样本-1.jpg")).Id;
                string second = library.Track(Path.Combine(fixtures, "样本-2.jpg")).Id;
                string album = library.AddAlbum("作品");
                string removed = library.AddAlbum("临时");
                library.GroupMany(new[] { album, removed }, new[] { first });
                var added = library.Favorite(new[] { first, second }, true);
                Assert(library.UndoFavorite(added) && !library.ById(second).Favorite && library.ById(first).Favorite &&
                    library.List(album).Single().Id == first, "undo of mixed selection leaves pre-existing favorites untouched");
                var unstar = library.Favorite(new[] { first }, false);
                library.DeleteAlbum(removed);
                Assert(library.UndoFavorite(unstar) && library.List(album).Single().Id == first && library.Albums().Count == 1,
                    "undo restores remaining album membership without recreating deleted albums");
                var another = library.Favorite(new[] { second }, true);
                using (var other = new Library(library.Home)) other.Group(album, new[] { second }, true);
                Assert(!library.UndoFavorite(another) && library.List(album).Count == 2,
                    "undo never removes a newer album assignment from another window");
            }
        }

        static void CheckFavoritePreservesWorkflow(string output) {
            string original = Path.Combine(output, "workflow.png");
            File.WriteAllBytes(original, Convert.FromBase64String(WorkflowPng));
            byte[] before = Sha256(original);
            string data = Path.Combine(output, "workflow-library");
            string id;
            using (var library = new Library(data)) {
                var photo = library.SetFavorite(Photo.Temporary(original), true);
                id = photo.Id;
                Assert(photo.Favorite, "external workflow PNG can be favorited");
                Imaging.LoadThumbnail(photo, Path.Combine(data, "thumbs"), System.Threading.CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            using (var library = new Library(data))
                Assert(library.List("favorites").Single().Id == id, "workflow PNG favorite persists after reopening");
            Assert(before.SequenceEqual(Sha256(original)),
                "favoriting and generating a thumbnail preserve the PNG byte for byte, including its workflow");
        }

        static void CheckReleaseSource(string output){
            string folder=Directory.CreateDirectory(Path.Combine(output,"版本发布")).FullName;
            var source=new ReleaseSource(folder);
            string index=Path.Combine(folder,ReleaseSource.IndexName);
            Version next=new Version(ReleaseSource.Current.Major,ReleaseSource.Current.Minor,ReleaseSource.Current.Build+1);
            File.WriteAllText(index,next.ToString());
            try {source.ReadAsync().GetAwaiter().GetResult();throw new InvalidOperationException("Missing package accepted.");}
            catch(FileNotFoundException){}
            File.WriteAllBytes(source.Package(next),new byte[]{1});
            Assert(source.ReadAsync().GetAwaiter().GetResult()>ReleaseSource.Current,"newer release is detected in the configured folder");
            File.WriteAllText(index,ReleaseSource.Current.ToString());
            File.WriteAllBytes(source.Package(ReleaseSource.Current),new byte[]{1});
            Assert(source.ReadAsync().GetAwaiter().GetResult()==ReleaseSource.Current,"current release will not prompt");
            File.WriteAllText(index,"invalid");
            try {source.ReadAsync().GetAwaiter().GetResult();throw new InvalidOperationException("Invalid release accepted.");}
            catch(IOException){}
            var https=new ReleaseSource("https://example.invalid/releases/"+ReleaseSource.IndexName);
            Assert(https.Package(new Version(1, 1, 8)) == "https://example.invalid/releases/FrameShelf-1.1.8-x64.msi",
                "legacy releases keep their MSI path");
            Assert(https.Package(new Version(1, 1, 9)) == "https://example.invalid/releases/FrameShelf-1.1.9-x64-Setup.exe" &&
                   https.Package(new Version(1, 1, 10)) == "https://example.invalid/releases/FrameShelf-1.1.10-x64-Setup.exe",
                "Inno launches stay on the configured release origin");
        }

        static IEnumerable<T> Logical<T>(DependencyObject root) where T : DependencyObject {
            if (root is T match) yield return match;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var descendant in Logical<T>(child)) yield return descendant;
        }

        static async Task CheckSettings(MainWindow owner, Library library, string backupFolder) {
            var shell = (Grid)owner.Content;
            var settings = (Button)shell.FindName("SettingsButton");
            var host = (ContentControl)shell.FindName("SettingsHost");
            var galleryPage = (Grid)shell.FindName("LibraryPage");
            var handle = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            Click(settings);
            await WaitFor(() => host.IsVisible && host.Content is Grid, "Settings replaces the gallery in the main window");
            var layout = (Grid)host.Content;
            Assert(!ApplicationCommands.Open.CanExecute(null, host), "the picture-open shortcut is ignored while Settings is active");
            Assert(layout.Name == "SettingsLayout" && !galleryPage.IsVisible &&
                new System.Windows.Interop.WindowInteropHelper(owner).Handle == handle &&
                !owner.OwnedWindows.OfType<Window>().Any(x => x.IsVisible), "Settings uses the original native window, not a dialog");
            var nav=Logical<ListBox>(layout).Single(x => x.Name == "SettingsNav");
            var body=Logical<ContentControl>(layout).Single(x => x.Name == "SettingsBody");
            Assert(nav.Items.Count==5 && nav.SelectedIndex==0, "settings opens on Appearance with five categories");
            var theme=Logical<ListBox>(body).Single(x => x.Name == "AppearanceTheme");
            var density=Logical<ListBox>(body).Single(x => x.Name == "AppearanceDensity");
            var film=Logical<CheckBox>(body).Single(x => x.Name == "AppearanceFilm");
            theme.SelectedIndex=2;
            Assert(Theme.Dark && library.Pref("appearanceTheme")=="dark","dark theme applies immediately and is saved");
            await Capture(owner, "settings-dark");
            theme.SelectedIndex=1;
            density.SelectedIndex=2;
            ((IToggleProvider)new CheckBoxAutomationPeer(film).GetPattern(PatternInterface.Toggle)).Toggle();
            await WaitFor(() => library.Pref("viewerFilm")=="0", "filmstrip preference applies and is saved");
            Assert(!Theme.Dark && library.Pref("appearanceTheme")=="light" && library.Pref("galleryDensity")=="2",
                "light theme and gallery density persist from Appearance");
            Assert(((ListBox)((Grid)owner.Content).FindName("Film")).Visibility == Visibility.Collapsed,
                "filmstrip preference takes effect immediately");
            Assert(((SolidColorBrush)layout.Background).Color == Colors.White,
                "the settings canvas shares the gallery background");
            await Capture(owner, "settings-light");
            var captions = Logical<CheckBox>(body).Single(x => x.Name == "AppearanceCaptions");
            var automation = (IToggleProvider)new CheckBoxAutomationPeer(captions).GetPattern(PatternInterface.Toggle);
            automation.Toggle();
            Assert(library.Pref("photosOnly") == "1", "settings switch and gallery use the same caption preference");
            automation.Toggle();
            Assert(library.Pref("photosOnly") == "0", "settings can return to normal gallery captions");
            var root = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(backupFolder), new string('长', 85))).FullName;
            library.AddRoot(root);
            nav.SelectedIndex=1;
            var paths = Logical<ListBox>(body).Single(x => x.Name == "ScanDirectories");
            var surface = Logical<Border>(body).Single(x => x.Name == "ScanDirectorySurface");
            var add = Logical<Button>(body).Single(b => b.Name == "AddScanDirectory");
            Assert(add.IsEnabled && paths.Items.Cast<string>().Contains(root), "Library category includes the Add Folder control and shows registered sources");
            paths.SelectedItem = root;
            owner.UpdateLayout();
            var row = (ListBoxItem)paths.ItemContainerGenerator.ContainerFromItem(root);
            var pathText = Descendant<TextBlock>(row);
            Assert(pathText.TextWrapping == TextWrapping.Wrap && Equals(pathText.ToolTip, root), "scan directory paths wrap and expose their full text");
            Assert(Equals(surface.Background, Theme.Brush("Base")) && Equals(row.Foreground, Theme.Brush("Ink")), "source list matches the light settings palette");
            Theme.Apply(true, false);
            Assert(Equals(surface.Background, Theme.Brush("Base")) && Equals(paths.Background, Brushes.Transparent) &&
                Equals(row.Foreground, Theme.Brush("Ink")), "scan directory panel and selected path follow the dark palette without a white surface");
            await Capture(owner, "settings-sources-dark", nav, pathText);
            if (DesktopTextCapture.Enabled && pathText != null) {
                var measured = new FrameworkElement[] { nav, pathText };
                await CaptureVariant(owner, "settings-sources-dark-gray", new FrameworkElement[] { pathText },
                    TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, measured);
                await Capture(owner, "settings-sources-dark-restored", measured);
            }
            Theme.Apply(false, true);
            Assert(((SolidColorBrush)surface.Background).Color == SystemColors.WindowColor &&
                ((SolidColorBrush)row.Foreground).Color == SystemColors.WindowTextColor, "scan directory controls follow Windows high contrast");
            Theme.Apply(false, false);
            nav.SelectedIndex=2;
            var buttons=Logical<Button>(body).Select(b=>b.Content as string).ToList();
            Assert(buttons.Contains("立即备份") && buttons.Contains("从备份恢复…") && buttons.Contains("更改位置…"),"backup category exposes backup and restore controls");
            Assert(Logical<TextBlock>(body).Any(t=>t.Text==Path.Combine(backupFolder,"library.sqlite")),"settings shows configured backup path");
            nav.SelectedIndex=4;
            var text = Logical<TextBlock>(body).Single(t => t.Text.StartsWith("当前版本 "));
            string sha = Environment.GetEnvironmentVariable("GITHUB_SHA");
            Assert(text.Text.Contains(ReleaseSource.Current.ToString()) && text.Text.Contains("Windows x64"),
                "About shows the local executable version and architecture without checking for updates");
            if (sha != null && System.Text.RegularExpressions.Regex.IsMatch(sha, "^[a-fA-F0-9]{40}$"))
                Assert((string)text.ToolTip == sha.ToLowerInvariant() && text.Text.Contains(sha.Substring(0,8).ToLowerInvariant()),
                    "About identifies the exact CI build");
            Assert(Logical<Button>(body).Any(b=>Equals(b.Content,"复制版本信息")), "About offers version copying");
            Click(Logical<Button>(body).Single(b=>Equals(b.Content,"版本与更新…")));
            await WaitFor(() => nav.SelectedIndex==3, "About opens Updates in the same window");
            Assert(Logical<Button>(body).Any(b=>Equals(b.Content,"保存并检查")), "Updates exposes the source and check controls");
            nav.SelectedIndex=0;
            Assert(theme.SelectedIndex==1 && density.SelectedIndex==2 && film.IsChecked==false,"category navigation retains appearance choices");
            theme.SelectedIndex=0;
            double wide = owner.Width;
            try {
                owner.Width = owner.MinWidth;
                owner.UpdateLayout();
                var navBounds = nav.TransformToAncestor(layout).TransformBounds(new Rect(nav.RenderSize));
                var bodyBounds = body.TransformToAncestor(layout).TransformBounds(new Rect(body.RenderSize));
                Assert(navBounds.Right <= bodyBounds.Left && bodyBounds.Right <= layout.ActualWidth && bodyBounds.Width >= 325,
                    "minimum width keeps the settings navigation and controls side by side");
            } finally { owner.Width = wide; owner.UpdateLayout(); }
            var back = Logical<Button>(layout).Single(x => x.Name == "SettingsBack");
            Click(back);
            await WaitFor(() => !host.IsVisible && galleryPage.IsVisible, "Back returns to the same gallery");
            Click((Button)shell.FindName("UpdateNotice"));
            await WaitFor(() => host.IsVisible && Logical<ListBox>((Grid)host.Content).Any(x => x.Name == "SettingsNav" && x.SelectedIndex == 3),
                "the gallery update notice opens the embedded Updates category");
            var updateNav = Logical<ListBox>((Grid)host.Content).Single(x => x.Name == "SettingsNav");
            updateNav.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(updateNav),
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
            await WaitFor(() => !host.IsVisible && galleryPage.IsVisible, "Escape returns from the embedded settings page");
        }

        static async Task CheckSettingsReturn(Grid shell, ListBox gallery) {
            var search = (TextBox)shell.FindName("SearchBox");
            var host = (ContentControl)shell.FindName("SettingsHost");
            search.Text = "样本";
            await WaitFor(() => gallery.Items.Count > 20 && gallery.Items.OfType<Photo>().All(p => p.Name.Contains("样本")),
                "gallery has a multi-row search result");
            Press(gallery, Key.End);
            var selected = gallery.SelectedItem as Photo;
            var tiles = Descendant<Tiles>(gallery);
            await WaitFor(() => selected != null && tiles.FirstIndex > 0, "gallery is scrolled before opening settings");
            await Task.Delay(110);
            int first = tiles.FirstIndex;
            string selectedId = selected.Id;
            Click((Button)shell.FindName("SettingsButton"));
            await WaitFor(() => host.IsVisible, "settings opens over an already scrolled and filtered gallery");
            Click(Logical<Button>((Grid)host.Content).Single(x => x.Name == "SettingsBack"));
            await WaitFor(() => !host.IsVisible, "the gallery becomes visible after leaving settings");
            await WaitFor(() => search.Text == "样本" && (gallery.SelectedItem as Photo)?.Id == selectedId,
                "returning from settings preserves gallery search and selection");
            await WaitFor(() => Descendant<Tiles>(gallery)?.FirstIndex == first,
                "returning from settings preserves scrolled gallery position");
            Click((Button)shell.FindName("ClearSearch"));
        }

        static void CheckBackup(string output,string fixtureRoot){
            string file=Path.Combine(fixtureRoot,"样本-1.jpg");
            string backup=Path.Combine(output,"E盘备份示例","library.sqlite");
            string id, album, second;
            long date;
            using(var lib=new Library(Path.Combine(output,"backup-source"))){
                var photo=lib.Track(file);id=photo.Id;date=photo.Added;
                album=lib.AddAlbum("已备份收藏夹");
                second=lib.AddAlbum("另一个收藏夹");
                lib.GroupMany(new[]{album,second},new[]{id});
                lib.AddRoot(fixtureRoot);
                lib.SetPref("page",album);lib.SetPref("viewer",id);lib.SetPref("anchor:"+album,id);
                long saved=lib.Backup(backup);
                Assert(saved==lib.Revision,"backup revision matches the committed snapshot");
                lib.SetPref("viewer","");
                lib.Backup(backup);
                var before=File.ReadAllBytes(backup);
                lib.SetPref("viewer",id);
                using(var locked=new FileStream(backup,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    try { lib.Backup(backup); throw new InvalidOperationException("Backup should fail while destination is locked."); }
                    catch(IOException) { }
                    Assert(before.SequenceEqual(File.ReadAllBytes(backup)),"failed backup retains previous bytes");
                }
                lib.Backup(backup);
                Assert(!Directory.GetFiles(Path.GetDirectoryName(backup),"*.tmp").Any(),"backup retries leave no temporary files");
            }
            using(var clean=new Library(Path.Combine(output,"backup-reinstalled"))){
                Assert(!clean.HasBackupContent,"fresh library is skipped by automatic backup");
                var originalBackup=File.ReadAllBytes(backup);
                clean.AddAlbum("本地收藏夹");
                try { clean.Backup(backup);throw new InvalidOperationException("Foreign backup should be protected."); }
                catch(IOException) { }
                Assert(originalBackup.SequenceEqual(File.ReadAllBytes(backup)),"fresh installation protects an existing backup");
                string invalid=Path.Combine(output,"invalid.sqlite");File.WriteAllText(invalid,"invalid");
                try { clean.Restore(invalid);throw new InvalidOperationException("Invalid restore should fail."); }
                catch(IOException) { }
                Assert(clean.Albums().Single()[1]=="本地收藏夹","corrupt backup leaves live library intact");
                string previous=clean.Restore(backup);
                Assert(File.Exists(previous),"replacing a library retains a pre-restore snapshot");
                Assert(originalBackup.SequenceEqual(File.ReadAllBytes(backup)),"restoring leaves the source snapshot intact");
                Assert(clean.List(album).Single().Id==id && clean.List(second).Single().Id==id && clean.ById(id).Added==date
                    && clean.ById(id).Favorite && clean.ById(id).FilePath==file,"restore retains original path, date, favorites, and both album links");
                Assert(clean.Roots().Single()==fixtureRoot && clean.Pref("page")==album && clean.Pref("viewer")==id
                    && clean.Pref("anchor:"+album)==id,"restore retains root and browsing location");
                clean.Backup(backup);
                using(var old=new Library(Path.Combine(output,"backup-check-previous"))){
                    old.Restore(previous);
                    Assert(old.Albums().Single()[1]=="本地收藏夹","pre-restore snapshot opens independently");
                }
            }
        }

        static void CheckUpgradeAndRecovery(string output,string fixtureRoot) {
            string home=Directory.CreateDirectory(Path.Combine(output,"legacy")).FullName;
            string oldPath=Path.Combine(home,"legacy.jpg");
            File.Copy(Path.Combine(fixtureRoot,"样本-1.jpg"),oldPath);
            string dbPath=Path.Combine(home,"library.sqlite");
            string id, album;
            long added;
            using(var lib=new Library(home)){
                var pic=lib.Track(oldPath);id=pic.Id;added=pic.Added;
                album=lib.AddAlbum("迁移测试");lib.Group(album,new[]{id},true);
            }
            using(var db=new Database(dbPath)){
                db.Run("PRAGMA foreign_keys=OFF");
                db.Transaction(delegate{
                    db.Run("CREATE TABLE legacy(id TEXT PRIMARY KEY,path TEXT COLLATE NOCASE UNIQUE NOT NULL,favorite INTEGER NOT NULL DEFAULT 0,missing INTEGER NOT NULL DEFAULT 0,stamp INTEGER,size INTEGER,added INTEGER,identity TEXT)");
                    db.Run("INSERT INTO legacy SELECT * FROM photos");db.Run("DROP TABLE photos");
                    db.Run("ALTER TABLE legacy RENAME TO photos");db.Run("PRAGMA user_version=1");
                });
            }
            using(var migrated=new Library(home)){
                var member=migrated.List(album).Single();
                Assert(member.Id==id && member.Favorite && member.Added==added,"v1 schema upgrade preserves album membership and dates");
            }
            string destination=Path.Combine(home,"moved.jpg");
            using(var db=new Database(dbPath))db.Run("INSERT INTO pending VALUES(?,?,?)",id,oldPath,destination);
            File.Move(oldPath,destination);
            using(var busy=new FileStream(destination,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            using(var waiting=new Library(home)){
                Assert(waiting.List(album).Single().Id==id,"busy file does not prevent opening the library");
            }
            using(var reopened=new Library(home)){
                Assert(reopened.ByPath(destination)?.Id==id && reopened.List(album).Single().Added==added,"restart reconciles interrupted physical move");
            }
        }

        static void CheckPathReuse(string output, string fixtureRoot) {
            string directory = Directory.CreateDirectory(Path.Combine(output, "path-reuse")).FullName;
            string path = Path.Combine(directory, "photo.jpg");
            string renamed = Path.Combine(directory, "renamed.jpg");
            string source = Path.Combine(fixtureRoot, "样本-1.jpg");
            File.Copy(source, path);
            using (var lib = new Library(Path.Combine(output, "path-reuse-library"))) {
                var original = lib.Track(path);
                var album = lib.AddAlbum("文件身份");
                lib.Group(album, new[] { original.Id }, true);
                File.Move(path, renamed);
                File.Copy(source, path);

                using (var db = new Database(Path.Combine(lib.Home, "library.sqlite"))) {
                    db.Run("CREATE TRIGGER reject_replacement BEFORE INSERT ON photos BEGIN SELECT RAISE(ABORT,'test write failure'); END");
                    bool failed = false;
                    try { lib.Track(path); }
                    catch (IOException) { failed = true; }
                    Assert(failed && !lib.ById(original.Id).Missing, "failed insert rolls back retiring the original record");
                    db.Run("DROP TRIGGER reject_replacement");
                }

                lib.Scan(System.Threading.CancellationToken.None);
                var recovered = lib.List(album).Single();
                Assert(recovered.Id == original.Id && recovered.FilePath == renamed && recovered.Favorite && recovered.Added == original.Added,
                    "rename is found outside scan roots even when the former path was reused");
                Assert(lib.ByPath(path) == null, "an unrelated replacement outside scan roots is not imported");

                var replacement = lib.Track(path);
                File.Delete(path);
                lib.Scan(System.Threading.CancellationToken.None);
                Assert(lib.ById(replacement.Id).Missing, "the removed replacement remains as a missing record");
                lib.Move(recovered, path);
                Assert(lib.ByPath(path).Id == original.Id && lib.ById(replacement.Id).Missing && lib.List(album).Single().Favorite,
                    "a managed move can reuse a path held only by a missing record");
            }
        }

        static void CheckSameMetadataReplacement(string output, string fixtureRoot) {
            string directory = Directory.CreateDirectory(Path.Combine(output, "same-metadata")).FullName;
            string path = Path.Combine(directory, "image.jpg");
            string renamed = Path.Combine(directory, "moved.jpg");
            string home = Path.Combine(output, "same-metadata-library");
            File.Copy(Path.Combine(fixtureRoot, "样本-1.jpg"), path);
            using (var lib = new Library(home))
            using (var peer = new Library(home)) {
                lib.AddRoot(directory);
                lib.Scan(System.Threading.CancellationToken.None);
                var original = lib.ByPath(path);
                var album = lib.AddAlbum("同名替换");
                lib.Group(album, new[] { original.Id }, true);
                File.Move(path, renamed);
                File.Copy(renamed, path);
                File.SetLastWriteTimeUtc(path, new DateTime(original.Stamp, DateTimeKind.Utc));
                Assert(new FileInfo(path).Length == original.Size && File.GetLastWriteTimeUtc(path).Ticks == original.Stamp,
                    "replacement has exactly the same size and timestamp");
                lib.Scan(System.Threading.CancellationToken.None);
                var replacement = peer.ByPath(path);
                var moved = peer.List(album).Single();
                Assert(replacement != null && replacement.Id != original.Id && !replacement.Favorite &&
                    moved.Id == original.Id && moved.FilePath == renamed && moved.Favorite && moved.Added == original.Added,
                    "identity check reconciles a same-metadata replacement without transferring favorites");
            }
        }

        static async Task CheckSync(MainWindow w, Library lib,string root,string output) {
            var gallery=(ListBox)((Grid)w.Content).FindName("Gallery");
            string source=Path.Combine(root,"样本-1.jpg");
            string path=Path.Combine(root,"新图.png");
            var bytes=File.ReadAllBytes(Path.Combine(root,"sample.png"));
            using(var writer=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                writer.Write(bytes,0,bytes.Length); writer.Flush();
                await Task.Delay(750);
                Assert(lib.ByPath(path)==null,"unfinished output waits for writer");
            }
            await WaitFor(()=>gallery.Items.Cast<Photo>().Any(p=>p.FilePath==path),"watcher imports completed output");
            var pic=lib.ByPath(path);
            var group=lib.AddAlbum("同步测试");
            lib.Group(group,new[]{pic.Id},true);
            string renamed=Path.Combine(root,"新名称.png");
            File.Move(path,renamed);
            File.Copy(source,path);
            await WaitFor(()=>lib.ByPath(renamed)?.Id==pic.Id && lib.ByPath(path)?.Id!=pic.Id && lib.ByPath(path)!=null,"rename and path reuse keep distinct records");
            Assert(lib.List(group).Single().FilePath==renamed && lib.ByPath(renamed).Added==pic.Added,"external rename preserves group and added date");
            var staleMove=Path.Combine(output,"stale.png");
            try{lib.Move(pic,staleMove);}catch(IOException){}
            Assert(File.Exists(path)&&!File.Exists(staleMove),"stale action cannot move a replacement file");
            string outside=Directory.CreateDirectory(Path.Combine(output,"outside")).FullName;
            var unrelated=Path.Combine(outside,"其他.jpg");File.Copy(source,unrelated);
            var target=Path.Combine(outside,"新名称.png");
            File.Copy(source,target);
            try{lib.Move(lib.ById(pic.Id),target);}catch(IOException){}
            Assert(File.Exists(renamed)&&File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(source)),"destination conflict retains both originals");
            target=Path.Combine(outside,"保留.png");
            lib.Move(lib.ById(pic.Id),target);
            await WaitFor(()=>gallery.Items.Cast<Photo>().Any(p=>p.FilePath==target),"managed move refreshes grid");
            Assert(lib.ByPath(unrelated)==null && lib.ByPath(target).Favorite,"outside move only tracks selected photo");
            string next=Path.Combine(outside,"外部改名.png");
            File.Move(target,next);
            await WaitFor(()=>lib.ByPath(next)?.Id==pic.Id,"recognizes renamed tracked file outside roots");
            var elsewhere=Directory.CreateDirectory(Path.Combine(output,"elsewhere")).FullName;
            string unknown=Path.Combine(elsewhere,"不可发现.png");
            File.Move(next,unknown);
            await WaitFor(()=>lib.ById(pic.Id).Missing,"missing original stays indexed");
            Assert(lib.List(group).Single().Id==pic.Id,"missing original retains album");
            var filter = (ComboBox)((Grid)w.Content).FindName("FilterFiles");
            filter.SelectedIndex = (int)FileAvailability.Missing;
            await WaitFor(() => gallery.Items.OfType<Photo>().Any(p => p.Id == pic.Id), "missing filter finds the missing original");
            Assert(gallery.Items.Cast<Photo>().All(p => p.Missing), "missing filter excludes available originals");
            filter.SelectedIndex = (int)FileAvailability.All;
            lib.Relink(lib.ById(pic.Id),unknown);
            Assert(lib.ByPath(unknown).Id==pic.Id && !lib.ById(pic.Id).Missing,"manual relocation preserves original record");
            lib.Recycle(lib.ById(pic.Id));
            Assert(!File.Exists(unknown)&&lib.ById(pic.Id)==null,"Windows recycle succeeds before removing index record");
            lib.DeleteAlbum(group);
            lib.Recycle(lib.ByPath(path));
            await WaitFor(()=>!gallery.Items.Cast<Photo>().Any(p=>p.FilePath==path||p.Id==pic.Id),"grid reflects completed operations");
            await CheckBatchProgress(w, lib, root, output);
        }

        static async Task CheckBatchProgress(MainWindow window, Library library, string root, string output) {
            var shell = (Grid)window.Content;
            var overlay = (Grid)shell.FindName("BatchOverlay");
            var gallery = (ListBox)shell.FindName("Gallery");
            var stop = (Button)shell.FindName("StopBatch");
            var bar = (ProgressBar)shell.FindName("BatchProgress");
            var target = Directory.CreateDirectory(Path.Combine(output, "batch-target")).FullName;
            var items = new[] { "样本-1.jpg", "样本-2.jpg" }.Select(name => library.ByPath(Path.Combine(root, name))).ToList();
            var hashes = items.Select(p => Sha256(p.FilePath)).ToList();
            var canceled = window.RunBatch(items, target);
            Assert(overlay.IsVisible && !gallery.IsHitTestVisible && stop.IsEnabled && bar.Maximum == 2,
                "batch overlay blocks underlying input and shows the correct number of files");
            Press(stop, Key.Escape);
            await canceled;
            Assert(!overlay.IsVisible && gallery.IsHitTestVisible && !Directory.EnumerateFiles(target).Any() &&
                items.All(p => File.Exists(p.FilePath)), "Escape before the first move leaves files untouched and restores the gallery");
            RoutedPropertyChangedEventHandler<double> stopAfterOne = (s,e) => {
                if (e.NewValue != 1) return;
                window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => {
                    SavePreview(shell, "batch-progress");
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
            };
            bar.ValueChanged += stopAfterOne;
            try { await window.RunBatch(items, target); }
            finally { bar.ValueChanged -= stopAfterOne; }
            var firstMove = library.ById(items[0].Id);
            Assert(bar.Value == 1 && Path.GetDirectoryName(firstMove.FilePath) == target &&
                library.ById(items[1].Id).FilePath == items[1].FilePath && File.Exists(items[1].FilePath),
                "stopping after one file keeps the completed move and leaves the next file alone");
            await window.RunBatch(new List<Photo> { firstMove }, root);
            await window.RunBatch(items, target);
            var moved = items.Select(p => library.ById(p.Id)).ToList();
            Assert(bar.Value == 2 && moved.All(p => Path.GetDirectoryName(p.FilePath) == target) &&
                moved.Select((p,i) => Sha256(p.FilePath).SequenceEqual(hashes[i])).All(match => match),
                "batch progress reaches completion on a fresh request and moves both files unchanged");
            await window.RunBatch(moved, root);
            Assert(items.All(p => library.ById(p.Id).FilePath == p.FilePath) && gallery.IsHitTestVisible,
                "moving temporary samples back restores their paths and clears batch state");
            ((TextBlock)shell.FindName("Status")).Text = "";
        }

        static async Task CheckWindow(MainWindow w, Library library, string albumPhoto) {
            var shell = (Grid)w.Content;
            var gallery = (ListBox)shell.FindName("Gallery");
            var title = (TextBlock)shell.FindName("TitleText");
            await WaitFor(() => Descendant<Tiles>(gallery) != null && gallery.Items.Count > 50, "virtualized gallery loads");
            var panel = Descendant<Tiles>(gallery);
            Assert(VisualTreeHelper.GetChildrenCount(panel) < gallery.Items.Count, "gallery realizes only visible tiles");
            await WaitFor(() => Descendant<Thumb>(gallery)?.Source != null, "thumbnail loads");
            await CheckAppearance(w, gallery);
            await CheckGalleryKeys(w, gallery);
            await CheckWorkspace(w, shell, gallery, library);
            await CheckCommands(w, shell, gallery);
            await CheckContextMenu(shell, gallery);
            await CheckSelection(shell, gallery, library);
            await CheckTextEditorMenu((TextBox)shell.FindName("SearchBox"));
            int unfiltered = gallery.Items.Count;
            await CheckSettingsReturn(shell, gallery);
            await WaitFor(() => gallery.Items.Count == unfiltered, "gallery clears the return-test filter");
            int total = gallery.Items.Count;
            var search = (TextBox)shell.FindName("SearchBox");
            var state = (ComboBox)shell.FindName("FilterFiles");
            state.SelectedIndex = (int)FileAvailability.Duplicates;
            state.SelectedIndex = (int)FileAvailability.All;
            await Task.Delay(250);
            Assert(gallery.Items.Count == total, "cancelled duplicate results cannot overwrite a later filter");
            int samples = gallery.Items.Cast<Photo>().Count(p => p.Name.StartsWith("样本-") && p.Name.EndsWith(".jpg"));
            search.Text = "name:样本 ext:jpg";
            await WaitFor(() => samples > 0 && gallery.Items.Count == samples && gallery.Items.Cast<Photo>().All(p => p.Name.StartsWith("样本-")),
                "scoped filename search excludes codec fixtures");
            await Capture(w, "gallery-search", search);
            state.SelectedIndex = (int)FileAvailability.Duplicates;
            await WaitFor(() => gallery.Items.Count > 0 && gallery.Items.Cast<Photo>().All(p => p.DuplicateGroup > 0),
                "duplicate filter groups matching originals");
            Assert(gallery.Items.Cast<Photo>().All(p => p.Name.Contains("样本")) &&
                gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup).All(g => g.Count() == 9),
                "duplicate groups respect the current search and keep all nine copies");
            await Capture(w, "duplicate-groups");
            await CheckDuplicateReview(w, shell, gallery, library);
            var firstGroup = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup)
                .Single(group => group.Any(p => p.Name == "样本-1.jpg"))
                .OrderBy(p => p.Name, FileNameOrder.Logical).Select(p => p.Id).ToArray();
            var order = (ComboBox)shell.FindName("SortPhotos");
            order.SelectedIndex = (int)GallerySort.Name;
            await WaitFor(() => gallery.Items.Cast<Photo>().Take(firstGroup.Length).Select(p => p.Id).SequenceEqual(firstGroup),
                "name sorting keeps duplicate groups together in logical order");
            gallery.SelectedIndex = 0;
            Press(gallery, Key.Enter);
            var duplicateImage = (Image)shell.FindName("FullImage");
            await WaitFor(() => duplicateImage.Source != null, "duplicate opens in viewer");
            Press(gallery, Key.End);
            var lastCopy = (Photo)gallery.Items[gallery.Items.Count - 1];
            await WaitFor(() => duplicateImage.Source != null && ((TextBlock)shell.FindName("ImageName")).Text == lastCopy.Name,
                "duplicate viewer follows grouped order");
            string temporaryAlbum = library.AddAlbum("触发图库更新");
            library.DeleteAlbum(temporaryAlbum);
            Press(gallery, Key.Escape);
            await WaitFor(() => (gallery.SelectedItem as Photo)?.Id == lastCopy.Id &&
                gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) != null,
                "after a duplicate rescan the last viewed copy is selected and visible");
            order.SelectedIndex = (int)GallerySort.Newest;
            search.Text = "name:sample ext:png";
            await WaitFor(() => ((TextBlock)shell.FindName("EmptyTitle")).Text == "未找到重复图片",
                "unique file shows a dedicated empty result");
            Click((Button)shell.FindName("ResetFilters"));
            await WaitFor(() => gallery.Items.Count == total && gallery.Items.Cast<Photo>().All(p => p.DuplicateGroup == 0),
                "clearing duplicates restores the full gallery and its original labels");
            search.Text = "folder:pictures ext:png name:sample";
            await WaitFor(() => gallery.Items.Count == 1 && ((Photo)gallery.Items[0]).Name == "sample.png", "scoped search updates the gallery");
            search.Text = "name:sample ext:jpg";
            await WaitFor(() => gallery.Items.Count == 0, "nonmatching extension clears results");
            search.Text = "pictures SAMPLE.PNG";
            await WaitFor(() => gallery.Items.Count == 1 && ((Photo)gallery.Items[0]).Name == "sample.png", "gallery search matches folder and file name");
            gallery.SelectedIndex = 0;
            var full = (Image)shell.FindName("FullImage");
            Press(gallery, Key.Enter);

            await WaitFor(() => full.Source != null, "search result opens in the viewer");
            Assert(((ListBox)shell.FindName("Film")).Items.Count == 1, "viewer follows the filtered gallery sequence");
            Press(gallery, Key.Escape);
            // Re-opening an unchanged result should not rebuild the gallery.
            var filteredSource = gallery.ItemsSource;
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "reopen the selected search result");
            Press(gallery, Key.Escape);
            Assert(ReferenceEquals(filteredSource, gallery.ItemsSource), "returning from an unchanged viewer reuses the filtered grid");
            Click((Button)shell.FindName("ClearSearch"));
            await WaitFor(() => gallery.Items.Count == total, "clearing search restores the view");
            var density = (ListBox)shell.FindName("Density");
            density.SelectedIndex = 0;
            Assert(Tiles.GetTileWidth(gallery) == 140 && library.Pref("galleryDensity") == "0", "compact thumbnail density applies and persists");
            density.SelectedIndex = 2;
            Assert(Tiles.GetTileWidth(gallery) == 265 && library.Pref("galleryDensity") == "2", "spacious thumbnail density applies and persists");
            density.SelectedIndex = 1;
            var sort = (ComboBox)shell.FindName("SortPhotos");
            sort.IsDropDownOpen = true;
            var popup = (System.Windows.Controls.Primitives.Popup)sort.Template.FindName("PART_Popup", sort);
            await WaitFor(() => popup.IsOpen && popup.Child.IsVisible, "sorting dropdown opens with the themed template");
            sort.IsDropDownOpen = false;
            sort.SelectedIndex = (int)GallerySort.Largest;
            var sizes = gallery.Items.Cast<Photo>().Select(p => p.Size).ToArray();
            Assert(sizes.SequenceEqual(sizes.OrderByDescending(size => size)) && library.Pref("gallerySort") == "Largest", "gallery applies and saves the chosen sort");
            sort.SelectedIndex = (int)GallerySort.Newest;
            gallery.SelectedIndex = gallery.Items.IndexOf(gallery.Items.Cast<Photo>().First(p => !p.Favorite && p.Name.StartsWith("样本-")));
            var photo = (Photo)gallery.SelectedItem;
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "large image loads");
            Assert(((TextBlock)shell.FindName("ImageName")).Text == photo.Name, "the selected photo opens");
            await Capture(w, "viewer");
            var information = (Border)shell.FindName("InfoPanel");
            var infoPath = (TextBlock)shell.FindName("InfoPath");
            var canvas = (Grid)shell.FindName("CanvasArea");
            double canvasWidth = canvas.ActualWidth;
            Press(canvas, Key.I);
            await WaitFor(() => information.IsVisible && canvas.ActualWidth < canvasWidth && infoPath.Text == photo.FilePath &&
                ((TextBlock)shell.FindName("InfoDimensions")).Text.Contains("像素"), "information panel shows original dimensions and path");
            await Capture(w, "viewer-information");
            Press(canvas, Key.Right);
            await WaitFor(() => infoPath.Text != photo.FilePath && full.Source != null, "information follows navigation");
            Press(canvas, Key.Left);
            await WaitFor(() => infoPath.Text == photo.FilePath && full.Source != null, "returning restores the previous file information");
            await CheckFullscreen(w, shell);
            Assert(information.IsVisible, "exiting fullscreen restores the information panel");
            Click((Button)shell.FindName("InfoClose"));
            await WaitFor(() => !information.IsVisible && canvas.ActualWidth == canvasWidth, "closing information gives space back to the picture");
            var zoomScale = ((TransformGroup)full.RenderTransform).Children.OfType<ScaleTransform>().Single();
            Click((Button)shell.FindName("ZoomIn"));
            await WaitFor(() => Math.Abs(zoomScale.ScaleX - 1.18) < .001, "zoom-in control matches wheel zoom");
            Click((Button)shell.FindName("ZoomOut"));
            await WaitFor(() => Math.Abs(zoomScale.ScaleX - 1) < .001, "zoom-out control returns to fit");
            await CheckActualDrag(w, () => (Grid)shell.FindName("CanvasArea"),
                area => new Point(area.ActualWidth / 2, area.ActualHeight / 2),
                new[] { photo.FilePath }, "native fitted-image drag");
            var heart = (Button)shell.FindName("Heart");
            Click(heart);
            await WaitFor(() => library.ByPath(photo.FilePath)?.Favorite == true && heart.IsEnabled, "favorite updates");
            Assert(((TextBlock)shell.FindName("ImageName")).Text == photo.Name, "favorite stays on current photo");
            var stage = (Grid)shell.FindName("CanvasArea");
            var fit = (Button)shell.FindName("Fit");
            var zoom = ((TransformGroup)full.RenderTransform).Children.OfType<ScaleTransform>().Single();
            Wheel(stage, 120);
            Assert(Math.Abs(zoom.ScaleX - 1.18) < 0.001, "wheel over the image zooms");
            Press(stage, Key.Subtract);
            Assert(Math.Abs(zoom.ScaleX - 1) < 0.001, "keyboard minus undoes wheel zoom");
            Press(stage, Key.Add);
            Assert(Math.Abs(zoom.ScaleX - 1.18) < 0.001, "keyboard plus zooms without a mouse");
            var decoded = full.Source;
            using (var other = new Library(library.Home)) {
                other.SetFavorite(other.ById(photo.Id), false);
                await WaitFor(() => (string)heart.ToolTip == "收藏 (F)", "an open viewer reflects unfavoriting from another library connection");
                Assert(ReferenceEquals(decoded, full.Source) && Math.Abs(zoom.ScaleX - 1.18) < 0.001,
                    "synchronizing a favorite never reloads the picture or resets zoom");
                other.SetFavorite(other.ById(photo.Id), true);
                await WaitFor(() => (string)heart.ToolTip == "取消收藏 (F)", "an open viewer reflects favoriting from another library connection");
            }
            Press(gallery, Key.Right);
            await WaitFor(() => full.Source != null && ((TextBlock)shell.FindName("ImageName")).Text != photo.Name, "arrow key advances");
            Assert((string)fit.Content == "适应窗口", "next photo begins at fit");
            var film = (ListBox)shell.FindName("Film");
            var filmScroll = Descendant<ScrollViewer>(film);
            int current = film.SelectedIndex;
            var beforeScroll = filmScroll.HorizontalOffset;
            Wheel(film, -120);
            await WaitFor(() => filmScroll.HorizontalOffset > beforeScroll, "wheel over the filmstrip scrolls horizontally");
            Assert(film.SelectedIndex == current && (string)fit.Content == "适应窗口", "filmstrip wheel keeps the photo and zoom");
            film.SelectedIndex = current + 1;
            await WaitFor(() => full.Source != null && ((TextBlock)shell.FindName("ImageName")).Text == ((Photo)film.SelectedItem).Name, "selecting a filmstrip thumbnail switches photos");
            string shown = ((Photo)film.SelectedItem).Id;
            Press(gallery, Key.Escape);
            Assert(((Grid)shell.FindName("ViewerPage")).Visibility == Visibility.Collapsed && ((Photo)gallery.SelectedItem)?.Id == shown,
                "Escape returns to the grid and selects the photo just viewed");
            Click((Button)shell.FindName("FavoritesButton"));
            await WaitFor(() => gallery.Items.Count == 2 && title.Text == "我的收藏", "favorites filters the grid");
            gallery.SelectedItem = gallery.Items.Cast<Photo>().Single(p => p.Id == albumPhoto);
            Press(gallery, Key.Enter);
            await WaitFor(() => full.Source != null, "image opens from favorites");
        }

        static async Task CheckLargeViewerImage(MainWindow window, string output) {
            const int width = 6000, height = 1200;
            string folder = Directory.CreateDirectory(Path.Combine(output, "large-viewer")).FullName;
            string path = Path.Combine(folder, "panorama.png");
            var fixture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(fixture));
            using (var file = File.Create(path)) encoder.Save(file);
            byte[] original = Sha256(path);
            var shell = (Grid)window.Content;
            var image = (Image)shell.FindName("FullImage");
            var stage = (Grid)shell.FindName("CanvasArea");
            var full = (Grid)shell.FindName("ViewerPage");
            var label = (TextBlock)shell.FindName("ImageIndex");
            var fit = (Button)shell.FindName("Fit");
            var actual = (Button)shell.FindName("ActualPixels");
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { path })), "large image is accepted by the viewer");
            await WaitFor(() => image.Source is BitmapSource, "large image first renders a fit-size bitmap");
            Assert(((BitmapSource)image.Source).PixelWidth < width && label.Text.Contains("6000 × 1200"), "first paint limits decoded size but reports original dimensions");
            Wheel(stage, 120);
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == width, "zoom switches to the original pixels");
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { path })), "reopen panorama to test a transient lock");
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth < width, "reopened panorama uses a preview");
            var preview = image.Source;
            using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None)) {
                Wheel(stage, 120);
                await WaitFor(() => label.Text.Contains("重试"), "a locked original offers a 1:1 retry");
                Assert(ReferenceEquals(image.Source, preview), "failed original decode keeps the visible preview");
            }
            Click(actual);
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == width && !label.Text.Contains("重试"),
                "1:1 retries after the lock is released without reopening the file");
            Click(actual);
            await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - width) < 4 &&
                ((string)fit.Content).StartsWith("100%"), "1:1 renders the decoded panorama at its original device pixel scale");
            double originalWindowWidth = window.Width;
            try {
                window.Width = originalWindowWidth - 90;
                window.UpdateLayout();
                await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - width) < 4, "resizing keeps the panorama at 1:1");
            } finally { window.Width = originalWindowWidth; window.UpdateLayout(); }
            Click(fit);
            await WaitFor(() => (string)fit.Content == "适应窗口" && DrawnDeviceWidth(image, stage) < width,
                "fit restores the full panorama after 1:1");
            Assert(original.SequenceEqual(Sha256(path)), "preview and original decode leave the file unchanged");
            Press(stage, Key.Escape);
            await WaitFor(() => !full.IsVisible, "large image returns to the gallery");

            string smallPath = Path.Combine(folder, "small.png");
            var smallEncoder = new PngBitmapEncoder();
            smallEncoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 16, 96, 96, PixelFormats.Gray8, null, new byte[512], 32)));
            using (var file = File.Create(smallPath)) smallEncoder.Save(file);
            Assert(window.OpenDroppedImage(new DataObject(DataFormats.FileDrop, new[] { smallPath })), "small image opens");
            await WaitFor(() => (image.Source as BitmapSource)?.PixelWidth == 32 && actual.IsEnabled, "small image is ready");
            Click(actual);
            await WaitFor(() => Math.Abs(DrawnDeviceWidth(image, stage) - 32) < 1, "1:1 shrinks an upscaled small image back to 32 pixels");
            Press(stage, Key.Escape);
            await WaitFor(() => !full.IsVisible, "small image returns to the gallery");
        }

        static async Task CheckDuplicateReview(MainWindow window, Grid shell, ListBox gallery, Library library) {
            var select = (Button)shell.FindName("SelectCopies");
            var bar = (Border)shell.FindName("DuplicateBar");
            var policy = (TextBlock)shell.FindName("CopiesPolicy");
            var summary = (TextBlock)shell.FindName("CopiesSummary");
            var sort = (ComboBox)shell.FindName("SortPhotos");
            var groups = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup).ToList();
            int expected = groups.Sum(g => g.Count() - Math.Max(1, g.Count(p => p.Favorite)));
            Assert(bar.IsVisible && select.IsEnabled && summary.Text.Contains(expected.ToString()),
                "review bar offers only nonessential copies in the active search");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected && window.SelectionActive,
                "suggestions enter selection mode without opening or deleting files");
            var selected = new HashSet<string>(gallery.SelectedItems.Cast<Photo>().Select(p => p.Id));
            Assert(groups.All(g => g.Any(p => !selected.Contains(p.Id))) &&
                gallery.SelectedItems.Cast<Photo>().All(p => !p.Favorite && File.Exists(p.FilePath)),
                "every group retains a copy and no favorite is auto-selected");
            await Capture(window, "duplicate-selection");
            var width = window.Width;
            try {
                window.Width = window.MinWidth;
                window.UpdateLayout();
                var bounds = select.TransformToAncestor(bar).TransformBounds(new Rect(select.RenderSize));
                Assert(bounds.Right <= bar.ActualWidth && bounds.Width > 60 && policy.ActualWidth > 160,
                    "compact duplicate review keeps its action and retention rule visible");
                await Capture(window, "duplicate-selection-compact");
            } finally { window.Width = width; window.UpdateLayout(); }
            foreach (var photo in groups.First().Where(p => !selected.Contains(p.Id))) gallery.SelectedItems.Add(photo);
            Assert(policy.Text.Contains("全部选中"), "the review warns immediately about a fully selected group");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == 0, "review clears the checked copies in one step");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected, "suggestions can be applied again");
            sort.SelectedIndex = (int)GallerySort.Oldest;
            Assert(bar.IsVisible && selected.SetEquals(gallery.SelectedItems.Cast<Photo>().Select(p => p.Id)),
                "sorting duplicate results keeps the selection without a new async scan");
            Press(gallery, Key.Escape);
            Assert(!window.SelectionActive && gallery.SelectedItems.Count == 0, "Escape leaves duplicate selection");
            var previous = gallery.ItemsSource;
            Click((Button)shell.FindName("RefreshDuplicates"));
            await WaitFor(() => bar.IsVisible && gallery.ItemsSource != previous && gallery.Items.Count == groups.Sum(g => g.Count()),
                "explicit duplicate retry recomputes the result");
            Click(select);
            await WaitFor(() => gallery.SelectedItems.Count == expected, "auto-selection also works after a fresh comparison");
            var changedFavorite = (Photo)gallery.SelectedItems[0];
            using (var otherWindow = new Library(library.Home)) {
                otherWindow.Favorite(new[] { changedFavorite.Id }, true);
                Click((Button)shell.FindName("RefreshDuplicates"));
                await WaitFor(() => bar.IsVisible && gallery.Items.Cast<Photo>().Any(p => p.Id == changedFavorite.Id && p.Favorite),
                    "review refresh reflects a favorite from a different connection");
                Assert(gallery.SelectedItems.Count == 0 && File.Exists(changedFavorite.FilePath),
                    "new favorite invalidates previously checked duplicate copies");
                var freshGroups = gallery.Items.Cast<Photo>().GroupBy(p => p.DuplicateGroup);
                int freshCount = freshGroups.Sum(g => g.Count() - Math.Max(1, g.Count(p => p.Favorite)));
                Assert(select.IsEnabled == (freshCount > 0), "suggestions button reflects remaining nonessential copies");
                if (freshCount > 0) {
                    Click(select);
                    await WaitFor(() => gallery.SelectedItems.Count == freshCount, "fresh suggestions apply after UI Automation dispatches the button");
                }
                Assert(gallery.SelectedItems.Count == freshCount && gallery.SelectedItems.Cast<Photo>().All(p => !p.Favorite),
                    "fresh suggestions never check a new favorite, even when none remain");
                otherWindow.Favorite(new[] { changedFavorite.Id }, false);
            }
            var filter = (ComboBox)shell.FindName("FilterFiles");
            filter.SelectedIndex = (int)FileAvailability.All;
            Assert(!bar.IsVisible && !window.SelectionActive && gallery.SelectedItems.Count == 0,
                "leaving duplicates clears the bulk selection along with its warnings");
            filter.SelectedIndex = (int)FileAvailability.Duplicates;
            await WaitFor(() => bar.IsVisible && gallery.Items.Count == groups.Sum(g => g.Count()), "re-entering duplicates uses the same query");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct ScreenPoint {
            public int X, Y;
            public ScreenPoint(Point point) { X = (int)Math.Round(point.X); Y = (int)Math.Round(point.Y); }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(ScreenPoint point);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr window, uint flags);
        static bool InWindow(Window window, ScreenPoint point) {
            return GetAncestor(WindowFromPoint(point), 2) == new System.Windows.Interop.WindowInteropHelper(window).Handle;
        }
        static void MovePointer(ScreenPoint point) {
            Assert(SetCursorPos(point.X, point.Y), "interactive Windows desktop permits pointer movement");
        }
        static async Task CheckActualDrag(Window owner, Func<FrameworkElement> source, Func<FrameworkElement, Point> anchor,
            string[] paths, string label, Func<bool> retained = null) {
            if (Environment.GetEnvironmentVariable("FRAMESHELF_TEST_NATIVE_DRAG") != "1") return;
            var area = SystemParameters.WorkArea;
            var previous = new Rect(owner.Left, owner.Top, owner.Width, owner.Height);
            Assert(area.Width >= owner.MinWidth + 170 && area.Height >= owner.MinHeight, "interactive desktop fits two windows");
            var target = new Border { AllowDrop = true, Background = Brushes.White };
            var second = new Window { Left = area.Right - 154, Top = area.Top + 150, Width = 150, Height = 220,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, WindowStyle = WindowStyle.ToolWindow,
                WindowStartupLocation = WindowStartupLocation.Manual, Content = target };
            var hashes = paths.Select(Sha256).ToArray();
            string copies = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "frameshelf-drag-check-" + Guid.NewGuid().ToString("N"))).FullName;
            string[] received = null;
            DragDropEffects effects = DragDropEffects.None;
            target.DragOver += (s, e) => {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop, false) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            target.Drop += (s, e) => {
                received = e.Data.GetData(DataFormats.FileDrop, false) as string[];
                effects = e.AllowedEffects;
                e.Effects = DragDropEffects.None;
                if (received != null && new HashSet<string>(received).SetEquals(paths) && received.Length == paths.Length) {
                    foreach (var path in received) File.Copy(path, Path.Combine(copies, Path.GetFileName(path)));
                    e.Effects = DragDropEffects.Copy;
                }
                e.Handled = true;
            };
            try {
                owner.Left = area.Left; owner.Top = area.Top;
                owner.Width = Math.Min(owner.Width, area.Width - 170);
                owner.Height = Math.Min(owner.Height, area.Height);
                second.Show();
                await Task.Delay(350);
                owner.UpdateLayout();
                var control = source();
                Assert(control != null && control.IsVisible, label + " source is visible");
                var origin = anchor(control);
                var start = new ScreenPoint(control.PointToScreen(origin));
                var threshold = new ScreenPoint(control.PointToScreen(new Point(origin.X + 24, origin.Y + 18)));
                var finish = new ScreenPoint(target.PointToScreen(new Point(65, 75)));
                Assert(InWindow(owner, start) && InWindow(owner, threshold) && InWindow(second, finish),
                    "source and destination pointer positions resolve to separate visible native windows");
                await Task.Run(async () => {
                    MovePointer(start);
                    await Task.Delay(140);
                    mouse_event(2, 0, 0, 0, IntPtr.Zero);
                    try {
                        await Task.Delay(240);
                        MovePointer(threshold);
                        await Task.Delay(800);
                        MovePointer(finish);
                        await Task.Delay(450);
                    } finally { mouse_event(4, 0, 0, 0, IntPtr.Zero); }
                });
                await WaitFor(() => received != null, label + " reaches the other window");
                Assert(received.Length == paths.Length && new HashSet<string>(received).SetEquals(paths) &&
                    (effects & DragDropEffects.Copy) != 0 && (effects & DragDropEffects.Move) == 0,
                    label + " delivers the expected files with Copy and no Move");
                if (retained != null) Assert(retained(), "native drag retains both selections");
                Assert(paths.Select((path, i) => File.Exists(path) && Sha256(path).SequenceEqual(hashes[i]) &&
                    Sha256(Path.Combine(copies, Path.GetFileName(path))).SequenceEqual(hashes[i])).All(ok => ok),
                    label + " leaves matching copies and unchanged originals");
            } finally {
                second.Close();
                owner.Left = previous.Left; owner.Top = previous.Top;
                owner.Width = previous.Width; owner.Height = previous.Height;
                Directory.Delete(copies, true);
            }
        }

        static async Task CheckSelection(Grid shell, ListBox gallery, Library library) {
            var toggle = (Button)shell.FindName("SelectionToggle");
            var favorite = (Button)shell.FindName("BatchFavorite");
            var move = (Button)shell.FindName("BatchMove");
            var delete = (Button)shell.FindName("BatchDelete");
            var viewer = (Grid)shell.FindName("ViewerPage");
            gallery.UnselectAll();
            Click(toggle);
            await WaitFor(() => gallery.SelectionMode == SelectionMode.Multiple && favorite.IsVisible && move.IsVisible && delete.IsVisible,
                "Select switches to a visible batch toolbar");
            Assert(!favorite.IsEnabled && !move.IsEnabled && !delete.IsEnabled, "batch actions require a selection");
            var photos = gallery.Items.OfType<Photo>().Where(p => !p.Missing && !p.Favorite && File.Exists(p.FilePath)).Take(2).ToArray();
            foreach (var photo in photos) gallery.SelectedItems.Add(photo);
            Assert(gallery.SelectedItems.Count == 2 && favorite.IsEnabled && move.IsEnabled && delete.IsEnabled,
                "two independent tiles enable batch favorite, move and delete");
            await CheckActualDrag(Window.GetWindow(gallery), () => {
                gallery.ScrollIntoView(photos[0]);
                gallery.UpdateLayout();
                return gallery.ItemContainerGenerator.ContainerFromItem(photos[0]) as FrameworkElement;
            }, _ => new Point(42, 40), photos.Select(p => p.FilePath).ToArray(), "native multi-tile drag",
                () => gallery.SelectedItems.Count == photos.Length &&
                    new HashSet<string>(gallery.SelectedItems.OfType<Photo>().Select(p => p.Id)).SetEquals(photos.Select(p => p.Id)));
            await Capture(Window.GetWindow(gallery), "gallery-selection");
            var owner = Window.GetWindow(gallery);
            var width = owner.Width;
            try {
                owner.Width = owner.MinWidth;
                owner.UpdateLayout();
                foreach (var button in new[] { favorite, move, delete, toggle }) {
                    var bounds = button.TransformToAncestor(shell).TransformBounds(new Rect(button.RenderSize));
                    Assert(bounds.Left >= 0 && bounds.Right <= shell.ActualWidth + 1 && bounds.Width >= 44,
                        button.Name + " remains usable in a narrow window");
                }
                await Capture(owner, "gallery-selection-compact");
            } finally { owner.Width = width; owner.UpdateLayout(); }
            Press(gallery, Key.Enter);
            Assert(!viewer.IsVisible, "Enter does not open a photo while selecting");
            foreach (var photo in photos.Where(p => !gallery.SelectedItems.Contains(p))) gallery.SelectedItems.Add(photo);
            var hashes = photos.Select(p => File.ReadAllBytes(p.FilePath)).ToArray();
            var missing = new Photo { FilePath = photos[0].FilePath, Missing = true };
            var export = MainWindow.CreateFileExportData(new[] { photos[0], photos[1], photos[0], missing });
            Assert(export != null && export.GetDataPresent(DataFormats.FileDrop, false) &&
                ((string[])export.GetData(DataFormats.FileDrop, false)).SequenceEqual(photos.Select(p => p.FilePath)) &&
                MainWindow.FileExportEffect == DragDropEffects.Copy &&
                MainWindow.CreateFileExportData(new[] { missing }) == null, "drag-out emits original Windows file paths once, using Copy only and omitting missing images");
            Click(favorite);
            await WaitFor(() => photos.All(p => library.ByPath(p.FilePath)?.Favorite == true), "Batch Favorite applies to both pictures");
            Assert(photos.Select((p, i) => File.ReadAllBytes(p.FilePath).SequenceEqual(hashes[i])).All(same => same),
                "batch favorite and drag-out data preparation leave original bytes untouched");
            if (gallery.SelectionMode == SelectionMode.Multiple) Press(gallery, Key.Escape);
            Assert(gallery.SelectionMode == SelectionMode.Single && !favorite.IsVisible && !move.IsVisible && !delete.IsVisible,
                "leaving selection mode restores single-item browsing");
            Click((Button)shell.FindName("UndoFavorite"));
            await WaitFor(() => photos.All(p => !library.ById(p.Id).Favorite) && !((Border)shell.FindName("FavoriteNotice")).IsVisible,
                "the batch action can be undone even after leaving selection mode");
        }

        static async Task CheckContextMenu(Grid shell, ListBox gallery) {
            if (gallery.SelectedItem == null) gallery.SelectedIndex = 0;
            ContextMenu menu = null;
            try {
                Theme.Apply(false, false);
                Press(gallery, Key.Apps);
                await WaitFor(() => {
                    menu = PresentationSource.CurrentSources.OfType<PresentationSource>()
                        .Where(source => source.RootVisual != null)
                        .Select(source => source.RootVisual as ContextMenu ?? Descendant<ContextMenu>(source.RootVisual))
                        .FirstOrDefault(candidate => candidate != null && candidate.IsOpen && (candidate.PlacementTarget == gallery || candidate.PlacementTarget is ListBoxItem));
                    return menu != null;
                }, "the real gallery action menu opens");
                menu.ApplyTemplate();
                var surface = menu.Template.FindName("MenuSurface", menu) as Border;
                Assert(surface != null && surface.CornerRadius.TopLeft >= 8 && Equals(surface.Background, Theme.Brush("MenuGlass")),
                    "gallery menu uses the rounded themed surface");
                await CaptureSurface(menu, "menu-light");
                var light = ((SolidColorBrush)surface.Background).Color;
                Theme.Apply(true, false);
                await WaitFor(() => Equals(surface.Background, Theme.Brush("MenuGlass")) &&
                    ((SolidColorBrush)surface.Background).Color != light &&
                    menu.Items.OfType<MenuItem>().Any(x => Equals(x.Foreground, Theme.Brush("MenuInk"))), "already-open menu follows dark colors and readable text");
                await CaptureSurface(menu, "menu-dark");
                var move = menu.Items.OfType<MenuItem>().First(x => x.HasItems);
                move.ApplyTemplate();
                move.IsSubmenuOpen = true;
                var popup = move.Template.FindName("PART_Popup", move) as System.Windows.Controls.Primitives.Popup;
                await WaitFor(() => popup?.IsOpen == true && popup.Child.IsVisible, "nested gallery action opens as a separate popup");
                var flyout = Logical<Border>(popup.Child).FirstOrDefault(b => b.Name == "SubmenuSurface") ??
                    (popup.Child as Border);
                Assert(flyout != null && flyout.CornerRadius.TopLeft >= 8 && Equals(flyout.Background, Theme.Brush("MenuGlass")),
                    "nested menu uses the same rounded dark surface");
                await CaptureSurface(flyout, "submenu-dark");
                move.IsSubmenuOpen = false;
                Theme.Apply(false, true);
                await WaitFor(() => ((SolidColorBrush)surface.Background).Color == SystemColors.MenuColor &&
                    menu.Items.OfType<MenuItem>().Any(x => ((SolidColorBrush)x.Foreground).Color == SystemColors.MenuTextColor),
                    "menu adopts Windows high-contrast colors instead of translucent theme colors");
            } finally {
                if (menu != null) menu.IsOpen = false;
                Theme.Apply();
            }
        }

        static async Task CheckTextEditorMenu(TextBox search) {
            ContextMenu menu = null;
            try {
                Theme.Apply(true, false);
                Keyboard.Focus(search);
                Assert(Keyboard.FocusedElement == search, "the search field has keyboard focus");
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(search), Environment.TickCount, Key.Apps) {
                    RoutedEvent = Keyboard.KeyUpEvent, Source = search
                });
                await WaitFor(() => {
                    menu = PresentationSource.CurrentSources.OfType<PresentationSource>()
                        .Where(source => source.RootVisual != null)
                        .Select(source => source.RootVisual as ContextMenu ?? Descendant<ContextMenu>(source.RootVisual))
                        .FirstOrDefault(candidate => candidate != null && candidate.IsOpen && candidate.PlacementTarget == search);
                    return menu != null;
                }, "the search field opens its native editing menu from the menu key");
                menu.ApplyTemplate();
                Assert(menu.GetType().Assembly == typeof(TextBox).Assembly && menu.GetType() != typeof(ContextMenu) &&
                    menu.Items.OfType<MenuItem>().Any(item => item.Command == ApplicationCommands.Copy),
                    "the editing popup retains the WPF text menu and its native commands");
                var surface = menu.Template.FindName("MenuSurface", menu) as Border;
                Assert(surface != null && surface.CornerRadius.TopLeft >= 8 && Equals(surface.Background, Theme.Brush("MenuGlass")),
                    "native search text menu uses the shared rounded dark surface");
                await WaitFor(() => {
                    menu.UpdateLayout();
                    return menu.Items.OfType<MenuItem>().All(item => {
                        item.ApplyTemplate();
                        return item.Template?.FindName("MenuRow", item) is Border;
                    });
                }, "native editing menu entries use the shared row template");
                await CaptureSurface(menu, "text-menu-dark");
                Theme.Apply(false, true);
                await WaitFor(() => ((SolidColorBrush)surface.Background).Color == SystemColors.MenuColor,
                    "native editing menu adopts opaque Windows high-contrast colors");
            } finally {
                if (menu != null) menu.IsOpen = false;
                Theme.Apply();
            }
        }

        static double DrawnDeviceWidth(Image image, FrameworkElement stage) {
            var drawing = VisualTreeHelper.GetContentBounds(image);
            return drawing.IsEmpty ? 0 : image.TransformToAncestor(stage).TransformBounds(drawing).Width * VisualTreeHelper.GetDpi(stage).DpiScaleX;
        }

        static async Task CheckFullscreen(MainWindow window, Grid shell) {
            var stage = (Grid)shell.FindName("CanvasArea");
            var film = (ListBox)shell.FindName("Film");
            var currentImage = ((Image)shell.FindName("FullImage")).Source;
            var previousState = window.WindowState;
            var previousStyle = window.WindowStyle;
            var previousMode = window.ResizeMode;
            var previousFilm = film.Visibility;
            var fullscreen = (Button)shell.FindName("Fullscreen");
            Press(stage, Key.F11);
            await WaitFor(() => window.WindowState == WindowState.Maximized && window.WindowStyle == WindowStyle.None && !film.IsVisible,
                "F11 enters borderless viewing and hides the filmstrip");
            Assert(!((Border)shell.FindName("InfoPanel")).IsVisible, "fullscreen hides image details");
            await Capture(window, "viewer-fullscreen");
            Press(stage, Key.Escape);
            await WaitFor(() => window.WindowState == previousState && window.WindowStyle == previousStyle
                && window.ResizeMode == previousMode && film.Visibility == previousFilm, "Escape restores the previous window and filmstrip");
            Assert(ReferenceEquals(currentImage, ((Image)shell.FindName("FullImage")).Source),
                "leaving fullscreen keeps the same decoded image visible");
            Click(fullscreen);
            await WaitFor(() => window.WindowStyle == WindowStyle.None, "fullscreen button enters fullscreen");
            Click(fullscreen);
            await WaitFor(() => window.WindowStyle == previousStyle && film.Visibility == previousFilm,
                "fullscreen button also returns to the previous viewer layout");
        }

        static async Task CheckCommands(MainWindow window, Grid shell, ListBox gallery) {
            var commands = (Grid)shell.FindName("CommandPanel");
            var list = (ListBox)shell.FindName("CommandList");
            var text = (TextBox)shell.FindName("CommandQuery");
            var trigger = (Button)shell.FindName("QuickActions");
            var original = gallery.ItemsSource;
            Click(trigger);
            await WaitFor(() => commands.IsVisible && list.Items.Count >= 10, "quick actions list library tools and albums");
            Assert(!gallery.IsHitTestVisible && gallery.IsEnabled && !ApplicationCommands.Open.CanExecute(null, text), "command overlay blocks input to the underlying library");
            await Capture(window, "commands");
            Press(text, Key.Down);
            Assert(list.SelectedIndex == 1, "down changes the command selection");
            text.Text = "no matching command";
            Assert(list.Items.Count == 0 && ((TextBlock)shell.FindName("CommandEmpty")).IsVisible, "commands explain empty search results");
            Press(text, Key.Escape);
            Assert(!commands.IsVisible && gallery.IsHitTestVisible && gallery.ItemsSource == original, "Escape closes commands without changing the grid");
            Click(trigger);
            await WaitFor(() => commands.IsVisible && text.Text == "", "opening quick actions starts a new search");
            text.Text = "绘画参考";
            Assert(list.Items.Count == 1, "search finds a named album");
            Press(text, Key.Enter);
            await WaitFor(() => !commands.IsVisible && ((TextBlock)shell.FindName("TitleText")).Text == "绘画参考" &&
                gallery.Items.Count == 1, "Enter jumps to a matching album");
            Click((Button)shell.FindName("RecentButton"));
            await WaitFor(() => gallery.Items.Count > 50, "recent page returns after a palette jump");
        }

        static async Task CheckWorkspace(MainWindow window, Grid shell, ListBox gallery, Library library) {
            var sidebar = (Border)shell.FindName("Sidebar");
            var bar = (Grid)shell.FindName("TopBar");
            var icon = (Image)shell.FindName("BrandIcon");
            var panel = Descendant<Tiles>(gallery);
            var photosOnly = (CheckBox)shell.FindName("PhotosOnly");
            var captionsHeight = panel.ExtentHeight;
            Assert((icon.Source as BitmapSource)?.PixelWidth == 64, "sidebar uses the embedded high-DPI app icon");
            photosOnly.IsChecked = true;
            window.UpdateLayout();
            await WaitFor(() => panel.ExtentHeight < captionsHeight && library.Pref("photosOnly") == "1",
                "photos-only view reclaims caption height");
            double width = bar.ActualWidth;
            Click((Button)shell.FindName("HidePanel"));
            await WaitFor(() => !sidebar.IsVisible && bar.ActualWidth > width && library.Pref("showSidebar") == "0",
                "collapsing the sidebar expands the workspace and persists");
            await Capture(window, "gallery-photos-only");
            Click((Button)shell.FindName("ShowPanel"));
            await WaitFor(() => sidebar.IsVisible && library.Pref("showSidebar") == "1", "sidebar can be restored");
            photosOnly.IsChecked = false;
            await WaitFor(() => library.Pref("photosOnly") == "0" && panel.ExtentHeight == captionsHeight,
                "returning to caption mode restores the original row height");
            var favorite = gallery.Items.Cast<Photo>().First(p => p.Favorite);
            var container = gallery.ItemContainerGenerator.ContainerFromItem(favorite) as ListBoxItem;
            if (container == null) {
                panel.RevealIndex(gallery.Items.IndexOf(favorite));
                window.UpdateLayout();
                container = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(favorite);
            }
            var heart = Descendant<Button>(container);
            Assert(heart != null && heart.Name == "QuickHeart" && heart.IsVisible, "favorited photo exposes quick toggle");
            var undo = (Button)shell.FindName("UndoFavorite");
            panel.SetVerticalOffset(panel.VerticalOffset + 22);
            window.UpdateLayout();
            var offset = panel.VerticalOffset;
            Click(heart);
            await WaitFor(() => undo.IsVisible && !library.ById(favorite.Id).Favorite, "unfavoriting offers undo in the gallery");
            await Capture(window, "gallery-undo");
            Assert(panel.VerticalOffset == offset, "toggling a heart preserves a partially scrolled row");
            Click(undo);
            await WaitFor(() => !undo.IsVisible && library.ById(favorite.Id).Favorite &&
                library.Albums().All(a => library.List(a[0]).Any(p => p.Id == favorite.Id)),
                "undo in the gallery restores both album assignments");
            window.UpdateLayout();
            var plain = gallery.Items.Cast<Photo>().First(p => !p.Favorite && !p.Missing &&
                gallery.ItemContainerGenerator.ContainerFromItem(p) != null);
            var target = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(plain);
            Click(Descendant<Button>(target));
            await WaitFor(() => library.ById(plain.Id).Favorite, "tile heart adds favorite without opening the viewer");
            await WaitFor(() => gallery.Items.Cast<Photo>().Any(p => p.Id == plain.Id && p.Favorite), "gallery updates the favorite marker");
            window.UpdateLayout();
            var saved = gallery.Items.Cast<Photo>().Single(p => p.Id == plain.Id);
            var savedItem = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(saved);
            Click(Descendant<Button>(savedItem));
            await WaitFor(() => !library.ById(plain.Id).Favorite, "tile heart removes the favorite");
            Press(gallery, Key.Home);
            await WaitFor(() => panel.FirstIndex == 0, "home reveals first tile after gallery actions");
        }

        static async Task CheckGalleryKeys(MainWindow window, ListBox gallery) {
            double wide = window.Width;
            window.UpdateLayout();
            int wideColumns = Descendant<Tiles>(gallery).ColumnCount;
            try {
                window.Width = window.MinWidth;
                window.UpdateLayout();
                var tiles = Descendant<Tiles>(gallery);
                int columns = tiles.ColumnCount;
                Assert(columns > 1 && columns < wideColumns, "narrow gallery lays out fewer columns");
                Press(gallery, Key.Home);
                Assert(gallery.SelectedIndex == 0, "Home selects the first gallery item");
                Press(gallery, Key.Right);
                Assert(gallery.SelectedIndex == 1, "Right selects the next gallery tile");
                Press(gallery, Key.Down);
                Assert(gallery.SelectedIndex == 1 + columns, "Down keeps the visual column after resizing");
                Press(gallery, Key.Up);
                Assert(gallery.SelectedIndex == 1, "Up returns to the previous row in the same column");
                Press(gallery, Key.End);
                var last = gallery.Items[gallery.Items.Count - 1];
                await WaitFor(() => gallery.SelectedItem == last && gallery.ItemContainerGenerator.ContainerFromItem(last) != null,
                    "End reveals the final virtualized gallery tile");
                Press(gallery, Key.Home);
                await WaitFor(() => gallery.SelectedIndex == 0 && tiles.FirstIndex == 0, "Home returns to the top of the virtualized gallery");
            } finally { window.Width = wide; window.UpdateLayout(); }
        }

        static async Task CheckAppearance(MainWindow w, ListBox gallery) {
            var shell = (Grid)w.Content;
            double width = w.Width, height = w.Height;
            try {
                Theme.Apply(false, false);
                Assert(((SolidColorBrush)shell.Background).Color == Colors.White, "light appearance uses the updated gallery background");
                var searchHint = (TextBlock)shell.FindName("SearchHint");
                var searchShortcut = (Border)shell.FindName("SearchShortcut");
                var searchBox = (TextBox)shell.FindName("SearchBox");
                Assert(searchHint.Text == "搜索文件名或路径" && searchShortcut.IsVisible,
                    "wide search explains what it matches and shows its shortcut");
                var recent = Descendant<TextBlock>((Button)shell.FindName("RecentButton"), t => t.Text == "最近添加");
                Assert(recent != null, "capture the recent label, not the sidebar count");
                await Capture(w, "gallery-light", (TextBlock)shell.FindName("TitleText"), recent, searchHint);
                if (DesktopTextCapture.Enabled) {
                    var measured = new FrameworkElement[] { (TextBlock)shell.FindName("TitleText"), recent, searchHint };
                    await CaptureVariant(w, "gallery-light-gray-small", new FrameworkElement[] { recent, searchHint },
                        TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, measured);
                    await Capture(w, "gallery-light-restored", measured);
                }
                Theme.Apply(true, false);
                Assert(((SolidColorBrush)shell.Background).Color == Color.FromRgb(28, 28, 28), "dark appearance applies to the existing gallery");
                await Capture(w, "gallery-dark", (TextBlock)shell.FindName("TitleText"), recent, searchHint);
                if (DesktopTextCapture.Enabled) {
                    var headingForCapture = (TextBlock)shell.FindName("TitleText");
                    var labels = new FrameworkElement[] { headingForCapture, recent, searchHint };
                    // Change only the three measured text elements; do not switch UI culture,
                    // font, theme, active window, or text-formatting mode between variants.
                    await CaptureVariant(w, "gallery-dark-zh-cn", labels, FrameworkElement.LanguageProperty,
                        System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"));
                    // The headline is already grayscale. Change only the two smaller labels.
                    await CaptureVariant(w, "gallery-dark-gray-small", new FrameworkElement[] { recent, searchHint },
                        TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale, labels);
                    await Capture(w, "gallery-dark-restored", labels);
                }

                Theme.Apply(false, true);
                Assert(Theme.HighContrast && ((SolidColorBrush)shell.Background).Color == SystemColors.WindowColor,
                    "contrast schemes override the app theme for the gallery background");
                var viewer = (Grid)shell.FindName("ViewerPage");
                Assert(((SolidColorBrush)viewer.Background).Color == SystemColors.WindowColor &&
                    ((SolidColorBrush)Theme.Brush("ViewerInk")).Color == SystemColors.WindowTextColor,
                    "viewer uses Windows contrast colors");
                Assert(((SolidColorBrush)Theme.Brush("FavoriteBadge")).Color == SystemColors.HighlightColor &&
                    ((SolidColorBrush)Theme.Brush("FavoriteBadgeInk")).Color == SystemColors.HighlightTextColor,
                    "favorite marker keeps the system contrast color pair");
                Theme.Apply(true, false);
                Assert(!Theme.HighContrast && ((SolidColorBrush)shell.Background).Color == Color.FromRgb(28,28,28),
                    "leaving system contrast restores the chosen app theme");

                w.Width = w.MinWidth; w.Height = w.MinHeight;
                w.UpdateLayout();
                Assert(shell.FindName("AddRoot") == null && shell.FindName("BatchMenu") == null &&
                    shell.FindName("OpenImage") == null, "old toolbar actions are replaced by selection");
                var heading = (TextBlock)shell.FindName("TitleText");
                Assert(TextOptions.GetTextFormattingMode(heading) == TextFormattingMode.Ideal &&
                    TextOptions.GetTextRenderingMode(heading) == TextRenderingMode.Grayscale, "gallery heading uses grayscale anti-aliasing with smooth outline measurement");
                foreach (var name in new[] { "SearchBox", "SelectionToggle", "SortPhotos", "FilterFiles" }) {
                    var control = (FrameworkElement)shell.FindName(name);
                    var rect = control.TransformToAncestor(shell).TransformBounds(new Rect(control.RenderSize));
                    Assert(rect.Left >= 0 && rect.Right <= shell.ActualWidth + 1 && rect.Width >= 52, name + " fits at minimum width");
                }
                bool compact = searchBox.ActualWidth < 215;
                Assert(searchHint.Text == (compact ? "搜索图片" : "搜索文件名或路径") && searchShortcut.IsVisible != compact,
                    "narrow-window search shows the complete label appropriate to its available width");
                var hintWidth = new FormattedText(searchHint.Text, System.Globalization.CultureInfo.CurrentUICulture,
                    searchHint.FlowDirection, new Typeface(searchHint.FontFamily, searchHint.FontStyle, searchHint.FontWeight, searchHint.FontStretch),
                    searchHint.FontSize, searchHint.Foreground, VisualTreeHelper.GetDpi(searchHint).PixelsPerDip).Width;
                Assert(searchHint.ActualWidth + 1 >= hintWidth, "the compact search hint fits its actual text");
                var tip = (string)searchBox.ToolTip;
                Assert(tip.StartsWith("搜索文件名或路径 (Ctrl+F)", StringComparison.Ordinal) &&
                    tip.Contains("folder:旅行 name:\"Tokyo Night\" ext:jpg"), "compact search explains scope, shortcut and query syntax");
                Assert(gallery.ActualHeight > 250, "compact layout preserves room for photos");
                await Capture(w, "gallery-compact", heading, recent, searchHint);
            } finally {
                w.Width = width; w.Height = height;
                Theme.Apply();
                w.UpdateLayout();
            }
        }

        static async Task CaptureVariant(Window window, string name, FrameworkElement[] changed,
            DependencyProperty property, object candidate, FrameworkElement[] measured = null) {
            var originals = changed.Select(x => x.ReadLocalValue(property)).ToArray();
            var effective = changed.Select(x => x.GetValue(property)).ToArray();
            var focused = Keyboard.FocusedElement;
            var source = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            try {
                for (int i = 0; i < changed.Length; i++) {
                    changed[i].SetValue(property, candidate);
                    changed[i].InvalidateMeasure();
                    changed[i].InvalidateVisual();
                }
                window.UpdateLayout();
                Assert(changed.All(x => Equals(x.GetValue(property), candidate)), name + " applies the requested variant");
                await Capture(window, name, measured ?? changed);
                Assert(ReferenceEquals(Keyboard.FocusedElement, focused) &&
                    new System.Windows.Interop.WindowInteropHelper(window).Handle == source,
                    name + " keeps the same focus and native window");
            } finally {
                for (int i = 0; i < changed.Length; i++) {
                    if (originals[i] == DependencyProperty.UnsetValue) changed[i].ClearValue(property);
                    else changed[i].SetValue(property, originals[i]);
                    // Restore the display list as well as the dependency property value.
                    changed[i].InvalidateMeasure();
                    changed[i].InvalidateVisual();
                }
                window.UpdateLayout();
            }
            Assert(changed.Select(x => x.GetValue(property)).SequenceEqual(effective), name + " restores the baseline");
        }

        static Task Capture(Window window, string name, params FrameworkElement[] controls) {
            window.UpdateLayout();
            return CaptureSurface((FrameworkElement)window.Content, name, controls);
        }

        static async Task CaptureSurface(FrameworkElement target, string name, params FrameworkElement[] controls) {
            string folder = Environment.GetEnvironmentVariable("FRAMESHELF_PREVIEW_DIR");
            bool desktop = DesktopTextCapture.Enabled &&
                (controls.Length > 0 || new[] { "menu-light", "menu-dark", "submenu-dark", "text-menu-dark" }.Contains(name));
            if (!desktop && string.IsNullOrEmpty(folder)) return;
            target.UpdateLayout();
            await Task.Delay(280);
            if (desktop) DesktopTextCapture.Save(target, name, controls.Where(x => x != null).ToArray());
            SavePreview(target, name);
        }

        static void SavePreview(FrameworkElement target, string name) {
            string folder = Environment.GetEnvironmentVariable("FRAMESHELF_PREVIEW_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            target.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth), (int)Math.Ceiling(target.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(target);
            var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(Directory.CreateDirectory(folder).FullName, name + ".jpg"))) encoder.Save(file);
        }

        static void Click(Button button) {
            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        }
        static void Press(UIElement target, Key key) {
            target.Focus();
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
        }
        static void Wheel(UIElement target, int delta) {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            target.RaiseEvent(args);
        }
        static T Descendant<T>(DependencyObject parent, Func<T, bool> match = null) where T : DependencyObject {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
                var child = VisualTreeHelper.GetChild(parent, i);
                var candidate = child as T;
                var found = candidate != null && (match == null || match(candidate)) ? candidate : Descendant<T>(child, match);
                if (found != null) return found;
            }
            return null;
        }
        static async Task WaitFor(Func<bool> condition, string detail,int attempts=120) {
            for (int i = 0; i < attempts && !condition(); i++) await Task.Delay(25);
            Assert(condition(), detail);
        }
        static void Assert(bool condition, string detail) {
            if (!condition) throw new InvalidOperationException("Failed: " + detail);
            Console.WriteLine("OK " + detail);
        }
    }
}
