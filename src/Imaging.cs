using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;

namespace FrameShelf {
    internal static class Imaging {
        static readonly SemaphoreSlim workers=new SemaphoreSlim(3);
        public static BitmapSource Decode(string path, int maxEdge) {
            Size unused;
            return Decode(path, maxEdge, out unused);
        }

        internal static BitmapSource Decode(string path, int maxEdge, out Size originalSize) {
            if (!string.Equals(Path.GetExtension(path), ".webp", StringComparison.OrdinalIgnoreCase))
                return DecodeWithWindows(path, maxEdge, out originalSize);
            try { return DecodeWithWindows(path, maxEdge, out originalSize); }
            catch (NotSupportedException) { return WebpFallback.Decode(path, maxEdge, out originalSize); }
        }

        static BitmapSource DecodeWithWindows(string path, int maxEdge, out Size originalSize) {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                bool jpeg = IsJpeg(path);
                ushort orientation = 1;
                int originalWidth = 0, originalHeight = 0;
                if (maxEdge > 0 || jpeg) {
                    var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand).Frames[0];
                    originalWidth = frame.PixelWidth;
                    originalHeight = frame.PixelHeight;
                    if (maxEdge > 0) {
                        if (originalWidth >= originalHeight && originalWidth > maxEdge) img.DecodePixelWidth = maxEdge;
                        if (originalHeight > originalWidth && originalHeight > maxEdge) img.DecodePixelHeight = maxEdge;
                    }
                    if (jpeg) orientation = JpegOrientation(frame);
                    stream.Position = 0;
                }
                img.StreamSource = stream;
                img.EndInit();
                img.Freeze();
                if (originalWidth == 0) { originalWidth = img.PixelWidth; originalHeight = img.PixelHeight; }
                originalSize = orientation >= 5 && orientation <= 8
                    ? new Size(originalHeight, originalWidth) : new Size(originalWidth, originalHeight);
                return OrientJpeg(img, orientation);
            }
        }

        static bool IsJpeg(string path) {
            string ext = Path.GetExtension(path);
            return ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
        }

        static ushort JpegOrientation(BitmapFrame frame) {
            try {
                var metadata = frame.Metadata as BitmapMetadata;
                if (metadata?.GetQuery("/app1/ifd/{ushort=274}") is ushort value) return value;
            } catch (NotSupportedException) { }
              catch (ArgumentException) { }
              catch (FileFormatException) { }
              catch (System.Runtime.InteropServices.COMException) { }
            return 1;
        }

        static BitmapSource OrientJpeg(BitmapSource source, ushort orientation) {
            Matrix matrix;
            switch (orientation) {
                case 2: matrix = new Matrix(-1, 0, 0, 1, 0, 0); break;
                case 3: matrix = new Matrix(-1, 0, 0, -1, 0, 0); break;
                case 4: matrix = new Matrix(1, 0, 0, -1, 0, 0); break;
                case 5: matrix = new Matrix(0, 1, 1, 0, 0, 0); break;
                case 6: matrix = new Matrix(0, 1, -1, 0, 0, 0); break;
                case 7: matrix = new Matrix(0, -1, -1, 0, 0, 0); break;
                case 8: matrix = new Matrix(0, -1, 1, 0, 0, 0); break;
                default: return source;
            }
            var rotated = new TransformedBitmap(source, new MatrixTransform(matrix));
            rotated.Freeze();
            return rotated;
        }

        static BitmapSource ReadCachedThumbnail(string path) {
            try { return File.Exists(path) ? Decode(path, 320) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (FileFormatException) { return null; }
        }

        static BitmapSource Thumbnail(Photo photo, string cacheRoot, CancellationToken token) {
            if (photo.Id == null || string.IsNullOrEmpty(cacheRoot)) return Decode(photo.FilePath, 320);

            // A miss must not enumerate the entire thumbnail cache for a large library.
            string directory = Path.Combine(cacheRoot, photo.Id);
            string stamp = photo.Stamp.ToString(CultureInfo.InvariantCulture);
            string size = photo.Size.ToString(CultureInfo.InvariantCulture);
            string former = Path.Combine(directory, stamp + "-" + size + ".png");
            string cache = IsJpeg(photo.FilePath) ? Path.Combine(directory, stamp + "-" + size + "-exif.png") : former;
            var cached = ReadCachedThumbnail(cache);
            if (cached != null) return cached;
            // The legacy name does not include size. Use it only to preserve previews
            // of missing originals; available originals upgrade once on demand.
            if (photo.Missing) return ReadCachedThumbnail(former) ??
                ReadCachedThumbnail(Path.Combine(cacheRoot, photo.Id + "-" + stamp + ".png"));

            token.ThrowIfCancellationRequested();
            BitmapSource decoded = Decode(photo.FilePath, 320);
            token.ThrowIfCancellationRequested();
            string temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                Directory.CreateDirectory(directory);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(decoded));
                using (var stream = File.Create(temp)) encoder.Save(stream);
                token.ThrowIfCancellationRequested();
                if (File.Exists(cache)) File.Replace(temp, cache, null);
                else File.Move(temp, cache);

                // A newer decode can complete before an older one. Never delete a
                // later version while saving the thumbnail of an older snapshot.
                foreach (string previous in Directory.EnumerateFiles(directory, "*.png")) {
                    if (string.Equals(previous, cache, StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileNameWithoutExtension(previous);
                    int separator = name.IndexOf('-');
                    long previousStamp;
                    if (separator > 0 && long.TryParse(name.Substring(0, separator), NumberStyles.None,
                        CultureInfo.InvariantCulture, out previousStamp) && previousStamp < photo.Stamp)
                        File.Delete(previous);
                }
                if (cache != former) File.Delete(former);
                File.Delete(Path.Combine(cacheRoot, photo.Id + "-" + stamp + ".png"));
            } catch (IOException) { }
              catch (UnauthorizedAccessException) { }
            finally {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return decoded;
        }

        public static async Task<BitmapSource> LoadThumbnail(Photo photo, string cacheRoot, CancellationToken token) {
            await workers.WaitAsync(token).ConfigureAwait(false);
            try { return await Task.Run(() => Thumbnail(photo, cacheRoot, token), token).ConfigureAwait(false); }
            finally { workers.Release(); }
        }
    }
    public sealed class Thumb : Image {
        internal static readonly DependencyProperty ThumbnailCacheProperty = DependencyProperty.RegisterAttached(
            "ThumbnailCache", typeof(ThumbnailCache), typeof(Thumb),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        CancellationTokenSource loading;
        public Thumb() {
            Loaded += (s, e) => Load();
            DataContextChanged += (s, e) => Load();
            Unloaded += (s, e) => Stop();
        }

        void Stop() {
            loading?.Cancel();
            loading = null;
            Source = null;
            ClearValue(ToolTipProperty);
        }

        async void Load() {
            Stop();
            var photo = DataContext as Photo;
            if (!IsLoaded || photo == null) return;
            var cancel = new CancellationTokenSource();
            loading = cancel;
            try {
                var cache = (ThumbnailCache)GetValue(ThumbnailCacheProperty);
                var image = cache == null ? await Imaging.LoadThumbnail(photo, null, cancel.Token)
                    : await cache.Load(photo, cancel.Token);
                if (!cancel.IsCancellationRequested) Source = image;
            } catch (OperationCanceledException) { }
            catch (Exception) {
                if (!cancel.IsCancellationRequested) ToolTip = "预览不可用 · " + photo.Name;
            }
            finally {
                if (loading == cancel) loading = null;
                cancel.Dispose();
            }
        }
    }
}
