using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace FrameShelf {
    internal static class Theme {
        internal const string Typeface = "Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI";
        public static bool Dark { get; private set; }

        public static Brush Brush(string key) { return (Brush)Application.Current.FindResource(key); }

        public static void Apply(bool? dark = null) {
            Dark = dark ?? Convert.ToInt32(Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) == 0;

            var resources = Application.Current.Resources;
            Set(resources, "Base", "#FAFAFC", "#111216");
            Set(resources, "Side", "#F1F2F5", "#1B1D22");
            Set(resources, "Surface", "#FFFFFF", "#1B1D22");
            Set(resources, "Ink", "#111216", "#FAFAFC");
            Set(resources, "Muted", "#5B626D", "#B8BDC7");
            Set(resources, "Edge", "#DBDFE6", "#373B45");
            Set(resources, "Well", "#E7EAF0", "#272A31");
            Set(resources, "Hover", "#E9EDF4", "#272A31");
            Set(resources, "Accent", "#2859B8", "#A9C5FF");
            Set(resources, "Tint", "#E6EEFE", "#263D64");
            Set(resources, "PrimaryHover", "#204995", "#C5D8FF");
            Set(resources, "OnAccent", "#FAFAFC", "#111216");
            Set(resources, "StatusInk", "#1C6C66", "#5ABDAC");
            Set(resources, "WarningInk", "#904310", "#FED3AF");
            Set(resources, "WarningSurface", "#FFE7CE", "#48200D");
            Set(resources, "ScrollTrack", "#F1F2F5", "#1B1D22");
            Set(resources, "ScrollThumb", "#B8BDC7", "#575E6E");
            Set(resources, "ScrollThumbHover", "#848995", "#848995");

            Set(resources, "FavoriteBadge", "#A44331", "#A44331");
            Set(resources, "ViewerGlass", "#D9272A31");
            Set(resources, "ViewerGlassEdge", "#A6757F92");
            Set(resources, "ViewerBase", "#111216");
            Set(resources, "ViewerSurface", "#1B1D22");
            Set(resources, "ViewerControl", "#272A31");
            Set(resources, "ViewerEdge", "#373B45");
            Set(resources, "ViewerHover", "#353A44");
            Set(resources, "ViewerInk", "#FAFAFC");
            Set(resources, "ViewerMuted", "#B8BDC7");
            Set(resources, "ViewerAccent", "#A9C5FF");
            Set(resources, "ViewerTint", "#263D64");

            resources[SystemColors.WindowBrushKey] = resources["Surface"];
            resources[SystemColors.WindowTextBrushKey] = resources["Ink"];
            resources[SystemColors.ControlBrushKey] = resources["Side"];
            resources[SystemColors.ControlTextBrushKey] = resources["Ink"];
            resources[SystemColors.MenuBrushKey] = resources["Surface"];
            resources[SystemColors.MenuTextBrushKey] = resources["Ink"];
            resources[SystemColors.HighlightBrushKey] = resources["Accent"];
            resources[SystemColors.HighlightTextBrushKey] = resources["OnAccent"];
        }

        static void Set(ResourceDictionary resources, string key, string light, string dark = null) {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark && dark != null ? dark : light));
            brush.Freeze();
            resources[key] = brush;
        }

        public static void Styles() {
            using (var markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(markup));
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void ApplyFrame(Window window, bool viewer = false) {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            const int ImmersiveDarkMode = 20, CaptionColor = 35, TextColor = 36;
            int dark = Dark || viewer ? 1 : 0;
            DwmSetWindowAttribute(handle, ImmersiveDarkMode, ref dark, sizeof(int));
            SetFrameColor(handle, CaptionColor, viewer ? "ViewerSurface" : "Side");
            SetFrameColor(handle, TextColor, viewer ? "ViewerInk" : "Ink");
        }

        static void SetFrameColor(IntPtr window, int attribute, string brush) {
            Color color = ((SolidColorBrush)Brush(brush)).Color;
            int colorRef = color.R | color.G << 8 | color.B << 16;
            DwmSetWindowAttribute(window, attribute, ref colorRef, sizeof(int));
        }

        public static void Nav(Button button, string glyph, string label, bool selected) {
            var row = new DockPanel();
            var icon = new TextBlock {
                Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0)
            };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock {
                Text = label, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
            });
            button.Style = (Style)Application.Current.FindResource("NavigationButton");
            button.SetValue(Selector.IsSelectedProperty, selected);
            AutomationProperties.SetName(button, label);
            button.Content = row;
            button.ToolTip = label;
        }
    }
}
