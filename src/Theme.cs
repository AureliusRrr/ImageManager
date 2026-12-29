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
            // Keep the canvas neutral so the photographs carry the color.
            Set(resources, "Base", "#FFFFFF", "#1C1C1C");
            Set(resources, "Side", "#F3F5F8", "#15191F");
            Set(resources, "Surface", "#FFFFFF", "#292929");
            Set(resources, "Ink", "#202020", "#F2F2F2");
            Set(resources, "Muted", "#676767", "#ACACAC");
            Set(resources, "Edge", "#E7E7E7", "#363636");
            Set(resources, "Well", "#F3F3F3", "#262626");
            Set(resources, "Hover", "#ECECEC", "#303030");
            Set(resources, "Accent", "#275995", "#B3CEF8");
            Set(resources, "Tint", "#E0EBFA", "#2E3A4B");
            Set(resources, "PrimaryHover", "#204B80", "#D0E1FA");
            Set(resources, "OnAccent", "#FFFFFF", "#111D30");
            Set(resources, "Focus", "#1666C5", "#87B8FF");
            Set(resources, "StatusInk", "#156956", "#7CD9BE");
            Set(resources, "WarningInk", "#A23720", "#FFBD9F");
            Set(resources, "WarningSurface", "#FCEDE7", "#46271E");
            Set(resources, "ScrollTrack", "#00FFFFFF", "#00000000");
            Set(resources, "ScrollThumb", "#C9C9C9", "#505050");
            Set(resources, "ScrollThumbHover", "#868686", "#828282");
            // A near-opaque surface keeps labels legible over bright or busy images.
            Set(resources, "MenuGlass", "#FFFFFF", "#292929");
            Set(resources, "MenuEdge", "#DEDEDE", "#434343");
            Set(resources, "MenuDivider", "#ECECEC", "#404040");
            Set(resources, "MenuInk", "#202020", "#F2F2F2");
            Set(resources, "MenuMuted", "#616161", "#B8B8B8");
            Set(resources, "MenuDisabled", "#767676", "#999999");
            Set(resources, "MenuHighlight", "#F1F1F1", "#3A3A3A");
            Set(resources, "MenuHighlightInk", "#151515", "#FFFFFF");
            var menuShadow = new DropShadowEffect {
                Color = Colors.Black, BlurRadius = 9, ShadowDepth = 2,
                Direction = 270, Opacity = HighContrast || !SystemParameters.DropShadow ? 0 : Dark ? .38 : .19
            };
            menuShadow.Freeze();
            resources["MenuShadow"] = menuShadow;

            Set(resources, "FavoriteBadge", "#F5FFFFFF");
            Set(resources, "FavoriteBadgeInk", "#DD405C");
            Set(resources, "Overlay", "#B0202020");
            Set(resources, "OverlayInk", "#FFFFFF");
            resources["ViewerScrollTrackColor"] = Colors.Transparent;
            resources["ViewerScrollThumbColor"] = Color.FromRgb(76,76,76);
            Set(resources, "ViewerGlass", "#B8262626");
            Set(resources, "ViewerGlassEdge", "#44FFFFFF");
            Set(resources, "ViewerBase", "#101010");
            Set(resources, "ViewerSurface", "#191919");
            Set(resources, "ViewerControl", "#292929");
            Set(resources, "ViewerEdge", "#383838");
            Set(resources, "ViewerHover", "#404040");
            Set(resources, "ViewerInk", "#F5F5F5");
            Set(resources, "ViewerMuted", "#B0B0B0");
            Set(resources, "ViewerAccent", "#B3CEF8");
            Set(resources, "ViewerTint", "#464646");
            if (HighContrast) {
                // Use the actual user-selected contrast scheme, not a dark theme look-alike.
                UseSystemBrush(resources, SystemColors.WindowBrush, "Base", "Side", "Surface", "Well", "Tint", "WarningSurface",
                    "ScrollTrack", "ViewerBase", "ViewerSurface", "ViewerControl", "ViewerTint", "ViewerGlass");
                UseSystemBrush(resources, SystemColors.WindowTextBrush, "Ink", "Muted", "Edge", "ScrollThumb", "ViewerInk",
                    "ViewerMuted", "ViewerEdge", "ViewerGlassEdge", "StatusInk", "WarningInk");
                UseSystemBrush(resources, SystemColors.ControlBrush, "Hover", "ViewerHover");
                UseSystemBrush(resources, SystemColors.HighlightBrush, "Accent", "PrimaryHover", "ViewerAccent", "ScrollThumbHover", "FavoriteBadge", "Focus", "Overlay");
                UseSystemBrush(resources, SystemColors.HighlightTextBrush, "OnAccent", "FavoriteBadgeInk", "OverlayInk");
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

        // Icons share a 20-unit drawing grid with the toolbar, including on machines
        // that do not have the newer Windows symbol fonts installed.
        internal const string Clock = "M10,2 A8,8 0 1 1 9.99,2 M10,5.3 V10 L13,12";
        internal const string Heart = "M10,17 C8,15.5 2,11.2 2,6.9 C2,2.3 7.4,1.1 10,5 C12.6,1.1 18,2.3 18,6.9 C18,11.2 12,15.5 10,17Z";
        internal const string Folder = "M2,5 Q2,3 4,3 H8 L10.5,5.5 H16 Q18,5.5 18,7.5 V14.5 Q18,16.5 16,16.5 H4 Q2,16.5 2,14.5Z M2,8 H18";
        internal const string Album = "M4,6 Q4,4 6,4 H15 Q17,4 17,6 V15 Q17,17 15,17 H6 Q4,17 4,15Z M7,1.5 H14 M4,13 L8,9 L11,12 L13,10 L17,14 M13,7.5 h.3";
        internal const string Photo = "M2,5 Q2,3 4,3 H16 Q18,3 18,5 V15 Q18,17 16,17 H4 Q2,17 2,15Z M2,13 L7,8 L13,14 M11,12 L14,9 L18,13 M13,6.5 h.3";
        internal const string Gear = "M8,2 L8.5,1.5 H11.5 L12.2,3.6 L14,4.5 L16.1,4.2 L17.9,7.2 L16.4,9 V11 L17.9,12.8 L16.1,15.8 L14,15.5 L12.2,16.4 L11.5,18.5 H8.5 L7.8,16.4 L6,15.5 L3.9,15.8 L2.1,12.8 L3.6,11 V9 L2.1,7.2 L3.9,4.2 L6,4.5 L7.8,3.6 Z M10,6.9 A3.1,3.1 0 1 1 9.99,6.9";
        internal const string Back = "M17,10 H3 M9,4 L3,10 L9,16";
        internal static FrameworkElement Icon(string geometry) {
            var canvas = new Canvas { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
            var path = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(geometry), StrokeThickness = 1.55,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            };
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding {
                Path = new PropertyPath(TextBlock.ForegroundProperty), Source = canvas
            });
            canvas.Children.Add(path);
            return canvas;
        }

        sealed class NavContent : Grid {
            internal readonly FrameworkElement Symbol;
            internal readonly TextBlock Label = new TextBlock { FontSize=13.5, TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center };
            internal readonly TextBlock Suffix = new TextBlock { FontSize=11, VerticalAlignment=VerticalAlignment.Center };
            internal readonly Border Badge;
            internal readonly string Glyph;
            internal bool Utility;
            internal NavContent(string glyph) {
                Glyph=glyph;
                ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
                ColumnDefinitions.Add(new ColumnDefinition());
                ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
                Symbol=Icon(glyph); Symbol.Margin=new Thickness(0,0,7,0);
                Children.Add(Symbol); SetColumn(Label,1); Children.Add(Label);
                Suffix.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                Badge=new Border { CornerRadius=new CornerRadius(6), Margin=new Thickness(3,0,0,0), Padding=new Thickness(4,1,4,1), Child=Suffix };
                Badge.SetResourceReference(Border.BackgroundProperty,"Well");
                SetColumn(Badge,2); Children.Add(Badge);
            }
            internal void Compact(bool compact) {
                HorizontalAlignment=compact || Utility?HorizontalAlignment.Center:HorizontalAlignment.Stretch;
                Symbol.Margin=compact?new Thickness(0):new Thickness(0,0,7,0);
                Label.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
                Badge.Visibility=compact || string.IsNullOrEmpty(Suffix.Text)?Visibility.Collapsed:Visibility.Visible;
            }
        }
        internal static void PresentNavLabels(Button button) {
            if(!(button.Content is NavContent content))return;
            Motion.Reposition(content.Label,-6);
            if(content.Badge.Visibility==Visibility.Visible) Motion.Reposition(content.Badge,-4);
        }
        internal static void SetNavCompact(Button button,bool compact) { if(button.Content is NavContent content) content.Compact(compact); }
        internal static void SidebarTool(Button button,string glyph,string caption,string name,string shortcut=null) {
            Nav(button,glyph,caption,false);
            ((NavContent)button.Content).Utility=true;
            button.Style=(Style)Application.Current.FindResource("SidebarTool");
            AutomationProperties.SetName(button,name);
            button.ToolTip=shortcut==null?name:name+" ("+shortcut+")";
            if(shortcut!=null) AutomationProperties.SetAcceleratorKey(button,shortcut);
        }
        public static void Nav(Button button, string glyph, string label, bool selected, string suffix = null, bool slide = false) {
            var content=button.Content as NavContent;
            if(content==null || content.Glyph!=glyph) { content=new NavContent(glyph);button.Content=content; }
            content.Label.Text=label;
            content.Label.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            content.Suffix.Text=suffix??"";
            content.Compact(false);
            var style=(Style)Application.Current.FindResource(slide?"SlidingNavigationButton":"NavigationButton");
            if(!ReferenceEquals(button.Style,style)) button.Style=style;
            button.SetValue(Selector.IsSelectedProperty,selected);
            AutomationProperties.SetName(button,label);
            button.ToolTip=label;
        }
    }
}
