using System;
using System.IO;
using System.Windows;

namespace FrameShelf {
    internal static class Program {
        internal static void ConfigureDpi() {
            // This build invokes csc directly. Opt in regardless of automatic framework targeting defaults.
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
        }

        [STAThread]
        public static int Main(string[] args) {
            ConfigureDpi();
            var app = new Application();
            try {
                Theme.Apply();
                Theme.Styles();
                string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameShelf");
                using (var library = new Library(home)) {
                    var window = new MainWindow(library, args.Length > 0 ? args[0] : null, @"E:\FrameShelfBackup");
                    window.Loaded += (s,e) => window.StartUpdateChecks();
                    int exitCode = app.Run(window);
                    window.WaitForWork();
                    Imaging.FinishGalleryWrites();
                    return exitCode;
                }
            } catch (Exception error) {
                MessageBox.Show("无法启动帧集。\n\n" + error.Message, "帧集", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
