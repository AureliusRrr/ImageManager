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
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace FrameShelf {
    internal static class Theme {
        internal const string Typeface = "Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI";
        public static bool Dark { get; private set; }
        internal static bool HighContrast { get; private set; }

        static Theme() {
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler(StyleEditorMenu));
        }

        static void StyleEditorMenu(object sender, RoutedEventArgs e) {
            // WPF creates private subclasses for its text-editing menu and items.
            // Implicit styles only match exact types. Keep the native commands and IME items.
            var menu = (ContextMenu)sender;
            if (e.OriginalSource != menu || !(menu.PlacementTarget is TextBoxBase) ||
                menu.GetType() == typeof(ContextMenu) || menu.GetType().Assembly != typeof(ContextMenu).Assembly)
                return;

            if (menu.Style == null && Application.Current.TryFindResource(typeof(ContextMenu)) is Style menuStyle)
                menu.Style = menuStyle;
            if (!(Application.Current.TryFindResource(typeof(MenuItem)) is Style itemStyle)) return;
            foreach (var control in menu.Items) {
                var item = control as MenuItem;
                if (item != null && item.GetType() != typeof(MenuItem) && item.GetType().Assembly == typeof(MenuItem).Assembly)
                    item.Style = itemStyle;
            }
        }

        internal static void SetHeadingText(TextBlock title) {
            // Large text favors smooth contours instead of RGB subpixel fringing.
            title.FontFamily = new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI, Segoe UI");
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(title, TextRenderingMode.Grayscale);
        }

        public static Brush Brush(string key) { return (Brush)Application.Current.FindResource(key); }

        public static void Apply(bool? dark = null, bool? highContrast = null) {
            HighContrast = highContrast ?? SystemParameters.HighContrast;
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

            // A near-opaque surface keeps labels legible over bright or busy images.
            Set(resources, "MenuGlass", "#FAFFFFFF", "#FA25272D");
            Set(resources, "MenuEdge", "#CBD3DF", "#555B68");
            Set(resources, "MenuDivider", "#DFE4EB", "#40454F");
            Set(resources, "MenuInk", "#151821", "#FAFAFC");
            Set(resources, "MenuMuted", "#586273", "#B8BDC7");
            Set(resources, "MenuDisabled", "#677184", "#929BAB");
            Set(resources, "MenuHighlight", "#E6EEFE", "#39465D");
            Set(resources, "MenuHighlightInk", "#172D55", "#FAFAFC");
            var menuShadow = new DropShadowEffect {
                Color = Colors.Black, BlurRadius = 9, ShadowDepth = 2,
                Direction = 270, Opacity = HighContrast || !SystemParameters.DropShadow ? 0 : Dark ? .38 : .19
            };
            menuShadow.Freeze();
            resources["MenuShadow"] = menuShadow;

            Set(resources, "FavoriteBadge", "#A44331");
            Set(resources, "FavoriteBadgeInk", "#FAFAFC");
            resources["ViewerScrollTrackColor"] = Color.FromRgb(27,29,34);
            resources["ViewerScrollThumbColor"] = Color.FromRgb(87,94,110);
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

            if (HighContrast) {
                // Use the actual user-selected contrast scheme, not a dark theme look-alike.
                UseSystemBrush(resources, SystemColors.WindowBrush, "Base", "Side", "Surface", "Well", "Tint", "WarningSurface",
                    "ScrollTrack", "ViewerBase", "ViewerSurface", "ViewerControl", "ViewerTint", "ViewerGlass");
                UseSystemBrush(resources, SystemColors.WindowTextBrush, "Ink", "Muted", "Edge", "ScrollThumb", "ViewerInk",
                    "ViewerMuted", "ViewerEdge", "ViewerGlassEdge", "StatusInk", "WarningInk");
                UseSystemBrush(resources, SystemColors.ControlBrush, "Hover", "ViewerHover");
                UseSystemBrush(resources, SystemColors.HighlightBrush, "Accent", "PrimaryHover", "ViewerAccent", "ScrollThumbHover", "FavoriteBadge");
                UseSystemBrush(resources, SystemColors.HighlightTextBrush, "OnAccent", "FavoriteBadgeInk");
                UseSystemBrush(resources, SystemColors.MenuBrush, "MenuGlass");
                UseSystemBrush(resources, SystemColors.MenuTextBrush, "MenuInk", "MenuMuted", "MenuEdge", "MenuDivider");
                UseSystemBrush(resources, SystemColors.GrayTextBrush, "MenuDisabled");
                UseSystemBrush(resources, SystemColors.HighlightBrush, "MenuHighlight");
                UseSystemBrush(resources, SystemColors.HighlightTextBrush, "MenuHighlightInk");
                resources["ViewerScrollTrackColor"] = SystemColors.WindowColor;
                resources["ViewerScrollThumbColor"] = SystemColors.WindowTextColor;
            }

            resources[SystemColors.WindowBrushKey] = resources["Surface"];
            resources[SystemColors.WindowTextBrushKey] = resources["Ink"];
            resources[SystemColors.ControlBrushKey] = resources["Side"];
            resources[SystemColors.ControlTextBrushKey] = resources["Ink"];
            resources[SystemColors.MenuBrushKey] = resources["Surface"];
            resources[SystemColors.MenuTextBrushKey] = resources["Ink"];
            resources[SystemColors.HighlightBrushKey] = resources["Accent"];
            resources[SystemColors.HighlightTextBrushKey] = resources["OnAccent"];
        }

        static void UseSystemBrush(ResourceDictionary resources, Brush brush, params string[] keys) {
            foreach (string key in keys) resources[key] = brush;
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
            int dark = !HighContrast && (Dark || viewer) ? 1 : 0;
            DwmSetWindowAttribute(handle, ImmersiveDarkMode, ref dark, sizeof(int));
            if (HighContrast) {
                int defaultColor = -1; // DWMWA_COLOR_DEFAULT: return title-bar colors to Windows.
                DwmSetWindowAttribute(handle, CaptionColor, ref defaultColor, sizeof(int));
                DwmSetWindowAttribute(handle, TextColor, ref defaultColor, sizeof(int));
                return;
            }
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
