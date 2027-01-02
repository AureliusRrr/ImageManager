using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrameShelf {
    internal static class Smoke {
        [STAThread]
        public static int Main(string[] args) {
            string output = Path.GetFullPath(args[0]);
            if (args.Length == 2 && (args[1] == "--continuity" || args[1] == "--continuity-before"))
                return RunContinuity(output, args[1] == "--continuity-before");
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
            if (args.Length == 3 && args[2] == "--measure-thumbnail-viewport") {
                return MeasureThumbnailViewport(output,fixtures);
            }
            if (args.Length == 3 && args[2] == "--prepare-continuous-scroll") {
                PrepareContinuousScroll(output,fixtures).GetAwaiter().GetResult();
                return 0;
            }
            if (args.Length == 3 && args[2] == "--measure-continuous-scroll") {
                return MeasureContinuousScroll(output,fixtures);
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
            CheckAdaptiveThumbnails(output).GetAwaiter().GetResult();
            CheckEarlyThumbnailDurability(output).GetAwaiter().GetResult();
            CheckFavoritePreservesWorkflow(output);
            CheckImageEditCopy(output);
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
                        string revealedImage = null;
                        string editDestination = Path.Combine(output, "edited-workflow-copy.png");
                        var external = new MainWindow(library, externalPath, revealPath: path => revealedImage = path,
                            pickEditedCopy: (owner, suggested) => editDestination) { ShowInTaskbar = false, ShowActivated = false };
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
                                var reveal = (Button)shell.FindName("ViewerReveal");
                                var edit = (Button)shell.FindName("EditImage");
                                Assert(reveal.IsEnabled && edit.IsEnabled, "external photo offers direct folder and editor actions");
                                Click(reveal);
                                await WaitFor(() => revealedImage == externalPath, "direct folder action selects the current external image, with its Unicode path");
                                Click(edit);
                                await WaitFor(() => Application.Current.Windows.OfType<ImageEditWindow>().Any(x => x.IsVisible), "editor opens from the viewer toolbar");
                                var editor = Application.Current.Windows.OfType<ImageEditWindow>().Single(x => x.IsVisible);
                                Assert(!editor.SaveButton.IsEnabled && editor.EditTransform.IsIdentity, "editor starts from original pixels with no pending edits");
                                Click(editor.RotateRightButton);
                                await WaitFor(() => editor.SaveButton.IsEnabled && !editor.EditTransform.IsIdentity, "rotating enables export");
                                Click(editor.UndoButton);
                                await WaitFor(() => editor.EditTransform.IsIdentity && !editor.SaveButton.IsEnabled, "undo restores the original");
                                Click(editor.FlipHorizontalButton);
                                await WaitFor(() => editor.SaveButton.IsEnabled, "flipping enables export");
                                var pendingTransform = editor.EditTransform;
                                Click(editor.CompareButton);
                                await WaitFor(() => (string)editor.CompareButton.Content == "查看编辑结果" && editor.EditTransform == pendingTransform,
                                    "checking the original does not discard pending edits");
                                Click(editor.CompareButton);
                                await WaitFor(() => (string)editor.CompareButton.Content == "查看原图", "comparing returns to edited preview");
                                await Capture(editor, "editor");

                                Click(editor.SaveButton);
                                await WaitFor(() => File.Exists(editDestination) && editor.RevealButton.IsEnabled, "editor writes a new PNG copy", 320);
                                Click(editor.RevealButton);
                                await WaitFor(() => revealedImage == editDestination, "editor can reveal its exported copy");
                                Assert(Sha256(externalPath).SequenceEqual(externalHash), "editor never rewrites the original ComfyUI workflow PNG");
                                Click(editor.CloseButton);
                                await WaitFor(() => !editor.IsVisible && imageName.Text == Path.GetFileName(externalPath), "closing editor returns to the same viewer image");
                                // Another realistic scenario: open an ordinary photograph, compare,
                                // and leave without creating or altering any files.
                                Click(nextPhoto);
                                await WaitFor(() => imageName.Text == Path.GetFileName(neighbor) && edit.IsEnabled, "neighbor photo is ready for editing");
                                var beforeNeighbor = Sha256(neighbor);
                                Click(edit);
                                await WaitFor(() => Application.Current.Windows.OfType<ImageEditWindow>().Any(x => x.IsVisible), "editor opens a real photograph");
                                var photoEditor = Application.Current.Windows.OfType<ImageEditWindow>().Single(x => x.IsVisible);
                                Click(photoEditor.RotateRightButton);
                                await WaitFor(() => photoEditor.SaveButton.IsEnabled, "real photograph rotates in preview");
                                await Capture(photoEditor, "editor-photo");
                                Click(photoEditor.CloseButton);
                                await WaitFor(() => !photoEditor.IsVisible, "cancel returns without saving");
                                Assert(beforeNeighbor.SequenceEqual(Sha256(neighbor)), "cancelled editing leaves the original photo unchanged");
                                Click((Button)shell.FindName("Prev"));
                                await WaitFor(() => imageName.Text == Path.GetFileName(externalPath) && edit.IsEnabled, "return to workflow source");
                                var viewerMenu = external.CreateViewerMenu((Grid)shell.FindName("CanvasArea"));
                                viewerMenu.IsOpen = true;
                                await WaitFor(() => viewerMenu.IsOpen, "viewer context menu opens with file actions");
                                var viewerMenuSurface = viewerMenu.Template.FindName("MenuSurface", viewerMenu) as Border;
                                Assert(viewerMenuSurface != null && ((SolidColorBrush)viewerMenuSurface.Background).Color ==
                                    ((SolidColorBrush)Theme.Brush("ViewerSurface")).Color,
                                    "viewer menu follows its dark canvas even with a light library theme");
                                await CaptureSurface(viewerMenu, "viewer-menu");
                                var menuReveal = viewerMenu.Items.OfType<MenuItem>().Single(x => (string)x.Header == "在资源管理器中显示");
                                revealedImage = null;
                                menuReveal.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, menuReveal));
                                await WaitFor(() => revealedImage == externalPath, "viewer menu reveal follows current photo");
                                viewerMenu.IsOpen = false;


                                Click((Button)shell.FindName("Heart"));
                                await WaitFor(() => library.ByPath(externalPath)?.Favorite == true && ((Button)shell.FindName("Heart")).IsEnabled, "external favorite is added");
                                external.Close(); external.WaitForWork();
                                using(var settingsLibrary=new Library(Path.Combine(output,"settings-library"))) {
                                    string pickedImage = neighbor;
                                    var settingsWindow=new MainWindow(settingsLibrary,null,backupFolder, () => pickedImage) {ShowInTaskbar=false,ShowActivated=false};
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
                                await CheckBrowsingContinuity(output);
                                app.Shutdown(0);
                            } catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
                        };
                        external.Show();
                    } catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
                };
                int result = app.Run(w);
                FinishGalleryWrites();
                if (result != 0) return result;
                Assert(!Directory.Exists(Path.Combine(data,"thumbs")) ||
                    Directory.GetFiles(Path.Combine(data,"thumbs"),"*.tmp",SearchOption.AllDirectories).Length==0,
                    "after WPF dispatcher shutdown, offered writes drain without dangling files");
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
            Console.WriteLine("Passed: SQLite, PNG/JPEG" + (checkWebp ? "/WebP" : "") + ", WPF gallery and viewer, albums, external preview and persisted location.");
            return 0;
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

        static int MeasureThumbnailViewport(string output,string fixtures) {
            Program.ConfigureDpi();
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Theme.Apply();Theme.Styles();
            // Deterministic large portrait pattern, independent files and thumbnails.
            const int pw=1440,ph=2160;
            var pixels=new byte[pw*ph*3];
            for(int y=0;y<ph;y++) for(int x=0;x<pw;x++) {
                int i=(y*pw+x)*3;
                byte tone=(byte)(((x/3+y/3)%2==0)?36:220);
                pixels[i]=(byte)(tone/2+y%80);pixels[i+1]=tone;pixels[i+2]=(byte)(tone/2+x%80);
            }
            string first=Path.Combine(fixtures,"portrait-00.jpg");
            var jpeg=new JpegBitmapEncoder {QualityLevel=92};
            jpeg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(pw,ph,96,96,PixelFormats.Bgr24,null,pixels,pw*3)));
            using(var f=File.Create(first)) jpeg.Save(f);
            for(int i=1;i<60;i++) File.Copy(first,Path.Combine(fixtures,"portrait-"+i.ToString("D2")+".jpg"));
            var hashes=Directory.GetFiles(fixtures).ToDictionary(f=>f,f=>Sha256(f));
            using(var library=new Library(Path.Combine(output,"data"))) {
                library.AddRoot(fixtures);
                library.Scan(System.Threading.CancellationToken.None);
                library.SetPref("showSidebar","2");
                library.SetPref("galleryDensity","2");
                library.SetPref("thumbnailLayout","1");
                var area=SystemParameters.WorkArea;
                var window=new MainWindow(library,null){Left=area.Left,Top=area.Top,Width=Math.Min(area.Width,1210),
                    Height=Math.Min(area.Height,790),ShowInTaskbar=false};
                window.Loaded+=async (s,e)=>{
                    try {
                        var shell=(Grid)window.Content;
                        var gallery=(ListBox)shell.FindName("Gallery");
                        await WaitFor(()=>Descendant<Tiles>(gallery)!=null && gallery.Items.Count==60,
                            "thumbnail benchmark loads all 60 independent portrait fixtures",320);
                        var panel=Descendant<Tiles>(gallery);
                        await WaitFor(()=>VisibleThumbs(panel).Count>0 && VisibleThumbs(panel).All(t=>t.Source!=null),
                            "initial visible thumbnails loaded",400);
                        var dpi=VisualTreeHelper.GetDpi(gallery);
                        Console.WriteLine(FormattableString.Invariant(
                            $"THUMB viewport={panel.ViewportWidth:F1}x{panel.ViewportHeight:F1} DIP; dpi={dpi.PixelsPerInchX:F0}; columns={panel.ColumnCount}; window={window.ActualWidth:F1}x{window.ActualHeight:F1}; original={pw}x{ph}"));
                        // Measure actual rendered image geometry rather than the requested tile width.
                        foreach(int mode in new[]{0,1,2}) {
                            Tiles.SetThumbnailLayout(gallery,mode);
                            window.UpdateLayout();
                            await WaitFor(()=>VisibleThumbs(panel).Count>0 && VisibleThumbs(panel).All(t=>t.Source!=null),
                                "visible images settle in composition "+mode,400);
                            if(Environment.GetEnvironmentVariable("FRAMESHELF_BENCH_REQUIRE_TIER")=="1")
                                await WaitFor(()=>VisibleThumbs(panel).All(t=>ThumbnailAdequate(t,panel,dpi)),
                                    "adaptive source pixels cover actual drawing size",400);
                            await Task.Delay(300);
                            var loaded=VisibleThumbs(panel);
                            foreach(var t in loaded.Take(2)) {
                                var b=(BitmapSource)t.Source;
                                var drawing=VisualTreeHelper.GetContentBounds(t);
                                var dimensions=t.TransformToAncestor(panel).TransformBounds(drawing);
                                double wx=dimensions.Width*dpi.DpiScaleX,hy=dimensions.Height*dpi.DpiScaleY;
                                Assert(wx>0 && hy>0,"thumbnail has actual non-empty WPF drawing geometry");
                                Console.WriteLine(FormattableString.Invariant(
                                    $"THUMB layout={mode} bitmap={b.PixelWidth}x{b.PixelHeight} drawn={wx:F1}x{hy:F1}px upsample={Math.Max(wx/b.PixelWidth,hy/b.PixelHeight):F3} visible={loaded.Count}"));
                            }
                        }
                        Tiles.SetThumbnailLayout(gallery,1);
                        window.UpdateLayout();
                        // Identical jumps in a cold-ish pass and two warm passes. Rendering callbacks
                        // measure dispatcher composition opportunities, not physical display FPS.
                        var intervals=new List<double>();var sw=System.Diagnostics.Stopwatch.StartNew();
                        double prev=0;
                        EventHandler render=(sender,args)=>{
                            double now=sw.Elapsed.TotalMilliseconds;
                            if(prev>0 && now>prev)intervals.Add(now-prev);
                            prev=now;
                        };
                        CompositionTarget.Rendering+=render;
                        try {
                            for(int pass=0;pass<3;pass++) {
                                var completions=new List<double>();int blanks=0,seen=0;
                                long memory=0;
                                intervals.Clear();prev=0;
                                foreach(int index in new[]{0,12,24,36,48,59,44,32,18,0}) {
                                    double start=sw.Elapsed.TotalMilliseconds;
                                    panel.AlignIndex(index);
                                    window.UpdateLayout();
                                    var current=VisibleThumbs(panel);
                                    Assert(current.Count>0,"scroll jump realizes visible thumbnail containers");
                                    seen+=current.Count;blanks+=current.Count(t=>t.Source==null);
                                    await WaitFor(()=>VisibleThumbs(panel).Count>0 && VisibleThumbs(panel).All(t=>t.Source!=null),
                                        "scroll viewport settles",400);
                                    completions.Add(sw.Elapsed.TotalMilliseconds-start);
                                    using(var process=System.Diagnostics.Process.GetCurrentProcess())
                                        memory=Math.Max(memory,process.WorkingSet64);
                                    await Task.Delay(50);
                                }
                                double median=completions.OrderBy(x=>x).ElementAt(completions.Count/2);
                                var sorted=intervals.OrderBy(x=>x).ToArray();
                                double p95=sorted.Length==0?0:sorted[(int)Math.Floor((sorted.Length-1)*.95)];
                                Console.WriteLine(FormattableString.Invariant(
                                    $"THUMB scroll pass={pass} initialBlank={blanks}/{seen} medianSettleMs={median:F1} maxSettleMs={completions.Max():F1} renderIntervals={sorted.Length} renderP95Ms={p95:F1} peakSampledWorkingSetMiB={memory/1048576.0:F1}"));
                            }
                        } finally {CompositionTarget.Rendering-=render;}
                        Assert(hashes.All(x=>x.Value.SequenceEqual(Sha256(x.Key))),"thumbnail viewport never modifies originals");
                        window.Close();window.WaitForWork();app.Shutdown(0);
                    } catch(Exception ex) {Console.Error.WriteLine(ex);if(window.IsVisible)window.Close();window.WaitForWork();app.Shutdown(1);}
                };
                window.Show();
                int code=app.Run();FinishGalleryWrites();return code;
            }
        }
        // Same test harness is copied into the exact 1.3.4 baseline checkout.
        // Reflection keeps the production implementation free of benchmark switches.
        static bool ThumbnailWorkersIdle() {
            var workers=(System.Threading.SemaphoreSlim)typeof(Imaging).GetField("workers",
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null);
            return workers.CurrentCount==3;
        }
        static Task DrainGalleryWrites() {
            var method=typeof(Imaging).GetMethod("WaitForGalleryWritesAsync",
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            return method==null?Task.CompletedTask:(Task)method.Invoke(null,new object[]{null,null});
        }
        static void FinishGalleryWrites() {
            var method=typeof(Imaging).GetMethod("FinishGalleryWrites",
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            if(method!=null)method.Invoke(null,null);
            else {
                // Baseline has no shutdown barrier. Wait only in the harness,
                // after timed measurements, so unoffered canceled writes can
                // clean up before the shared cache-integrity assertion.
                Assert(System.Threading.SpinWait.SpinUntil(ThumbnailWorkersIdle,5000),
                    "baseline benchmark waits for canceled workers after close");
            }
        }

        // Distinct synthetic images with a color-coded center (JPEG tolerant), mixed aspect ratios
        // and spatial detail outside the marker. No actual user files are involved.
        const int ScrollFixtureCount=240;
        static byte[] ScrollMarker(int id) {
            return new byte[]{(byte)(34+(id%8)*26),(byte)(34+((id/8)%8)*26),(byte)(40+(id/64)*42)};
        }
        static async Task PrepareContinuousScroll(string output,string fixtures) {
            Assert(Directory.GetFiles(fixtures).Length==0,"continuous-scroll fixtures begin empty");
            int[,] sizes={{1440,2160},{2160,1440},{1080,1080},{864,1728},{1600,900},{1280,1600}};
            for(int n=0;n<ScrollFixtureCount;n++) {
                int w=sizes[n%6,0],h=sizes[n%6,1];
                var pixels=new byte[w*h*3];var marker=ScrollMarker(n);
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    int i=(y*w+x)*3;
                    if(x>w/3 && x<w*2/3 && y>h/3 && y<h*2/3){
                        pixels[i]=marker[0];pixels[i+1]=marker[1];pixels[i+2]=marker[2];
                    }else{
                        int tone=((x/7+y/11+n)%2==0)?48:192;
                        pixels[i]=(byte)((tone+n*13+x/9)%256);
                        pixels[i+1]=(byte)((tone+x/17+y/13)%256);
                        pixels[i+2]=(byte)((tone+y/7+n*5)%256);
                    }
                }
                var encoder=new JpegBitmapEncoder{QualityLevel=86};
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,pixels,w*3)));
                using(var f=File.Create(Path.Combine(fixtures,"scroll-"+n.ToString("D3")+".jpg")))encoder.Save(f);
            }
            using(var library=new Library(Path.Combine(output,"data"))){
                library.AddRoot(fixtures);
                library.Scan(System.Threading.CancellationToken.None);
                library.SetPref("showSidebar","2");
                library.SetPref("galleryDensity","2");
                library.SetPref("thumbnailLayout","1");
                library.SetPref("gallerySort","Name");
                var photos=library.List("recent");
                Assert(photos.Count==ScrollFixtureCount,"indexed all distinct scroll fixtures");
                var prebuilt=Path.Combine(output,"prebuilt");
                foreach(int edge in new[]{320,448,640}){
                    var previews=await Task.WhenAll(photos.Select(photo=>Imaging.LoadThumbnail(photo,prebuilt,System.Threading.CancellationToken.None,edge)));
                    Assert(previews.All(b=>b!=null && b.IsFrozen && Math.Max(b.PixelWidth,b.PixelHeight)==edge),"prebuilt every thumbnail tier "+edge);
                }
                Assert(Directory.GetFiles(prebuilt,"*.png",SearchOption.AllDirectories).Length==ScrollFixtureCount*3,"all disk tiers prebuilt with exact library ids");
            }
            var hashes=Directory.GetFiles(fixtures).OrderBy(f=>f).Select(f=>Path.GetFileName(f)+" "+Convert.ToBase64String(Sha256(f)));
            File.WriteAllLines(Path.Combine(output,"original-sha256.txt"),hashes);
            Console.WriteLine("SCROLL prepared fixtureBytes="+Directory.GetFiles(fixtures).Sum(f=>new FileInfo(f).Length)+" images="+ScrollFixtureCount);
        }

        // A second connection holds the writer slot only while the input events
        // are dispatched. This makes the pending-save path independent of disk speed.
        static async Task FavoriteThenKey(MainWindow window, Library library, params Key[] keys) {
            string label = string.Join(" → ", keys);
            var shell = (Grid)window.Content;
            var stage = (Grid)shell.FindName("CanvasArea");
            var film = (ListBox)shell.FindName("Film");
            var original = (Photo)film.SelectedItem;
            bool saved = !original.Favorite;
            using (var writer = new Database(Path.Combine(library.Home, "library.sqlite"))) {
                writer.Transaction(() => {
                    Press(stage, Key.F);
                    Assert(!film.IsEnabled, "favorite save is in flight before " + label);
                    foreach (var key in keys) Press(stage, key);
                });
            }
            await WaitFor(() => film.IsEnabled && library.ById(original.Id).Favorite == saved,
                "save targets the original picture despite " + label);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        static int RunContinuity(string output, bool baseline) {
            Program.ConfigureDpi();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Apply(); Theme.Styles();
            app.Startup += async (s, e) => {
                try { await CheckBrowsingContinuity(output, baseline); app.Shutdown(0); }
                catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
            };
            int result = app.Run();
            FinishGalleryWrites();
            return result;
        }

        // The first WPF rendering callback that observes the requested bitmap,
        // not monitor presentation time or a claim about sustained frame rate.
        static async Task MeasureViewerKeys(Grid stage, ListBox film, Image full) {
            var samples = new List<double>();
            int start = film.SelectedIndex;
            foreach (var direction in new[] { 1, -1 }) {
                samples.Clear();
                for (int i = 0; i < 16; i++) {
                    int target = film.SelectedIndex + direction;
                    var photo = (Photo)film.Items[target];
                    var ready = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var clock = new System.Diagnostics.Stopwatch();
                    EventHandler render = (sender, args) => {
                        if (film.SelectedIndex != target || full.Source == null) return;
                        double elapsed = clock.Elapsed.TotalMilliseconds;
                        if (!MarkerMatches(photo,full.Source as BitmapSource))
                            ready.TrySetException(new InvalidOperationException("Wrong rendered picture: " + photo.Name));
                        else ready.TrySetResult(elapsed);
                    };
                    CompositionTarget.Rendering += render;
                    try {
                        clock.Start();
                        Press(stage, direction > 0 ? Key.Right : Key.Left);
                        if (await Task.WhenAny(ready.Task, Task.Delay(5000)) != ready.Task)
                            throw new TimeoutException("No matching WPF render for " + photo.Name);
                        samples.Add(await ready.Task);
                    } finally { CompositionTarget.Rendering -= render; }
                }
                Console.WriteLine(FormattableString.Invariant($"WPF_KEY direction={direction} samples={samples.Count} medianMs={ScrollPercentile(samples,.5):F2} maxMs={samples.Max():F2} verifiedPixels=true"));
            }
            Assert(film.SelectedIndex == start, "measured key sequence returns to starting picture");
        }

        static async Task CheckBrowsingContinuity(string output, bool baseline = false) {
            string home = Path.Combine(output, "continuity");
            string root = Directory.CreateDirectory(Path.Combine(home, "images")).FullName;
            var hashes = new Dictionary<string,byte[]>();
            for (int i = 0; i < 96; i++) {
                var folder = Directory.CreateDirectory(Path.Combine(root, i < 48 ? "north" : "south"));
                string path = Path.Combine(folder.FullName, "scroll-" + i.ToString("D3") + ".png");
                int width = i % 2 == 0 ? 768 : 1280, height = 1024;
                var pixels = new byte[3 * width * height];
                var marker = ScrollMarker(i);
                for (int j = 0; j < pixels.Length; j += 3) {
                    pixels[j] = marker[0]; pixels[j+1] = marker[1]; pixels[j+2] = marker[2];
                }
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width,height,96,96,PixelFormats.Bgr24,null,pixels,width*3)));
                using (var file = File.Create(path)) png.Save(file);
                hashes.Add(path, Sha256(path));
            }
            using (var library = new Library(Path.Combine(home, "data"))) {
                library.AddRoot(root);
                library.Scan(System.Threading.CancellationToken.None);
                library.SetPref("gallerySort", "Name");
                library.Favorite(library.List("recent").Select(p => p.Id), true);
                var window = new MainWindow(library, null) { Width = 720, Height = 540, ShowInTaskbar = false };
                window.Show();
                try {
                    var shell = (Grid)window.Content;
                    var gallery = (ListBox)shell.FindName("Gallery");
                    var search = (TextBox)shell.FindName("SearchBox");
                    var viewer = (Grid)shell.FindName("ViewerPage");
                    var stage = (Grid)shell.FindName("CanvasArea");
                    var full = (Image)shell.FindName("FullImage");
                    var film = (ListBox)shell.FindName("Film");
                    await WaitFor(() => gallery.Items.Count == 96 && Descendant<Tiles>(gallery) != null,
                        "narrow gallery imports both synthetic folders");
                    var panel = Descendant<Tiles>(gallery);
                    Func<bool> settled = () => VisibleThumbs(panel).Count != 0 && VisibleThumbs(panel).All(ScrollIdentityMatches);
                    await WaitFor(settled, "cold thumbnails match their own color markers");
                    search.Text = "folder:south";
                    await WaitFor(() => gallery.Items.Count == 48 && ((Photo)gallery.Items[0]).Name == "scroll-048.png",
                        "folder query switches to the second set");
                    search.Text = "folder:north";
                    await WaitFor(() => gallery.Items.Count == 48 && ((Photo)gallery.Items[0]).Name == "scroll-000.png",
                        "folder query returns to the first set");
                    Click((Button)shell.FindName("FavoritesButton"));
                    await WaitFor(() => library.Pref("page") == "favorites" && gallery.Items.Count == 48,
                        "favorites retain the folder filter");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    panel.AlignIndex(16);
                    window.UpdateLayout();
                    await WaitFor(settled, "initial viewport fills before reversing direction");
                    string anchor = ((Photo)gallery.Items[panel.FirstIndex]).Id;
                    var host = (ContentControl)shell.FindName("SettingsHost");
                    foreach (int mode in new[] { 1, 2, 0 }) {
                        panel.AlignIndex(16);
                        window.UpdateLayout();
                        Click((Button)shell.FindName("SettingsButton"));
                        await WaitFor(() => host.IsVisible, "open appearance over filtered results");
                        var layout = (Grid)host.Content;
                        var body = Logical<ContentControl>(layout).Single(c => c.Name == "SettingsBody");
                        Logical<ListBox>(body).Single(c => c.Name == "AppearanceTheme").SelectedIndex = mode == 1 ? 2 : 1;
                        Logical<ListBox>(body).Single(c => c.Name == "AppearanceThumbnailLayout").SelectedIndex = mode;
                        window.UpdateLayout();
                        Click(Logical<Button>(layout).Single(c => c.Name == "SettingsBack"));
                        await WaitFor(() => !host.IsVisible, "settings return to the narrow grid");
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        Console.WriteLine($"WPF_LAYOUT mode={mode} first={panel.FirstIndex} matched={((Photo)gallery.Items[panel.FirstIndex]).Id == anchor}");
                        if (!baseline) Assert(Tiles.GetThumbnailLayout(gallery) == mode && ((Photo)gallery.Items[panel.FirstIndex]).Id == anchor,
                            "layout " + mode + " restores the same first picture after changing row height");
                    }
                    foreach (var index in new[] { 32, 40, 24, 0, 16 }) {
                        panel.AlignIndex(index);
                        window.UpdateLayout();
                    }
                    panel.SetVerticalOffset(panel.VerticalOffset + 12);
                    window.UpdateLayout();
                    await WaitFor(settled, "warm viewport matches every marker after reversing direction");
                    int first = panel.FirstIndex;
                    double before = panel.VerticalOffset;
                    var next = (Photo)gallery.Items[first + 1];
                    var container = (ListBoxItem)gallery.ItemContainerGenerator.ContainerFromIndex(first);
                    var heart = Descendant<Button>(container);
                    Assert(first > 0 && heart.Name == "QuickHeart" && heart.IsVisible, "visible anchor exposes its favorite toggle");
                    Click(heart);
                    await WaitFor(() => gallery.Items.Count == 47, "quick heart removes one filtered favorite");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    double after = panel.VerticalOffset;
                    bool keptRow = Math.Abs(after - before) < 1 && ((Photo)gallery.Items[panel.FirstIndex]).Id == next.Id;
                    Click((Button)shell.FindName("UndoFavorite"));
                    await WaitFor(() => gallery.Items.Count == 48, "undo restores the filtered favorite");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    double undo = panel.VerticalOffset;
                    gallery.SelectedIndex = first;
                    Press(gallery, Key.Enter);
                    await WaitFor(() => full.Source != null, "filtered picture opens");
                    foreach (var key in new[] { Key.Right, Key.Right, Key.Left }) Press(stage, key);
                    await WaitFor(() => full.Source != null && (film.SelectedItem as Photo)?.Id == next.Id,
                        "viewer settles on the last requested picture");
                    Assert(MarkerMatches(next,full.Source as BitmapSource), "decoded pixels match the selected filmstrip entry");
                    await MeasureViewerKeys(stage,film,full);
                    Wheel(stage,120);
                    Assert(((ScaleTransform)((TransformGroup)full.RenderTransform).Children[0]).ScaleX > 1, "wheel zooms the current photo");
                    var originalSource = full.Source;
                    await FavoriteThenKey(window,library,Key.Right,Key.Left);
                    Assert(ReferenceEquals(originalSource,full.Source) && ((ScaleTransform)((TransformGroup)full.RenderTransform).Children[0]).ScaleX > 1,
                        "reversed navigation during save does not reload or reset zoom");
                    await FavoriteThenKey(window,library,Key.Right);
                    bool advanced = film.SelectedIndex == first + 2;
                    await WaitFor(() => full.Source != null, "viewer settles after favorite and Right");
                    var successor = (Photo)film.Items[first + 3];
                    await FavoriteThenKey(window,library,Key.Escape);
                    bool returned = !viewer.IsVisible;
                    Console.WriteLine(FormattableString.Invariant($"CONTINUITY first={first} offset={before:F1} removed={after:F1} undo={undo:F1} F+Right={advanced} F+Esc={returned}"));
                    Assert(hashes.All(pair => pair.Value.SequenceEqual(Sha256(pair.Key))), "browsing leaves all 96 originals byte-for-byte intact");
                    if (baseline) return;
                    Assert(keptRow && Math.Abs(undo - before) < 1, "removing the anchor and undoing preserve the partial row");
                    Assert(advanced && returned, "favorite saves retain subsequent navigation and return requests");
                    await WaitFor(() => (gallery.SelectedItem as Photo)?.Id == successor.Id &&
                        gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) is ListBoxItem,
                        "leaving a removed favorite reveals its next surviving neighbor");
                    Assert(library.ById(next.Id).Favorite && gallery.Items.Count == 47,
                        "rapid reversals only change the intended favorites");
                    await WaitFor(settled, "returned viewport fully populated with correct PNGs");
                    await CaptureSurface(shell, "continuity-return");
                } finally { window.Close(); window.WaitForWork(); }
            }
        }

        static bool ScrollIdentityMatches(Thumb t) => MarkerMatches(t.DataContext as Photo, t.Source as BitmapSource);

        static bool MarkerMatches(Photo photo, BitmapSource source) {
            if(photo == null || source == null)return false;
            int id;
            if(!int.TryParse(Path.GetFileNameWithoutExtension(photo.Name).Replace("scroll-",""),out id))return false;
            if(id<0||id>=ScrollFixtureCount)return false;
            var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgr24,null,0);
            var pixel=new byte[3];bitmap.CopyPixels(new Int32Rect(bitmap.PixelWidth/2,bitmap.PixelHeight/2,1,1),pixel,3,0);
            return pixel.Zip(ScrollMarker(id),(a,b)=>Math.Abs(a-b)).All(d=>d<=9);
        }
        static double ScrollPercentile(List<double> values,double fraction) {
            var sorted=values.OrderBy(v=>v).ToArray();
            return sorted.Length==0?0:sorted[(int)Math.Min(sorted.Length-1,Math.Ceiling(sorted.Length*fraction)-1)];
        }
        static int MeasureContinuousScroll(string output,string fixtures) {
            Program.ConfigureDpi();
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Theme.Apply();Theme.Styles();
            var token=System.Threading.CancellationToken.None;
            var name=Environment.GetEnvironmentVariable("FRAMESHELF_SCROLL_CASE")??"unknown";
            int cacheAtStart=Directory.Exists(Path.Combine(output,"data","thumbs"))?Directory.GetFiles(Path.Combine(output,"data","thumbs"),"*.png",SearchOption.AllDirectories).Length:0;
            Assert(cacheAtStart==(name.StartsWith("disk")?ScrollFixtureCount*3:0),"isolated disk cache at process start "+name);
            var originalHashes=File.ReadAllLines(Path.Combine(output,"original-sha256.txt"));
            var deliveredAtClose=new List<Photo>();
            using(var library=new Library(Path.Combine(output,"data"))){
                var area=SystemParameters.WorkArea;
                var window=new MainWindow(library,null){Left=area.Left,Top=area.Top,Width=Math.Min(area.Width,1210),Height=Math.Min(area.Height,790),ShowInTaskbar=false};
                window.Loaded+=async (s,e)=>{
                    try {
                        var gallery=(ListBox)((Grid)window.Content).FindName("Gallery");
                        await WaitFor(()=>Descendant<Tiles>(gallery)!=null&&gallery.Items.Count==ScrollFixtureCount,"continuous-scroll gallery loaded",400);
                        var panel=Descendant<Tiles>(gallery);
                        panel.AlignIndex(0);window.UpdateLayout();
                        await Task.Delay(100);
                        Assert(Math.Abs(panel.VerticalOffset)<1,"all cases begin at the same first viewport");
                        await WaitFor(()=>VisibleThumbs(panel).Count>0&&VisibleThumbs(panel).All(t=>t.Source!=null)&&ThumbnailWorkersIdle(),
                            "initial viewport settled and background workers idle",400);
                        Assert(VisibleThumbs(panel).All(ScrollIdentityMatches),"initial thumbnails match unique color-coded originals");
                        var dpi=VisualTreeHelper.GetDpi(gallery);
                        Console.WriteLine(FormattableString.Invariant($"SCROLL case={name} dpi={dpi.PixelsPerInchX:F0} viewport={panel.ViewportWidth:F0}x{panel.ViewportHeight:F0} columns={panel.ColumnCount} cacheAtStart={cacheAtStart}"));
                        var sw=System.Diagnostics.Stopwatch.StartNew();
                        var intervals=new List<double>();var firstFrames=new List<double>();
                        var fills=new List<double>();var inputs=new List<double>();var offsets=new List<int>();
                        double lastRender=-1,pendingInput=-1,lastInput=-1;int missedFrames=0,blank=0,seen=0,finalBlank=0,finalSeen=0;
                        long peak=0;int checkedImages=0;
                        Action sampleMemory=()=>{
                            using(var proc=System.Diagnostics.Process.GetCurrentProcess())peak=Math.Max(peak,proc.WorkingSet64);
                        };
                        EventHandler render=(sender,args)=>{
                            double now=sw.Elapsed.TotalMilliseconds;
                            if(lastRender>=0&&now>lastRender)intervals.Add(now-lastRender);
                            lastRender=now;
                            if(pendingInput>=0){firstFrames.Add(now-pendingInput);pendingInput=-1;}
                        };
                        CompositionTarget.Rendering+=render;
                        try{
                            for(int burst=0;burst<4;burst++){
                                // Four forward/reverse traces, continuous input every ~30 ms, never await
                                // thumbnails between inputs. Only the final viewport of each burst settles.
                                double start=panel.VerticalOffset;
                                double max=panel.ExtentHeight-panel.ViewportHeight;
                                double direction=burst%2==0?1:-1;
                                if(burst==1||burst==3)start=Math.Max(start,max*.55);
                                if(burst==2)start=Math.Min(start,max*.2);
                                int[] trace=Enumerable.Range(1,20).Concat(Enumerable.Range(6,14).Reverse()).Concat(Enumerable.Range(7,21)).ToArray();
                                double step=panel.ViewportHeight*.55;
                                for(int input=0;input<trace.Length;input++){
                                    int movement=trace[input];
                                    double now=sw.Elapsed.TotalMilliseconds;
                                    if(lastInput>=0)inputs.Add(now-lastInput);
                                    lastInput=now;
                                    if(pendingInput>=0)missedFrames++;
                                    pendingInput=now;
                                    panel.SetVerticalOffset(Math.Max(0,Math.Min(max,start+direction*movement*step)));
                                    window.UpdateLayout();
                                    offsets.Add((int)Math.Round(panel.VerticalOffset));
                                    var current=VisibleThumbs(panel);
                                    if(current.Count==0)throw new InvalidOperationException("No visible viewport after continuous scroll");
                                    seen+=current.Count;blank+=current.Count(t=>t.Source==null);
                                    sampleMemory();
                                    // Do not impose a full input interval on final-viewport timing.
                                    if(input<trace.Length-1)await Task.Delay(30);
                                }
                                double end=lastInput;
                                var final=VisibleThumbs(panel);
                                finalSeen+=final.Count;finalBlank+=final.Count(t=>t.Source==null);
                                Func<bool> settled=()=>VisibleThumbs(panel).Count>0&&VisibleThumbs(panel).All(t=>t.Source!=null);
                                for(int attempt=0;attempt<1000&&!settled();attempt++)await Task.Delay(5);
                                Assert(settled(),"continuous-scroll final viewport fills");
                                double fill=Math.Max(0,sw.Elapsed.TotalMilliseconds-end);
                                fills.Add(fill);
                                final=VisibleThumbs(panel);
                                Assert(final.All(ScrollIdentityMatches),"final viewport source identity matches every color-coded file");
                                checkedImages+=final.Count;
                                sampleMemory();
                                Console.WriteLine(FormattableString.Invariant($"SCROLL burst={burst} finalVisible={final.Count} settleMs={fill:F1} finalOffset={panel.VerticalOffset:F0}"));
                                await WaitFor(()=>ThumbnailWorkersIdle(),"all thumbnail work drains after final viewport",400);
                                await Task.Delay(80);
                                lastInput=-1;lastRender=-1;
                            }
                        } finally {CompositionTarget.Rendering-=render;}
                        using(var hash=System.Security.Cryptography.SHA256.Create())
                            Console.WriteLine("SCROLL traceHash="+Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join(",",offsets))))+" count="+offsets.Count);
                        Console.WriteLine(FormattableString.Invariant($"SCROLL summary case={name} liveBlank={blank}/{seen} finalBlank={finalBlank}/{finalSeen} finalFillMedianMs={ScrollPercentile(fills,.5):F1} finalFillP95Ms={ScrollPercentile(fills,.95):F1} renderP95Ms={ScrollPercentile(intervals,.95):F1} firstRenderP95Ms={ScrollPercentile(firstFrames,.95):F1} firstRenderSamples={firstFrames.Count} missedRenderInputs={missedFrames} cadenceP95Ms={ScrollPercentile(inputs,.95):F1} peakWorkingSetMiB={peak/1048576.0:F1} verifiedFinalImages={checkedImages}"));
                        await DrainGalleryWrites();
                        var cache=Path.Combine(output,"data","thumbs");
                        var cached=Directory.Exists(cache)?Directory.GetFiles(cache,"*.png",SearchOption.AllDirectories):new string[0];
                        int temp=Directory.Exists(cache)?Directory.GetFiles(cache,"*.tmp",SearchOption.AllDirectories).Length:0;
                        Console.WriteLine("SCROLL diskAfter="+cached.Length+" bytes="+cached.Sum(f=>new FileInfo(f).Length)+" danglingTemp="+temp);
                        Assert(temp==0,"no unfinished temporary thumbnail files after worker drain");
                        Assert(originalHashes.SequenceEqual(Directory.GetFiles(fixtures).OrderBy(f=>f).Select(f=>Path.GetFileName(f)+" "+Convert.ToBase64String(Sha256(f)))),"all 240 original file hashes unchanged");
                        // Start another visible decode after the timed trace, then close
                        // as soon as this source is visible (without waiting on PNG writes).
                        var target=gallery.Items.Cast<Photo>().FirstOrDefault(p=> !Directory.Exists(Path.Combine(cache,p.Id)))
                            ?? (Photo)gallery.Items[gallery.Items.Count-1];
                        int targetIndex=gallery.Items.IndexOf(target);
                        panel.AlignIndex(targetIndex);window.UpdateLayout();
                        await WaitFor(()=>VisibleThumbs(panel).Any(t=>((Photo)t.DataContext).Id==target.Id && ScrollIdentityMatches(t)),
                            "new visible source before immediate close",400);
                        deliveredAtClose.AddRange(VisibleThumbs(panel).Where(ScrollIdentityMatches)
                            .Select(t=>((Photo)t.DataContext)));
                        Assert(deliveredAtClose.Count>0,"close fixture captured visible thumbnail identities");
                        window.Close();window.WaitForWork();app.Shutdown(0);
                    }catch(Exception ex){Console.Error.WriteLine(ex);if(window.IsVisible)window.Close();window.WaitForWork();app.Shutdown(1);}
                };
                window.Show();int code=app.Run();FinishGalleryWrites();
                if(code!=0)return code;
                var reopenedRoot=Path.Combine(output,"data","thumbs");
                foreach(var photo in deliveredAtClose) {
                    var offline=new Photo{Id=photo.Id,FilePath=photo.FilePath,Stamp=photo.Stamp,Size=photo.Size,Missing=true};
                    var bitmap=Imaging.LoadThumbnail(offline,reopenedRoot,token,640).GetAwaiter().GetResult();
                    Assert(bitmap!=null && bitmap.IsFrozen,"visible-at-close thumbnail remains durable on reopen");
                }
                Assert(Directory.GetFiles(reopenedRoot,"*.tmp",SearchOption.AllDirectories).Length==0,
                    "immediate close leaves no unfinished temp previews");
                Console.WriteLine("SCROLL close/reopen verified="+deliveredAtClose.Count);
                return code;
            }
        }

        static bool ThumbnailAdequate(Thumb thumb,Tiles panel,DpiScale dpi) {
            if(!(thumb.Source is BitmapSource b))return false;
            var rect=thumb.TransformToAncestor(panel).TransformBounds(VisualTreeHelper.GetContentBounds(thumb));
            return Math.Max(b.PixelWidth,b.PixelHeight)>=640 ||
                (rect.Width*dpi.DpiScaleX<=b.PixelWidth+2 && rect.Height*dpi.DpiScaleY<=b.PixelHeight+2);
        }

        static List<Thumb> VisibleThumbs(Tiles panel) {
            var result=new List<Thumb>();
            if(panel==null)return result;
            double h=panel.ViewportHeight;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(panel);i++) {
                if(!(VisualTreeHelper.GetChild(panel,i) is FrameworkElement item))continue;
                var bounds=item.TransformToAncestor(panel).TransformBounds(new Rect(item.RenderSize));
                if(bounds.Bottom<=0 || bounds.Top>=h)continue;
                var thumb=Descendant<Thumb>(item);
                if(thumb!=null)result.Add(thumb);
            }
            return result;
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

        static async Task CheckAdaptiveThumbnails(string output) {
            string source=Path.Combine(output,"portrait.png");
            byte[] hash=Sha256(source);
            string root=Path.Combine(output,"adaptive-thumbnails");
            var photo=Photo.Temporary(source);
            photo.Id=Guid.NewGuid().ToString("N");
            var token=System.Threading.CancellationToken.None;
            var cache=new ThumbnailCache(root);
            Assert(Imaging.ThumbnailTier(320)==320 && Imaging.ThumbnailTier(321)==448 &&
                Imaging.ThumbnailTier(448)==448 && Imaging.ThumbnailTier(449)==640 &&
                Imaging.ThumbnailTier(1500)==640,"thumbnail tiers are bounded");
            var low=await cache.Load(photo,token,320);
            var medium=await cache.Load(photo,token,448);
            var high=await cache.Load(photo,token,640);
            Assert(low.PixelHeight==320 && medium.PixelHeight==448 && high.PixelHeight==640,
                "larger cards receive more decoded source pixels");
            Assert(ReferenceEquals(high,await cache.Load(photo,token,320)),
                "a high-tier memory preview satisfies a smaller card without decoding");
            await DrainGalleryWrites();
            string directory=Path.Combine(root,photo.Id);
            Assert(Directory.GetFiles(directory,"*.png").Length==3,"tiers preserve the old 320px cache");
            var fresh=new ThumbnailCache(root);
            Assert((await fresh.Load(photo,token,448)).PixelHeight==448,"higher tiers are durable after reopening");
            photo.Missing=true;
            using(File.Open(source,FileMode.Open,FileAccess.Write,FileShare.None)) {
                Assert((await fresh.Load(photo,token,640)).PixelHeight==640,"offline preview works from the high tier");
                foreach(var path in Directory.GetFiles(directory,"*-640.png"))File.Delete(path);
                Assert((await fresh.Load(photo,token,640)).PixelHeight==448,
                    "offline card falls back to an available lower tier");
            }
            photo.Missing=false;
            photo.Stamp++;
            Assert((await cache.Load(photo,token,448)).PixelHeight==448,"new thumbnail version decodes");
            await DrainGalleryWrites();
            Assert(Directory.GetFiles(directory,"*.png").Length==1,"new metadata invalidates all previous disk tiers");
            bool canceled=false;
            try {await fresh.Load(photo,new System.Threading.CancellationToken(true),640);}
            catch(OperationCanceledException){canceled=true;}
            Assert(canceled && hash.SequenceEqual(Sha256(source)),"tier cancellation and durable cache never modify source bytes");
        }

        static async Task CheckEarlyThumbnailDurability(string output) {
            string root=Path.Combine(output,"early-gallery-cache");
            var token=System.Threading.CancellationToken.None;
            byte[] bytes=File.ReadAllBytes(Path.Combine(output,"portrait.png"));
            var cache=new ThumbnailCache(root);
            // Each returned image may still be encoding. Immediately cancel the
            // card's request and disconnect the original before going offline.
            for(int i=0;i<12;i++) {
                string path=Path.Combine(output,"early-source-"+i+".png");
                File.WriteAllBytes(path,bytes);
                var photo=Photo.Temporary(path);photo.Id=Guid.NewGuid().ToString("N");
                using(var canceled=new System.Threading.CancellationTokenSource()) {
                    var visible=await cache.Load(photo,canceled.Token,i%2==0?320:640);
                    Assert(visible!=null&&visible.IsFrozen,"gallery receives immutable thumbnail");
                    canceled.Cancel();
                    File.Move(path,path+".offline");
                    photo.Missing=true;
                    var reopened=new ThumbnailCache(root);
                    var offline=await reopened.Load(photo,token,640);
                    Assert(offline!=null && offline.PixelHeight==visible.PixelHeight,
                        "offline read immediately after gallery handoff joins durable write");
                }
                File.Move(path+".offline",path);photo.Missing=false;
                Assert(bytes.SequenceEqual(File.ReadAllBytes(path)),"early display preserves disconnected original bytes");
            }
            // Independent windows must not misattribute a newer version to an
            // old request, and closing does not require a UI dispatcher to finish.
            var p=Photo.Temporary(Path.Combine(output,"early-source-0.png"));p.Id=Guid.NewGuid().ToString("N");
            var old=await cache.Load(p,token,640);
            p.Stamp++;
            var fresh=await new ThumbnailCache(root).Load(p,token,448);
            Assert(old.PixelHeight==640&&fresh.PixelHeight==448,"version and tier remain isolated during persistence");
            await DrainGalleryWrites();
            var directory=Path.Combine(root,p.Id);
            Assert(Directory.GetFiles(directory,"*.png").Any(x=>Path.GetFileName(x).StartsWith(p.Stamp+"-")),
                "old persistence cannot delete newer preview");
            Assert(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories).Length==0,
                "all gallery writes finish without temporary files");
            Console.WriteLine("EARLY gallery: 12 immediate disconnect/cancellation checks, version isolation and drain passed");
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

        static void CheckImageEditCopy(string output) {
            string folder = Directory.CreateDirectory(Path.Combine(output, "edit-copy-fixtures")).FullName;
            string original = Path.Combine(folder, "原图.png"), result = Path.Combine(folder, "旋转.png"),
                flipped = Path.Combine(folder, "翻转.png");
            // Six distinguishable opaque pixels; use explicit BGRA order and verify the
            // real PNG encoder/decoder, not just an expected matrix or thumbnail.
            byte[] pixels = Enumerable.Range(1,6).SelectMany(n=>new byte[] {(byte)(n*11), (byte)(n*13), (byte)(n*17), 255}).ToArray();
            var bitmap = BitmapSource.Create(3,2,96,96,PixelFormats.Bgra32,null,pixels,12);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file = File.Create(original)) encoder.Save(file);
            var originalHash = Sha256(original);
            var copy = new ImageEditCopy(original,new Size(3,2));
            copy.WritePng(result,ImageEditCopy.RotateRight);
            copy.WritePng(flipped,ImageEditCopy.FlipHorizontal);
            var rotated = new FormatConvertedBitmap(Imaging.Decode(result,0),PixelFormats.Bgra32,null,0);
            var mirror = new FormatConvertedBitmap(Imaging.Decode(flipped,0),PixelFormats.Bgra32,null,0);
            Assert(rotated.PixelWidth==2 && rotated.PixelHeight==3, "editing rotates the actual original-size pixels");
            Assert(mirror.PixelWidth==3 && mirror.PixelHeight==2, "horizontal flip preserves dimensions");
            byte[] actual = new byte[24], reversed = new byte[24];
            rotated.CopyPixels(actual,8,0); mirror.CopyPixels(reversed,12,0);
            byte[] expected = new[]{3,0,4,1,5,2}.SelectMany(n=>pixels.Skip(n*4).Take(4)).ToArray();
            byte[] expectedFlip = new[]{2,1,0,5,4,3}.SelectMany(n=>pixels.Skip(n*4).Take(4)).ToArray();
            Assert(actual.SequenceEqual(expected) && reversed.SequenceEqual(expectedFlip), "rotation and flip preserve exact pixel order and colors");
            bool blocked = false, originalBlocked = false;
            var existingHash = Sha256(result);
            try { copy.WritePng(result,ImageEditCopy.FlipVertical); } catch(IOException) { blocked = true; }
            try { copy.WritePng(original,ImageEditCopy.FlipVertical); } catch(IOException) { originalBlocked = true; }
            Assert(blocked && originalBlocked && Sha256(result).SequenceEqual(existingHash) &&
                Sha256(original).SequenceEqual(originalHash), "editing cannot overwrite original or existing destination");
            Assert(!Directory.EnumerateFiles(folder,"*.tmp").Any() && !ImageEditCopy.CanEdit(new Size(16000,16000)), "safe export leaves no temp file and bounds large allocations");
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
            var thumbnailLayout=Logical<ListBox>(body).Single(x => x.Name=="AppearanceThumbnailLayout");
            var animation=Logical<CheckBox>(body).Single(x => x.Name=="AppearanceMotion");
            Assert(thumbnailLayout.SelectedIndex==0 && Tiles.GetThumbnailLayout((ListBox)((Grid)owner.Content).FindName("Gallery"))==0,
                "full uncropped thumbnail layout is the default");
            thumbnailLayout.SelectedIndex=1;
            Assert(library.Pref("thumbnailLayout")=="1" && Tiles.GetThumbnailLayout((ListBox)((Grid)owner.Content).FindName("Gallery"))==1,
                "portrait-priority layout is applied and saved");
            thumbnailLayout.SelectedIndex=2;
            Assert(library.Pref("thumbnailLayout")=="2", "explicit crop preference remains available");
            thumbnailLayout.SelectedIndex=0;
            var motionSwitch=(IToggleProvider)new CheckBoxAutomationPeer(animation).GetPattern(PatternInterface.Toggle);
            if(animation.IsChecked==true) motionSwitch.Toggle();
            Assert(!Motion.UserEnabled && library.Pref("uiMotion")=="0","disabling animation applies immediately");
            motionSwitch.Toggle();
            Assert(Motion.UserEnabled && library.Pref("uiMotion")=="1","animation preference re-enables and persists");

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
            await Capture(owner, "settings-sources-dark");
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
            await CheckSidebarKeyboard(w,shell,gallery,library);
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
            await Capture(w, "gallery-search");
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
            // The viewer owns a snapshot of the result. A background comparison may
            // temporarily clear the hidden gallery while the viewer remains open.
            var lastCopy = (Photo)gallery.Items[gallery.Items.Count - 1];
            gallery.SelectedIndex = 0;
            Press(gallery, Key.Enter);
            var duplicateImage = (Image)shell.FindName("FullImage");
            await WaitFor(() => duplicateImage.Source != null, "duplicate opens in viewer");
            Press(gallery, Key.End);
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
            try {
                await WaitFor(() => gallery.Items.Count == 0 && ((TextBlock)shell.FindName("EmptyTitle")).Text == "未找到重复图片",
                    "unique file shows a dedicated empty result", attempts: 400);
            } catch {
                Console.WriteLine("Duplicate diagnostic: search=" + search.Text + "; state=" + state.SelectedIndex +
                    "; sort=" + order.SelectedIndex + "; items=" + gallery.Items.Count + "; title=" +
                    ((TextBlock)shell.FindName("EmptyTitle")).Text + "; hint=" + ((TextBlock)shell.FindName("EmptyHint")).Text +
                    "; status=" + ((TextBlock)shell.FindName("Status")).Text + "; viewer=" + ((Grid)shell.FindName("ViewerPage")).IsVisible);
                Console.WriteLine("Duplicate diagnostic: " + string.Join(" | ", gallery.Items.Cast<Photo>().Take(12).Select(p=>p.Name)));
                foreach (string field in new [] { "pendingSearch", "duplicateRequest", "duplicates", "duplicateQueryPage", "duplicateQueryText", "displayedRevision", "position" }) {
                    var value = typeof(MainWindow).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(w);
                    Console.WriteLine(field + "=" + Convert.ToString(value));
                }
                throw;
            }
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
            var motionLayer = (Canvas)density.Template.FindName("PART_MotionLayer",density);
            await WaitFor(()=>motionLayer.Children.OfType<Border>().Any(x=>x.IsVisible),"density has a persistent sliding indicator");
            var indicator=motionLayer.Children.OfType<Border>().Single();
            density.SelectedIndex=0;
            density.SelectedIndex=2;
            density.SelectedIndex=1;
            await WaitFor(()=>{
                var item=density.ItemContainerGenerator.ContainerFromIndex(1) as FrameworkElement;
                if(item==null) return false;
                return Math.Abs(indicator.TransformToVisual(motionLayer).Transform(new Point()).X -
                    item.TransformToVisual(motionLayer).Transform(new Point()).X)<.6;
            },"rapid segmented changes settle exactly on the latest selection");
            Assert(ReferenceEquals(indicator,motionLayer.Children.OfType<Border>().Single()),"segmented selection reuses a single indicator");
            var priorMotion=Motion.UserEnabled;
            var actualSystem=Motion.SystemAnimationPreference;
            try {
                // The CI desktop reports reduced motion by default. Exercise both preference
                // branches on exactly the same live WPF controls, without changing OS settings.
                Motion.SystemAnimationPreference=()=>true;
                Motion.UserEnabled=true;
                Assert(Motion.Enabled,"simulated animation-enabled system preference is honored");
                density.SelectedIndex=2;
                await WaitFor(()=>((TranslateTransform)indicator.RenderTransform).HasAnimatedProperties,
                    "a real WPF animation clock is applied to the persistent indicator");
                density.SelectedIndex=0;
                density.SelectedIndex=1;
                await WaitFor(()=>{
                    var item=density.ItemContainerGenerator.ContainerFromIndex(1) as FrameworkElement;
                    return item!=null && Math.Abs(indicator.TransformToVisual(motionLayer).Transform(new Point()).X -
                        item.TransformToVisual(motionLayer).Transform(new Point()).X)<.6;
                },"animated rapid reversal settles on the last-selected segment");
                var transform=new TranslateTransform();
                Motion.Move(transform,TranslateTransform.XProperty,100,true);
                Assert(transform.HasAnimatedProperties,"motion installs an actual animation clock");
                Motion.Move(transform,TranslateTransform.XProperty,20,true);
                await WaitFor(()=>Math.Abs(transform.X-20)<.1,"interrupted slide settles to exact destination");
                Motion.SystemAnimationPreference=()=>false;
                Motion.Move(transform,TranslateTransform.XProperty,30,true);
                Assert(transform.X==30 && !transform.HasAnimatedProperties,"system reduced motion snaps without transition");
                Motion.SystemAnimationPreference=()=>true;
                Motion.UserEnabled=false;
                Motion.Move(transform,TranslateTransform.XProperty,40,true);
                Assert(transform.X==40 && !transform.HasAnimatedProperties,"user-disabled motion snaps without transition");
            } finally {Motion.SystemAnimationPreference=actualSystem;Motion.UserEnabled=priorMotion;}
            var railLayer=(Canvas)shell.FindName("SidebarMotionLayer");
            await WaitFor(()=>railLayer.Children.OfType<Border>().Any(x=>x.IsVisible),"sidebar selection uses persistent indicator");
            var sidebarIndicator=railLayer.Children.OfType<Border>().Single();
            var recentContent=((Button)shell.FindName("RecentButton")).Content;
            var albumPanel=(StackPanel)shell.FindName("AlbumNav");
            var albumNode=albumPanel.Children.OfType<Button>().First();
            Click((Button)shell.FindName("FavoritesButton"));
            await WaitFor(()=>title.Text=="我的收藏","switching section changes content immediately");
            Click((Button)shell.FindName("RecentButton"));
            await WaitFor(()=>title.Text=="最近添加" && gallery.Items.Count==total,"rapid sidebar reversal returns to recent photos");
            await WaitFor(()=>Math.Abs(sidebarIndicator.TransformToVisual(railLayer).Transform(new Point()).Y-
                ((Button)shell.FindName("RecentButton")).TransformToVisual(railLayer).Transform(new Point()).Y)<.6,
                "sidebar rail settles on current section");
            Assert(ReferenceEquals(sidebarIndicator,railLayer.Children.OfType<Border>().Single()),"sidebar rail is not recreated on navigation");
            Assert(ReferenceEquals(recentContent,((Button)shell.FindName("RecentButton")).Content) && albumPanel.Children.Contains(albumNode),"navigation and album controls persist across gallery changes");
            var portrait=gallery.Items.Cast<Photo>().FirstOrDefault(x=>x.Name=="lossless-alpha.webp");
            if(portrait!=null){
                gallery.ScrollIntoView(portrait);
                await WaitFor(()=>gallery.ItemContainerGenerator.ContainerFromItem(portrait) is ListBoxItem item &&
                    Descendant<Thumb>(item)?.Source!=null,"full portrait thumbnail realized");
                var thumb=Descendant<Thumb>((ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(portrait));
                Assert(thumb.Stretch==Stretch.Uniform,"portrait thumbnail displays the entire original, not a crop");
                var currentPanel=Descendant<Tiles>(gallery);
                var fullHeight=currentPanel.ExtentHeight;
                Tiles.SetThumbnailLayout(gallery,1);
                await WaitFor(()=>currentPanel.ExtentHeight>fullHeight,"portrait priority increases gallery row height");
                Tiles.SetThumbnailLayout(gallery,2);
                gallery.ScrollIntoView(portrait);
                await WaitFor(()=>currentPanel.ExtentHeight<fullHeight &&
                    gallery.ItemContainerGenerator.ContainerFromItem(portrait) is ListBoxItem cropped &&
                    Descendant<Thumb>(cropped)?.Stretch==Stretch.UniformToFill,"explicit crop restores compact cards");
                Tiles.SetThumbnailLayout(gallery,0);
                gallery.ScrollIntoView(portrait);
                await WaitFor(()=>gallery.ItemContainerGenerator.ContainerFromItem(portrait) is ListBoxItem fitted &&
                    Descendant<Thumb>(fitted)?.Stretch==Stretch.Uniform,"switching back restores full image without new decoding");
            }
            await Capture(w,"gallery-full-thumbnails");
            density.SelectedIndex = 0;
            Assert(Tiles.GetTileWidth(gallery) == 140 && library.Pref("galleryDensity") == "0", "compact thumbnail density applies and persists");
            density.SelectedIndex = 2;
            Assert(Tiles.GetTileWidth(gallery) == 265 && library.Pref("galleryDensity") == "2", "spacious thumbnail density applies and persists");
            density.SelectedIndex = 1;
            var sort = (ComboBox)shell.FindName("SortPhotos");
            sort.IsDropDownOpen = true;
            var popup = (System.Windows.Controls.Primitives.Popup)sort.Template.FindName("PART_Popup", sort);
            await WaitFor(() => popup.IsOpen && popup.Child.IsVisible, "sorting dropdown opens with the themed template");
            var activeOption = (ComboBoxItem)sort.ItemContainerGenerator.ContainerFromIndex(sort.SelectedIndex);
            await WaitFor(() => activeOption != null && activeOption.Template.FindName("Chosen", activeOption) is System.Windows.Shapes.Path tick && tick.Visibility == Visibility.Visible,
                "menu shows a checkmark on the selected sort option");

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
            // A compact window is a common desktop workflow when dragging to another app.
            double viewerWidth = w.Width, viewerHeight = w.Height;
            w.Width = w.MinWidth; w.Height = w.MinHeight; w.UpdateLayout();
            foreach (var controlName in new[]{"Back","ViewerReveal","EditImage","ImageInfo","Heart","Fullscreen"}) {
                var control = (FrameworkElement)shell.FindName(controlName);
                var bounds = control.TransformToAncestor(shell).TransformBounds(new Rect(control.RenderSize));
                Assert(bounds.Left >= 0 && bounds.Right <= shell.ActualWidth + 1 && bounds.Width >= 30, controlName + " visible at minimal viewer width");
            }
            await Capture(w, "viewer-compact");
            w.Width = viewerWidth; w.Height = viewerHeight; w.UpdateLayout();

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
            // A one-image folder is both endpoints. Repeated navigation must not discard
            // a fully decoded image, interrupt inspection, or start another read.
            var inspectedImage = image.Source;
            foreach (var key in new[] { Key.Home, Key.End, Key.End, Key.Home }) {
                Press(stage, key);
                Assert(ReferenceEquals(inspectedImage, image.Source) && ((string)fit.Content).StartsWith("100%"),
                    "endpoint navigation preserves the displayed original and 1:1 zoom: " + key);
            }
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
            var strip = (ListBox)shell.FindName("Film");
            var name = (TextBlock)shell.FindName("ImageName");
            await WaitFor(() => strip.Items.Count == 2, "external folder shows both navigation targets");
            Press(stage, Key.Home);
            await WaitFor(() => name.Text == Path.GetFileName(path) && image.Source is BitmapSource && strip.SelectedIndex == 0,
                "Home still jumps from the last photo to the first");
            Press(stage, Key.End);
            await WaitFor(() => name.Text == Path.GetFileName(smallPath) && (image.Source as BitmapSource)?.PixelWidth == 32 && strip.SelectedIndex == 1,
                "End still jumps from the first photo to the last");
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

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void keybd_event(byte vk,byte scan,uint flags,IntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        static void NativeKey(byte vk,bool control=false) {
            if(control) keybd_event(0x11,0,0,IntPtr.Zero);
            try { keybd_event(vk,0,0,IntPtr.Zero); keybd_event(vk,0,2,IntPtr.Zero); }
            finally { if(control) keybd_event(0x11,0,2,IntPtr.Zero); }
        }

        static async Task CheckSidebarKeyboard(MainWindow window, Grid shell,ListBox gallery,Library library) {
            var search=(TextBox)shell.FindName("SearchBox");
            var query=(TextBox)shell.FindName("CommandQuery");
            var commands=(Grid)shell.FindName("CommandPanel");
            var sidebar=(Border)shell.FindName("Sidebar");
            var all=gallery.Items.Count;
            window.Activate();
            await WaitFor(()=>GetForegroundWindow()==new System.Windows.Interop.WindowInteropHelper(window).Handle,
                "native shortcut tests target the actual foreground test window");
            search.Focus();
            search.Text="样本";
            await WaitFor(()=>gallery.Items.Count>0 && gallery.Items.Count<all,"search query narrows gallery before sidebar shortcut",320);
            search.Select(1,1);
            Assert(Keyboard.FocusedElement==search,"search owns native keyboard focus before opening command palette");
            NativeKey(0x4b,true); // Ctrl+K
            await WaitFor(()=>commands.IsVisible && Keyboard.FocusedElement==query,"real Ctrl+K opens command palette");
            query.Text="收起侧栏";
            NativeKey(0x0d); // Enter
            await WaitFor(()=>!commands.IsVisible && library.Pref("showSidebar")=="2","palette toggles sidebar via real Enter");
            Assert(Keyboard.FocusedElement==search && search.SelectionStart==1 && search.SelectionLength==1,
                "palette sidebar action preserves search caret and selected characters");
            NativeKey(0x42,true); // Ctrl+B
            await WaitFor(()=>library.Pref("showSidebar")=="1" && sidebar.ActualWidth>175,"native Ctrl+B expands sidebar");
            Assert(Keyboard.FocusedElement==search && search.SelectionStart==1 && search.SelectionLength==1,
                "direct shortcut preserves search caret and selected characters");
            NativeKey(0x58); // X: real text input replaces the selected character
            await WaitFor(()=>search.Text.Equals("样x",StringComparison.OrdinalIgnoreCase),
                "typing immediately after sidebar toggles still edits the search field");
            search.Clear();
            await WaitFor(()=>gallery.Items.Count==all,"clearing search restores the gallery",320);
            int index=Math.Min(all-2,45);
            gallery.SelectedIndex=index;
            var photo=gallery.SelectedItem;
            var tiles=Descendant<Tiles>(gallery);
            tiles.AlignIndex(index);
            window.UpdateLayout();
            await WaitFor(()=>gallery.ItemContainerGenerator.ContainerFromItem(photo) is ListBoxItem,"scrolled keyboard tile realized");
            ((ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(photo)).Focus();
            Assert(gallery.ItemContainerGenerator.ContainerFromItem(photo) is ListBoxItem focused && focused.IsKeyboardFocusWithin,
                "scrolled tile owns keyboard focus before reflow");
            NativeKey(0x42,true);
            await WaitFor(()=>library.Pref("showSidebar")=="2" && gallery.IsKeyboardFocusWithin &&
                gallery.ItemContainerGenerator.ContainerFromItem(photo) is ListBoxItem item && item.IsKeyboardFocusWithin,
                "sidebar reflow retains the scrolled tile keyboard focus");
            Assert(ReferenceEquals(gallery.SelectedItem,photo),"sidebar reflow preserves selected image");
            NativeKey(0x27); // Right
            await WaitFor(()=>gallery.SelectedIndex==index+1 &&
                gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) is ListBoxItem right && right.IsKeyboardFocusWithin,
                "real Right continues keyboard browsing without clicking");
            NativeKey(0x42,true);
            await WaitFor(()=>library.Pref("showSidebar")=="1" && gallery.IsKeyboardFocusWithin &&
                gallery.ItemContainerGenerator.ContainerFromItem(gallery.SelectedItem) is ListBoxItem active && active.IsKeyboardFocusWithin,
                "expansion restores the active tile focus");
            NativeKey(0x24); // Home
            await WaitFor(()=>gallery.SelectedIndex==0 && Descendant<Tiles>(gallery).FirstIndex==0,
                "real Home restores the gallery at its start");
            window.SetSelectionMode(true);
            gallery.SelectedItems.Add(gallery.Items[1]);
            gallery.SelectedItems.Add(gallery.Items[2]);
            var selected=gallery.SelectedItems.Cast<Photo>().Select(x=>x.Id).OrderBy(x=>x).ToArray();
            var independent=gallery.Items[index];
            Descendant<Tiles>(gallery).AlignIndex(index);
            window.UpdateLayout();
            await WaitFor(()=>gallery.ItemContainerGenerator.ContainerFromItem(independent) is ListBoxItem,
                "multi-select can focus a separate scrolled tile");
            ((ListBoxItem)gallery.ItemContainerGenerator.ContainerFromItem(independent)).Focus();
            NativeKey(0x42,true);
            await WaitFor(()=>library.Pref("showSidebar")=="2" &&
                gallery.ItemContainerGenerator.ContainerFromItem(independent) is ListBoxItem focus && focus.IsKeyboardFocusWithin,
                "multi-select sidebar toggle restores the independent focused tile");
            Assert(selected.SequenceEqual(gallery.SelectedItems.Cast<Photo>().Select(x=>x.Id).OrderBy(x=>x)),
                "sidebar reflow does not add or remove multiselected images");
            NativeKey(0x42,true);
            await WaitFor(()=>library.Pref("showSidebar")=="1","multi-select toggle expands sidebar");
            window.SetSelectionMode(false);
            gallery.Focus();
            NativeKey(0x24);
            await WaitFor(()=>gallery.SelectedIndex==0 && Descendant<Tiles>(gallery).FirstIndex==0,
                "leaving selection mode returns to initial gallery");
        }

        static Rect SidebarBounds(FrameworkElement item,FrameworkElement ancestor) =>
            item.TransformToAncestor(ancestor).TransformBounds(new Rect(item.RenderSize));

        static void CheckToolDock(Grid shell,Border sidebar,bool compact) {
            var dock=(UniformGrid)shell.FindName("ToolDockGrid");
            var items=dock.Children.OfType<Button>().ToArray();
            Assert(items.Length==4 && dock.Columns==(compact?1:2),"utility dock uses two columns or one compact column");
            string[] names={"打开图片","快捷操作","扫描目录","图库设置"};
            for(int i=0;i<items.Length;i++) {
                var r=SidebarBounds(items[i],sidebar);
                Assert(items[i].IsVisible && items[i].Focusable && AutomationProperties.GetName(items[i])==names[i] &&
                    items[i].ToolTip.ToString().StartsWith(names[i]) && r.Height>=34 && r.Width>=34 &&
                    r.X>=0 && r.Right<=sidebar.ActualWidth+1 && r.Bottom<=sidebar.ActualHeight+1,
                    "utility dock preserves reachable full-name target "+names[i]);
            }
            var first=SidebarBounds(items[0],dock);var second=SidebarBounds(items[1],dock);
            Assert(compact?second.Top>=first.Bottom-1:second.Left>=first.Right-1 && Math.Abs(second.Top-first.Top)<1,
                "utility controls are laid out rather than overlaid");
            Assert(items[0].Command==ApplicationCommands.Open && AutomationProperties.GetAcceleratorKey(items[1])=="Ctrl+K",
                "utility commands preserve their native command and shortcut");
        }
        static async Task CaptureSidebarThemes(MainWindow w,string stem) {
            var dark=Theme.Dark;var hc=Theme.HighContrast;
            try {
                Theme.Apply(false,false);await Capture(w,stem+"-light");
                Theme.Apply(true,false);await Capture(w,stem+"-dark");
            } finally { Theme.Apply(dark,hc);w.UpdateLayout(); }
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
            await WaitFor(() => sidebar.IsVisible && sidebar.ActualWidth < 70 && bar.ActualWidth > width && library.Pref("showSidebar") == "2" &&
                ((Button)shell.FindName("AlbumFlyout")).IsVisible,
                "collapsing the sidebar retains an icon rail, expands the workspace and persists");
            Assert(!((FrameworkElement)shell.FindName("AlbumHeading")).IsVisible && ((Button)shell.FindName("RecentButton")).IsVisible,
                "compact sidebar retains navigation and groups albums into a flyout");
            var flyout=(Button)shell.FindName("AlbumFlyout");
            Click(flyout);
            await WaitFor(()=>flyout.ContextMenu?.IsOpen==true,"compact rail offers a collection flyout");
            Assert(flyout.ContextMenu.Items.OfType<MenuItem>().Any(x=>x.Header.ToString().Contains("绘画参考")),"collection flyout preserves album names");
            await CaptureSurface(flyout.ContextMenu,"sidebar-album-menu");
            flyout.ContextMenu.IsOpen=false;
            await Capture(window, "gallery-photos-only");
            await Capture(window,"sidebar-compact");
            Click((Button)shell.FindName("HidePanel"));
            await WaitFor(() => sidebar.IsVisible && sidebar.ActualWidth > 175 && library.Pref("showSidebar") == "1", "sidebar can be restored");
            await CaptureSidebarThemes(window,"sidebar-expanded-normal");
            // Constrained-height workspaces must keep collections reachable
            // without sacrificing fixed brand and settings controls.
            var extraAlbums = new List<string>();
            double sidebarWidth = window.Width, sidebarHeight = window.Height;
            try {
                for(int n=0;n<12;n++) extraAlbums.Add(library.AddAlbum("导航回归-" + n.ToString("D2")));
                // Direct library fixture writes bypass the UI's EditAlbum refresh.
                // Invoke actual recent navigation to reconcile these new buttons.
                Click((Button)shell.FindName("RecentButton"));
                var nav=(StackPanel)shell.FindName("AlbumNav");
                await WaitFor(()=>nav.Children.Count==library.Albums().Count,"added collections appear in the real sidebar");
                window.Width=window.MinWidth; window.Height=window.MinHeight; window.UpdateLayout();
                var scroller=(ScrollViewer)(shell.FindName("SidebarScroll")??shell.FindName("AlbumScroll"));
                var header=(Grid)shell.FindName("SidebarHeader");
                var settings=(Button)shell.FindName("SettingsButton");
                var last=nav.Children.OfType<Button>().Last();
                scroller.ScrollToTop();
                await WaitFor(()=>scroller.VerticalOffset<1,"scrollable sidebar opens at the top");
                window.UpdateLayout(); CheckToolDock(shell,sidebar,false);
                Assert(SidebarBounds(nav.Children.OfType<Button>().First(),scroller).Bottom<=scroller.ViewportHeight+1,
                    "first collection is fully discoverable without scrolling at minimum window size");
                var fixture=nav.Children.OfType<Button>().First(b=>((string[])b.Tag)[1]=="导航回归-00");
                var label=Descendant<TextBlock>(fixture);
                double natural=new FormattedText(label.Text,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),label.FlowDirection,
                    new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground,
                    VisualTreeHelper.GetDpi(label).PixelsPerDip).Width;
                Assert(label.Text=="导航回归-00" && label.ActualWidth+1>=natural,
                    "four CJK glyphs plus a numeric suffix remain distinguishable at minimum width");
                var sb=(ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar",scroller);
                var track=(Track)sb.Template.FindName("PART_Track",sb);var thumb=track.Thumb;
                var grip=(Border)thumb.Template.FindName("SidebarGrip",thumb);
                var gripScale=(ScaleTransform)grip.RenderTransform;
                double hit=thumb.ActualWidth;
                Assert(sb.IsVisible && hit>=12 && grip.Width==6 && thumb.InputHitTest(new Point(1,thumb.ActualHeight/2))!=null,
                    "thin visual marker retains a wider transparent thumb hit target");
                var previousMotion=Motion.UserEnabled;
                try {
                    Motion.UserEnabled=false;
                    Motion.SetGripScale(grip,1);
                    Assert(gripScale.ScaleX==1 && thumb.ActualWidth==hit && !gripScale.HasAnimatedProperties,"reduced motion expands paint only");
                    Motion.SetGripScale(grip,.5);
                    Assert(gripScale.ScaleX==.5 && !gripScale.HasAnimatedProperties,"resting 3-DIP marker snaps without motion");
                } finally { grip.ClearValue(Motion.GripScaleProperty);Motion.UserEnabled=previousMotion; }
                Console.WriteLine(FormattableString.Invariant($"SIDEBAR label={label.ActualWidth:F1}/{natural:F1} DIP; thumb={hit:F0} DIP; first collection bottom={SidebarBounds(nav.Children.OfType<Button>().First(),scroller).Bottom:F0}; viewport={scroller.ViewportHeight:F0}"));
                await Capture(window,"sidebar-narrow-top");
                await CaptureSidebarThemes(window,"sidebar-expanded-min");
                var wheelArgs=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){ RoutedEvent=Mouse.MouseWheelEvent };
                fixture.RaiseEvent(wheelArgs);
                await WaitFor(()=>scroller.VerticalOffset>0,"wheel input scrolls the collection list");
                scroller.ScrollToTop();await WaitFor(()=>scroller.VerticalOffset<1,"reset scroll before native thumb test");
                thumb.RaiseEvent(new DragDeltaEventArgs(0,24){ RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent });
                await WaitFor(()=>scroller.VerticalOffset>0,"native track receives thumb drag delta and scrolls collection list");
                scroller.ScrollToTop();await WaitFor(()=>scroller.VerticalOffset<1,"reset scroll after drag");

                Console.WriteLine("Sidebar short viewport: "+scroller.ViewportHeight+" DIP, scroll range "+scroller.ScrollableHeight+" DIP");
                Assert(scroller.ViewportHeight>100 && scroller.ScrollableHeight>0,
                    "short workspace retains a useful scrollable navigation viewport");
                last.BringIntoView();
                await WaitFor(()=>scroller.VerticalOffset>0,"last collection can be brought into the viewport");
                Assert(last.Focus(),"last collection can receive keyboard focus");
                Click(last);
                await WaitFor(()=>((TextBlock)shell.FindName("TitleText")).Text==((string[])last.Tag)[1],"collection in the short sidebar opens");
                var layer=(Canvas)shell.FindName("SidebarMotionLayer");
                var indicator=layer.Children.OfType<Border>().Single();
                await WaitFor(()=>indicator.IsVisible,"selection indicator follows the revealed collection");
                Assert(header.IsVisible && settings.IsVisible &&
                    settings.TransformToAncestor(sidebar).TransformBounds(new Rect(settings.RenderSize)).Bottom<=sidebar.ActualHeight+1,
                    "brand and settings remain visible during collection scrolling");
                await Capture(window,"sidebar-narrow-collection");
                double savedOffset=scroller.VerticalOffset;
                Click((Button)shell.FindName("HidePanel"));
                await WaitFor(()=>library.Pref("showSidebar")=="2" && scroller.VerticalOffset<1,"compact rail starts at the top");
                window.UpdateLayout(); CheckToolDock(shell,sidebar,true);
                Assert(SidebarBounds((Button)shell.FindName("AlbumFlyout"),scroller).Bottom<=scroller.ViewportHeight+1,
                    "entire compact navigation remains available at minimum height");
                await CaptureSidebarThemes(window,"sidebar-compact-min");
                Click((Button)shell.FindName("HidePanel"));
                await WaitFor(()=>library.Pref("showSidebar")=="1" && Math.Abs(scroller.VerticalOffset-savedOffset)<2,
                    "re-expanding restores the collection scroll position");
                scroller.ScrollToTop();
                await WaitFor(()=>scroller.VerticalOffset<1,"primary library navigation remains reachable");
                Click((Button)shell.FindName("RecentButton"));
                await WaitFor(()=>((TextBlock)shell.FindName("TitleText")).Text=="最近添加","return to recent pictures without losing navigation");
            } finally {
                foreach(string id in extraAlbums) library.DeleteAlbum(id);
                window.Width=sidebarWidth; window.Height=sidebarHeight; window.UpdateLayout();
                Click((Button)shell.FindName("RecentButton"));
            }
            await WaitFor(()=>((StackPanel)shell.FindName("AlbumNav")).Children.Count==library.Albums().Count,
                "temporary navigation fixtures are removed");
            // Run actual composition clocks on the same app, including reversal.
            var realSystem=Motion.SystemAnimationPreference;var realMotion=Motion.UserEnabled;
            var workspace=(Grid)shell.FindName("Workspace");
            int renders=0,widthChanges=0;
            EventHandler rendered=(s,e)=>renders++;
            SizeChangedEventHandler changed=(s,e)=>{if(e.WidthChanged)widthChanges++;};
            try {
                Motion.SystemAnimationPreference=()=>true;Motion.UserEnabled=true;
                CompositionTarget.Rendering+=rendered;workspace.SizeChanged+=changed;
                Click((Button)shell.FindName("HidePanel"));
                await WaitFor(()=>library.Pref("showSidebar")=="2" && workspace.RenderTransform is TranslateTransform t && t.HasAnimatedProperties,
                    "sidebar collapse runs a real render-transform clock");
                Click((Button)shell.FindName("HidePanel"));
                await WaitFor(()=>library.Pref("showSidebar")=="1" && workspace.RenderTransform is TranslateTransform t && Math.Abs(t.X)<.5,
                    "rapid expand while collapsing reaches the newest layout");
                Assert(widthChanges<=2,"sidebar motion changes virtualized gallery layout at most once per toggle");
                Console.WriteLine("Sidebar composition sample: renders="+renders+" layout-width-changes="+widthChanges);
                // A disappearing target must clear its highlight, not leave the old row selected.
                var testLayer=new Canvas {Width=120,Height=80};
                var testTarget=new Border {Width=100,Height=32};
                testLayer.Children.Add(testTarget);
                var host=(Canvas)shell.FindName("SidebarMotionLayer");
                host.Children.Add(testLayer);
                var testRail=new MotionRail(testLayer,true);
                try {
                    window.UpdateLayout();
                    testRail.Select("visible",testTarget);
                    await WaitFor(()=>testRail.Pill.IsVisible,"motion rail highlights a valid target");
                    testRail.Select("missing",null);
                    Assert(!testRail.Pill.IsVisible && testRail.Destination.IsEmpty,"invalid selection clears the prior highlight");
                    testRail.Select("visible",testTarget);
                    await WaitFor(()=>testRail.Pill.IsVisible,"returning target restores the highlight");
                    testTarget.Visibility=Visibility.Collapsed;
                    await WaitFor(()=>!testRail.Pill.IsVisible,"hidden target clears highlight during layout");
                } finally {testRail.Detach();host.Children.Remove(testLayer);}
                var hover=new Border {Opacity=0};
                var rail=(Canvas)shell.FindName("SidebarMotionLayer");rail.Children.Add(hover);
                try {
                    Motion.SetOpacityTarget(hover,1);
                    Motion.SetOpacityTarget(hover,.35);
                    await WaitFor(()=>Math.Abs(hover.Opacity-.35)<.02,"hover interruption finishes on the latest opacity");
                    Motion.SystemAnimationPreference=()=>false;
                    Motion.SetOpacityTarget(hover,0);
                    Assert(hover.Opacity==0 && !hover.HasAnimatedProperties,"reduced motion snaps interactive highlight");
                } finally {rail.Children.Remove(hover);}
            } finally {CompositionTarget.Rendering-=rendered;workspace.SizeChanged-=changed;Motion.SystemAnimationPreference=realSystem;Motion.UserEnabled=realMotion;}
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
                await Capture(w, "gallery-light");
                Theme.Apply(true, false);
                Assert(((SolidColorBrush)shell.Background).Color == Color.FromRgb(28, 28, 28), "dark appearance applies to the existing gallery");
                await Capture(w, "gallery-dark");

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
                await Capture(w, "gallery-compact");
            } finally {
                w.Width = width; w.Height = height;
                Theme.Apply();
                w.UpdateLayout();
            }
        }

        static Task Capture(Window window, string name) {
            window.UpdateLayout();
            return CaptureSurface((FrameworkElement)window.Content, name);
        }

        static async Task CaptureSurface(FrameworkElement target, string name) {
            string folder = Environment.GetEnvironmentVariable("FRAMESHELF_PREVIEW_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            target.UpdateLayout();
            await Task.Delay(280);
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
        static T Descendant<T>(DependencyObject parent) where T : DependencyObject {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
                var child = VisualTreeHelper.GetChild(parent, i);
                var found = child as T ?? Descendant<T>(child);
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
