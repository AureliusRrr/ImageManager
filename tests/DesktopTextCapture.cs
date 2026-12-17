using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace FrameShelf {
    // Optional capture on an isolated interactive Windows runner. No resampling or offscreen WPF rendering.
    internal static class DesktopTextCapture {
        internal static bool Enabled { get { return !string.IsNullOrEmpty(Folder); } }
        static string Folder { get { return Environment.GetEnvironmentVariable("FRAMESHELF_DESKTOP_TEXT_DIR"); } }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")]
        static extern bool ClientToScreen(IntPtr hwnd, ref PointAt point);
        [DllImport("dwmapi.dll")]
        static extern int DwmFlush();
        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)]
        static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sx, int sy, uint operation);

        internal static void Prepare(Window window) {
            if (!Enabled) return;
            var area = SystemParameters.WorkArea;
            window.Topmost = true;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Width = Math.Min(window.Width, area.Width - 24);
            window.Height = Math.Min(window.Height, area.Height - 24);
            window.Left = area.Left + 12;
            window.Top = area.Top + 12;
            window.ShowActivated = true;
        }

        internal static void Save(FrameworkElement target, string name, params FrameworkElement[] controls) {
            var hwnd = (PresentationSource.FromVisual(target) as HwndSource)?.Handle ?? IntPtr.Zero;
            NativeRect nativeBounds;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out nativeBounds))
                throw new InvalidOperationException("Desktop capture needs a visible native window: " + name);
            var dpi = GetDpiForWindow(hwnd);
            var visualDpi = VisualTreeHelper.GetDpi(target);
            if (dpi == 0 || Math.Abs(visualDpi.PixelsPerDip - dpi / 96.0) > 0.01)
                throw new InvalidOperationException("Native and WPF DPI disagree for " + name);
            var root = (PresentationSource.FromVisual(target).RootVisual as FrameworkElement);
            if (root == null) throw new InvalidOperationException("Desktop capture requires a WPF root");
            Point a = root.PointToScreen(new Point(0, 0));
            Point b = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
            var rootBounds = System.Drawing.Rectangle.FromLTRB((int)Math.Round(a.X), (int)Math.Round(a.Y),
                (int)Math.Round(b.X), (int)Math.Round(b.Y));
            // WPF's root can extend beyond the painted HWND client area with custom chrome.
            // Map both corners in the same per-monitor-aware coordinate space as PointToScreen.
            NativeRect client;
            if (!GetClientRect(hwnd, out client))
                throw new InvalidOperationException("Could not read the HWND client bounds: " + name);
            var topLeft = new PointAt(new Point(client.Left, client.Top));
            var bottomRight = new PointAt(new Point(client.Right, client.Bottom));
            if (!ClientToScreen(hwnd, ref topLeft) || !ClientToScreen(hwnd, ref bottomRight))
                throw new InvalidOperationException("Could not map the HWND client bounds: " + name);
            var clientBounds = System.Drawing.Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            var bounds = System.Drawing.Rectangle.Intersect(rootBounds, clientBounds);
            var monitor = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0 || !monitor.Contains(bounds))
                throw new InvalidOperationException("Desktop capture must fit one monitor: " + name + " " + bounds + " in " + monitor);

            // Verify a main-window client area isn't covered by a different app. Popup shadows may be click-through.
            var window = target as Window ?? Window.GetWindow(target);
            if (window != null && new WindowInteropHelper(window).Handle == hwnd) {
                // Custom chrome and rounded outer corners can resolve to a different HWND.
                // Sample inside the WPF client area rather than in resize/caption hit zones.
                foreach (var quadrant in new[] { 1, 2, 3 }) {
                    var pt = new PointAt(new Point(bounds.Left + (bounds.Width - 1) * quadrant / 4.0,
                        bounds.Top + (bounds.Height - 1) * quadrant / 4.0));
                    var hit = WindowFromPoint(pt);
                    if (hit != hwnd && GetAncestor(hit, 2) != hwnd)
                        throw new InvalidOperationException("FrameShelf client area is obscured: " + name +
                            " at " + pt.X + "," + pt.Y + "; expected " + hwnd + ", found " + hit);
                }
            }

            if (DwmFlush() != 0) throw new InvalidOperationException("Could not sync the Windows compositor");
            var folder = Directory.CreateDirectory(Folder).FullName;
            string stem = Path.Combine(folder, name + "-" + dpi + "dpi");
            using (var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap)) {
                    var screen = GetDC(IntPtr.Zero);
                    if (screen == IntPtr.Zero) throw new InvalidOperationException("Windows desktop is unavailable");
                    try {
                        var dest = graphics.GetHdc();
                        try {
                            const uint SourceCopyWithLayeredWindows = 0x40CC0020;
                            if (!BitBlt(dest, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SourceCopyWithLayeredWindows))
                                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        } finally { graphics.ReleaseHdc(dest); }
                    } finally { ReleaseDC(IntPtr.Zero, screen); }
                }
                bitmap.SetResolution(dpi, dpi);
                bitmap.Save(stem + ".png", System.Drawing.Imaging.ImageFormat.Png);
            }
            var windows = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string os;
            using (windows) os = windows == null ? Environment.OSVersion.ToString() :
                windows.GetValue("ProductName") + " build " + windows.GetValue("CurrentBuildNumber") + "." + windows.GetValue("UBR");
            var lines = new[] {
                "OS: " + os, "Commit: " + Environment.GetEnvironmentVariable("GITHUB_SHA"),
                "Theme: " + (Theme.HighContrast ? "high contrast" : Theme.Dark ? "dark" : "light"),
                "HWND: " + hwnd, "Native DPI: " + dpi,
                "Visual DPI: " + visualDpi.PixelsPerInchX + " x " + visualDpi.PixelsPerInchY,
                "Native HWND bounds: " + nativeBounds.Left + "," + nativeBounds.Top + " to " + nativeBounds.Right + "," + nativeBounds.Bottom,
                "WPF root screen pixels: " + rootBounds,
                "Native client screen pixels: " + clientBounds,
                "Captured screen pixels: " + bounds,
                "UI culture: " + CultureInfo.CurrentUICulture.Name,
                "Microsoft YaHei UI installed: " + Fonts.SystemFontFamilies.Any(f => f.Source.Equals("Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)
                    || f.FamilyNames.Values.Any(n => n.Equals("Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)))
            }.Concat(new[] { target }.Concat(controls).Select(x =>
                x.GetType().Name + " " + x.Name + ": lang=" + x.Language.IetfLanguageTag +
                " formatting=" + TextOptions.GetTextFormattingMode(x) + " rendering=" + TextOptions.GetTextRenderingMode(x) +
                (x is TextBlock ? " text=" + ((TextBlock)x).Text : x is TextBox ? " text=" + ((TextBox)x).Text : "")));
            File.WriteAllLines(stem + ".txt", lines);
            Console.WriteLine("Desktop text capture: " + name + " at " + dpi + " DPI " + bounds);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PointAt {
            public int X, Y;
            public PointAt(Point p) { X = (int)Math.Round(p.X); Y = (int)Math.Round(p.Y); }
        }
        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(PointAt p);
        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr window, uint flags);
    }
}
