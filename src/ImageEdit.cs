using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace FrameShelf {
    // Edits are pixel transforms on independent copies. A source is never opened for writing.
    internal sealed class ImageEditCopy {
        internal const long MaxPixels = 64L * 1024 * 1024;
        readonly string source;
        readonly Size expected;
        readonly long length;
        readonly DateTime stamp;
        internal static readonly Matrix RotateLeft = new Matrix(0, -1, 1, 0, 0, 0);
        internal static readonly Matrix RotateRight = new Matrix(0, 1, -1, 0, 0, 0);
        internal static readonly Matrix FlipHorizontal = new Matrix(-1, 0, 0, 1, 0, 0);
        internal static readonly Matrix FlipVertical = new Matrix(1, 0, 0, -1, 0, 0);
        internal string SourcePath => source;
        internal Size ExpectedSize => expected;

        internal static bool CanEdit(Size size) {
            return size.Width > 0 && size.Height > 0 && size.Width * size.Height <= MaxPixels;
        }

        internal ImageEditCopy(string path, Size expected) {
            if (!CanEdit(expected)) throw new IOException("图片太大，暂不支持编辑。");
            source = Path.GetFullPath(path);
            this.expected = expected;
            var info = new FileInfo(source);
            if (!info.Exists) throw new FileNotFoundException("找不到原文件。", source);
            length = info.Length;
            stamp = info.LastWriteTimeUtc;
        }

        void CheckSource() {
            var f = new FileInfo(source);
            if (!f.Exists || f.Length != length || f.LastWriteTimeUtc != stamp)
                throw new IOException("原图已变化，请重新打开图片后编辑。");
        }

        internal static BitmapSource Transform(BitmapSource bitmap, Matrix matrix) {
            if (matrix.IsIdentity) return bitmap;
            var result = new TransformedBitmap(bitmap, new MatrixTransform(matrix));
            result.Freeze();
            return result;
        }

        internal Size ResultSize(Matrix matrix) {
            return matrix.M11 == 0 ? new Size(expected.Height, expected.Width) : expected;
        }

        internal string SuggestedPath() {
            string dir = Path.GetDirectoryName(source);
            string title = Path.GetFileNameWithoutExtension(source) + "-编辑";
            string path = Path.Combine(dir, title + ".png");
            int index = 2;
            while (File.Exists(path) || Directory.Exists(path))
                path = Path.Combine(dir, title + "-" + index++ + ".png");
            return path;
        }

        internal void WritePng(string destination, Matrix matrix) {
            CheckSource();
            string target = Path.GetFullPath(destination);
            if (!Path.GetExtension(target).Equals(".png", StringComparison.OrdinalIgnoreCase))
                throw new IOException("请使用 PNG 扩展名另存编辑副本。");
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase) ||
                File.Exists(target) || Directory.Exists(target))
                throw new IOException("不会覆盖原图或已有文件，请选择一个新的文件名。");

            Size size;
            var bitmap = Imaging.Decode(source, 0, out size);
            if (size != expected || !CanEdit(size)) throw new IOException("原图尺寸已变化，请重新打开图片后编辑。");
            var edited = Transform(bitmap, matrix);
            var encoder = new PngBitmapEncoder();
            // Render the already oriented pixels. The edited PNG is not the original container.
            encoder.Frames.Add(BitmapFrame.Create(edited, null, null, null));
            string temp = Path.Combine(Path.GetDirectoryName(target), ".frameshelf-edit-" + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    encoder.Save(file);
                CheckSource();
                // File.Move on .NET Framework never overwrites, even if a destination
                // appeared after the picker closed. The temp file lives on the same volume.
                File.Move(temp, target);
            } finally {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal sealed partial class MainWindow {
        void RevealCurrent() {
            if (Current != null) RevealFile(Current);
        }

        void EditCurrent() {
            var photo = Current;
            var bitmap = full.Source as BitmapSource;
            if (photo == null || photo.Missing || bitmap == null || !ImageEditCopy.CanEdit(originalPixelSize)) return;
            var edit = new ImageEditCopy(photo.FilePath, originalPixelSize);
            var window = new ImageEditWindow(this, edit, bitmap, pickEditedCopy, revealPath);
            window.ShowDialog();
            stage.Focus();
        }
    }

    internal sealed class ImageEditWindow : Window {
        readonly ImageEditCopy copy;
        readonly BitmapSource originalPreview;
        readonly Func<Window, string, string> pickPath;
        readonly Action<string> reveal;
        readonly Stack<Matrix> undo = new Stack<Matrix>();
        Matrix transform = Matrix.Identity;
        bool saving, showingOriginal;
        string savedPath;
        readonly TextBlock dimensions = new TextBlock(), status = new TextBlock();
        readonly StackPanel tools = new StackPanel { Orientation = Orientation.Horizontal };
        internal readonly Image Preview = new Image { Stretch = Stretch.Uniform };
        internal readonly Button RotateLeftButton, RotateRightButton, FlipHorizontalButton, FlipVerticalButton,
            UndoButton, ResetButton, CompareButton, SaveButton, CloseButton, RevealButton;
        internal Matrix EditTransform => transform;

        internal ImageEditWindow(Window owner, ImageEditCopy copy, BitmapSource preview,
            Func<Window, string, string> pickPath, Action<string> reveal) {
            this.copy = copy;
            this.reveal = reveal;
            this.originalPreview = preview;
            this.pickPath = pickPath ?? ChoosePng;
            Owner = owner; Title = "编辑图片 · 帧集"; ShowInTaskbar = false;
            Width = Math.Min(1000, Math.Max(640, owner.ActualWidth - 40));
            Height = Math.Min(720, Math.Max(450, owner.ActualHeight - 35));
            MinWidth = 600; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            SourceInitialized += (s,e) => Theme.ApplyFrame(this, true);
            SetResourceReference(BackgroundProperty, "ViewerBase");
            SetResourceReference(ForegroundProperty, "ViewerInk");
            FontFamily = new FontFamily(Theme.Typeface); FontSize = 14;
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var surface = new Border { Padding = new Thickness(18), Child = layout };
            surface.SetResourceReference(Border.BackgroundProperty, "ViewerBase");
            surface.Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            TextOptions.SetTextRenderingMode(surface, TextRenderingMode.Grayscale);
            Content = surface;

            var header = new StackPanel { Margin = new Thickness(0,0,0,14) };
            var title = new TextBlock { Text = "编辑图片", FontSize = 25, FontWeight = FontWeights.SemiBold };
            Theme.SetHeadingText(title); header.Children.Add(title);
            var subtitle = new TextBlock { Text = Path.GetFileName(copy.SourcePath),
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = copy.SourcePath, Margin = new Thickness(0,4,0,10) };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "ViewerMuted"); header.Children.Add(subtitle);
            RotateLeftButton = Tool("向左旋转", () => Change(ImageEditCopy.RotateLeft));
            RotateRightButton = Tool("向右旋转", () => Change(ImageEditCopy.RotateRight));
            FlipHorizontalButton = Tool("水平翻转", () => Change(ImageEditCopy.FlipHorizontal));
            FlipVerticalButton = Tool("垂直翻转", () => Change(ImageEditCopy.FlipVertical));
            UndoButton = Tool("撤销", Undo);
            ResetButton = Tool("重置", Reset);
            CompareButton = Tool("查看原图", () => {
                showingOriginal = !showingOriginal;
                DisplayPreview();
            });
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tools, Focusable = false };
            header.Children.Add(scroll); layout.Children.Add(header);

            var canvas = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                Padding = new Thickness(8), Child = Preview, ClipToBounds = true };
            canvas.SetResourceReference(Border.BackgroundProperty, "ViewerSurface");
            canvas.SetResourceReference(Border.BorderBrushProperty, "ViewerEdge");
            Grid.SetRow(canvas, 1); layout.Children.Add(canvas);

            var footer = new StackPanel { Margin = new Thickness(0,12,0,0) };
            dimensions.FontSize = 13;
            dimensions.SetResourceReference(TextBlock.ForegroundProperty, "ViewerMuted");
            footer.Children.Add(dimensions);
            status.TextWrapping = TextWrapping.Wrap; status.FontSize = 13; status.Margin = new Thickness(0,4,0,8);
            status.SetResourceReference(TextBlock.ForegroundProperty, "ViewerMuted");
            footer.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            RevealButton = Button("打开副本所在目录", () => {
                if (savedPath == null) return;
                try { reveal(savedPath); } catch (Exception e) { status.Text = e.Message; }
            }); RevealButton.IsEnabled = false;
            CloseButton = Button("关闭编辑", () => Close());
            SaveButton = Button("另存为 PNG", () => { _ = Save(); });
            SaveButton.SetResourceReference(StyleProperty, "PrimaryButton");
            actions.Children.Add(RevealButton); actions.Children.Add(CloseButton); actions.Children.Add(SaveButton);
            footer.Children.Add(actions); Grid.SetRow(footer,2); layout.Children.Add(footer);
            UpdatePreview();
            Loaded += (s,e) => RotateRightButton.Focus();
            Closing += (s,e) => { if (saving) e.Cancel = true; };
            PreviewKeyDown += (s,e) => {
                if (saving) return;
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && UndoButton.IsEnabled) { Undo(); e.Handled = true; }
                else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && SaveButton.IsEnabled) { _ = Save(); e.Handled = true; }
            };
        }

        Button Button(string title, Action action) {
            var button = new Button { Content = title, Margin = new Thickness(0,0,7,0), MinHeight = 36 };
            button.SetResourceReference(StyleProperty, "ViewerButton");
            AutomationProperties.SetName(button,title);
            button.Click += (s,e) => action();
            return button;
        }
        Button Tool(string title, Action action) {
            var b = Button(title, action); tools.Children.Add(b); return b;
        }
        void Change(Matrix op) {
            if (saving) return;
            undo.Push(transform); transform.Append(op); UpdatePreview();
        }
        void Undo() {
            if (saving || undo.Count == 0) return;
            transform = undo.Pop(); UpdatePreview();
        }
        void Reset() {
            if (saving) return;
            transform = Matrix.Identity; undo.Clear(); UpdatePreview();
        }
        void UpdatePreview() {
            showingOriginal = false; DisplayPreview();
            var size = copy.ResultSize(transform);
            dimensions.Text = "输出尺寸  " + (int)size.Width + " × " + (int)size.Height + " 像素";
            status.Text = "仅编辑副本，原文件和 ComfyUI 工作流信息保持不变。新 PNG 不保留全部原始元数据；动图仅输出当前静态画面。";
            UpdateButtons();
        }
        void DisplayPreview() {
            Preview.Source = showingOriginal ? originalPreview : ImageEditCopy.Transform(originalPreview, transform);
            CompareButton.Content = showingOriginal ? "查看编辑结果" : "查看原图";
            AutomationProperties.SetName(CompareButton, (string)CompareButton.Content);
        }

        void UpdateButtons() {
            RotateLeftButton.IsEnabled = RotateRightButton.IsEnabled = FlipHorizontalButton.IsEnabled =
                FlipVerticalButton.IsEnabled = !saving;
            UndoButton.IsEnabled = !saving && undo.Count > 0;
            ResetButton.IsEnabled = !saving && !transform.IsIdentity;
            CompareButton.IsEnabled = !saving && !transform.IsIdentity;
            SaveButton.IsEnabled = !saving && !transform.IsIdentity;
            CloseButton.IsEnabled = !saving;
            RevealButton.IsEnabled = !saving && savedPath != null;
        }
        async Task Save() {
            if (saving || transform.IsIdentity) return;
            try {
                string path = pickPath(this, copy.SuggestedPath());
                if (string.IsNullOrEmpty(path)) return;
                saving = true; UpdateButtons();
                var matrix = transform;
                status.Text = "正在按原始像素尺寸导出 PNG…";
                await Task.Run(() => copy.WritePng(path,matrix));
                savedPath = path;
                status.Text = "已另存为新文件：" + path;
            } catch (Exception e) {
                status.Text = "未保存 · " + e.Message;
            } finally { saving = false; UpdateButtons(); }
        }
        static string ChoosePng(Window owner, string suggested) {
            var dialog = new SaveFileDialog {
                Title = "另存编辑副本", Filter = "PNG 图片|*.png", AddExtension = true, DefaultExt = ".png",
                InitialDirectory = Path.GetDirectoryName(suggested), FileName = Path.GetFileName(suggested),
                CheckPathExists = true, OverwritePrompt = false
            };
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }
    }
}
