using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace FrameShelf {
    internal static class Theme {
        public static Brush Brush(string key){return (Brush)Application.Current.FindResource(key);}
        static SolidColorBrush ColorBrush(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
        public static void Apply(){
            bool dark=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;
            var r=Application.Current.Resources;
            var keys=new[]{"Base","Surface","Side","Ink","Muted","Accent","Tint","Edge","Well","Hover"};
            var palette=dark?new[]{"#1C2022","#272C2F","#222628","#F1F2EC","#ACB4B2","#67BFA7","#253F38","#3B4344","#141819","#323B3B"}:
                new[]{"#FAFBF8","#FFFFFF","#F1F4EE","#22302C","#5B6963","#216C59","#DDEEE5","#D7DFD8","#E9EEE8","#E7EDE7"};
            for(int i=0;i<keys.Length;i++)r[keys[i]]=ColorBrush(palette[i]);
            r[SystemColors.WindowBrushKey]=r["Surface"];r[SystemColors.WindowTextBrushKey]=r["Ink"];r[SystemColors.ControlBrushKey]=r["Side"];
            r[SystemColors.MenuBrushKey]=r["Surface"];r[SystemColors.MenuTextBrushKey]=r["Ink"];r[SystemColors.ControlTextBrushKey]=r["Ink"];
            r[SystemColors.HighlightBrushKey]=r["Accent"];r[SystemColors.HighlightTextBrushKey]=dark?ColorBrush("#102A21"):Brushes.White;
        }
        public static void Styles(){
            string xaml=@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
              <Style TargetType='Button'><Setter Property='FontFamily' Value='Microsoft YaHei UI'/><Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='{DynamicResource Ink}'/><Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='Padding' Value='11,7'/><Setter Property='Cursor' Value='Hand'/>
              <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' BorderThickness='1' BorderBrush='{DynamicResource Edge}' CornerRadius='6' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border>
              <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.48'/></Trigger></ControlTemplate.Triggers>
              </ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>";
            Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml));
        }
        public static void Nav(Button b,string glyph,string label,bool selected) {
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=16,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});
            row.Children.Add(new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis});
            b.Content=row;b.ToolTip=label;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.SetResourceReference(Control.BackgroundProperty,selected?"Tint":"Side");b.SetResourceReference(Control.ForegroundProperty,selected?"Accent":"Ink");
        }
    }
}
