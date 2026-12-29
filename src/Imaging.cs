using System;
using System.Collections.Generic;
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
        // At most the three existing workers can hold an offered image. The pending
        // list is a durability barrier, not a second queue of images to encode.
        sealed class GalleryWrite {
            internal readonly string Root, Id;
            internal readonly TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal GalleryWrite(string root, string id) { Root=root; Id=id; }
        }
        static readonly object writesGate=new object();
        static readonly List<GalleryWrite> pendingWrites=new List<GalleryWrite>();
        static bool stoppingGalleryWrites;
        internal static Task WaitForGalleryWritesAsync(string root=null,string id=null) {
            lock(writesGate) {
                var tasks=new List<Task>();
                foreach(var write in pendingWrites)
                    if((root==null || string.Equals(root,write.Root,StringComparison.OrdinalIgnoreCase)) &&
                       (id==null || write.Id==id)) tasks.Add(write.Done.Task);
                return Task.WhenAll(tasks);
            }
        }
        // The window is already closed when the process calls this. Don't hold
        // the dispatcher (or the process indefinitely for a failing filesystem).
        internal static void FinishGalleryWrites() {
            lock(writesGate) stoppingGalleryWrites=true;
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            int held=0;
            try {
                // Join in-progress cancellations too: an unpublished PNG may be
                // in its cleanup finally block when the last card disappears.
                while(held<3) {
                    int remaining=Math.Max(0,5000-(int)elapsed.ElapsedMilliseconds);
                    if(!workers.Wait(remaining))break;
                    held++;
                }
                WaitForGalleryWritesAsync().Wait(Math.Max(0,5000-(int)elapsed.ElapsedMilliseconds));
            } finally {
                if(held>0)workers.Release(held);
            }
        }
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

        internal static int ThumbnailTier(double pixels) => pixels<=320 ? 320 : pixels<=448 ? 448 : 640;
        static readonly int[] ThumbnailTiers={320,448,640};
        static BitmapSource ReadCachedThumbnail(string path,int edge) {
            try { return File.Exists(path) ? Decode(path, edge) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (FileFormatException) { return null; }
        }

        static BitmapSource Thumbnail(Photo photo, string cacheRoot, CancellationToken token,int edge, Func<BitmapSource,bool> offer) {
            if (photo.Id == null || string.IsNullOrEmpty(cacheRoot)) return Decode(photo.FilePath, edge);

            // A miss must not enumerate the entire thumbnail cache for a large library.
            string directory = Path.Combine(cacheRoot, photo.Id);
            string stamp = photo.Stamp.ToString(CultureInfo.InvariantCulture);
            string size = photo.Size.ToString(CultureInfo.InvariantCulture);
            string former = Path.Combine(directory, stamp + "-" + size + ".png");
            bool jpeg=IsJpeg(photo.FilePath);
            string prefix=Path.Combine(directory,stamp+"-"+size+(jpeg?"-exif":""));
            Func<int,string> variant=tier=>prefix+(tier==320?"":"-"+tier.ToString(CultureInfo.InvariantCulture))+".png";
            string cache=variant(edge);
            // Read an exact or higher tier; old 320px files remain compatible.
            // A missing original may fall back to any available tier or legacy preview.
            foreach(int tier in ThumbnailTiers) {
                if(tier<edge) continue;
                var cached=ReadCachedThumbnail(variant(tier),edge);
                if(cached!=null)return cached;
            }
            if(photo.Missing) {
                for(int i=ThumbnailTiers.Length-1;i>=0;i--) {
                    int tier=ThumbnailTiers[i];
                    if(tier>=edge)continue;
                    var cached=ReadCachedThumbnail(variant(tier),edge);
                    if(cached!=null)return cached;
                }
                return ReadCachedThumbnail(former,edge) ??
                    ReadCachedThumbnail(Path.Combine(cacheRoot,photo.Id+"-"+stamp+".png"),edge);
            }

            token.ThrowIfCancellationRequested();
            BitmapSource decoded = Decode(photo.FilePath, edge);
            token.ThrowIfCancellationRequested();
            // Once an image was delivered to a card, finish its durable preview
            // even if the card gets recycled or the source becomes unavailable.
            bool offered = offer != null && offer(decoded);
            if (!offered) token.ThrowIfCancellationRequested();
            string temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                Directory.CreateDirectory(directory);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(decoded));
                using (var stream = File.Create(temp)) encoder.Save(stream);
                if (!offered) token.ThrowIfCancellationRequested();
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
                if (jpeg) File.Delete(former);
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

        public static async Task<BitmapSource> LoadThumbnail(Photo photo, string cacheRoot, CancellationToken token,int edge=320) {
            // Offline reads may immediately follow a gallery's early display.
            // Join only the already-offered writes for this photo, before taking
            // a worker slot. No dispatcher-dependent continuation is required.
            token.ThrowIfCancellationRequested();
            if(photo.Missing && photo.Id!=null && cacheRoot!=null) {
                var writes=WaitForGalleryWritesAsync(cacheRoot,photo.Id);
                if(!writes.IsCompleted && token.CanBeCanceled) {
                    var canceled=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using(token.Register(()=>canceled.TrySetResult(true))) {
                        await Task.WhenAny(writes,canceled.Task).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                    }
                } else await writes.ConfigureAwait(false);
            }
            return await LoadThumbnailCore(photo,cacheRoot,token,edge,null).ConfigureAwait(false);
        }
        static async Task<BitmapSource> LoadThumbnailCore(Photo photo,string cacheRoot,CancellationToken token,int edge,Func<BitmapSource,bool> offer) {
            edge=ThumbnailTier(edge);
            await workers.WaitAsync(token).ConfigureAwait(false);
            try {
                if(offer!=null) {
                    lock(writesGate) if(stoppingGalleryWrites)throw new OperationCanceledException(token);
                }
                return await Task.Run(() => Thumbnail(photo,cacheRoot,token,edge,offer),token).ConfigureAwait(false);
            } finally { workers.Release(); }
        }
        internal static Task<BitmapSource> LoadGalleryThumbnail(Photo photo,string cacheRoot,CancellationToken token,int edge) {
            if(photo.Id==null || photo.Missing || string.IsNullOrEmpty(cacheRoot))
                return LoadThumbnail(photo,cacheRoot,token,edge);
            // Capture a version before asynchronous decode; UI objects are mutable.
            var snapshot=new Photo { Id=photo.Id, FilePath=photo.FilePath, Identity=photo.Identity,
                Size=photo.Size, Stamp=photo.Stamp, Missing=photo.Missing };
            var result=new TaskCompletionSource<BitmapSource>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = CompleteGalleryThumbnail(snapshot,cacheRoot,token,edge,result);
            return result.Task;
        }
        static async Task CompleteGalleryThumbnail(Photo photo,string cacheRoot,CancellationToken token,int edge,TaskCompletionSource<BitmapSource> result) {
            GalleryWrite write=null;
            try {
                var image=await LoadThumbnailCore(photo,cacheRoot,token,edge,bitmap=>{
                    lock(writesGate) {
                        if(stoppingGalleryWrites || token.IsCancellationRequested) throw new OperationCanceledException(token);
                        write=new GalleryWrite(cacheRoot,photo.Id);
                        pendingWrites.Add(write);
                        return result.TrySetResult(bitmap);
                    }
                }).ConfigureAwait(false);
                result.TrySetResult(image);
            } catch(OperationCanceledException) { result.TrySetCanceled(); }
              catch(Exception ex) {
                if(!result.TrySetException(ex)) System.Diagnostics.Trace.TraceWarning("Thumbnail persistence: "+ex.GetType().Name);
            } finally {
                if(write!=null) {
                    lock(writesGate) { pendingWrites.Remove(write); write.Done.TrySetResult(true); }
                }
            }
        }
    }
    public sealed class Thumb : Image {
        internal static readonly DependencyProperty ThumbnailCacheProperty = DependencyProperty.RegisterAttached(
            "ThumbnailCache", typeof(ThumbnailCache), typeof(Thumb),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        CancellationTokenSource loading;
        int requestedEdge;
        public Thumb() {
            Loaded += (s,e)=>LoadNewPhoto();
            DataContextChanged += (s,e)=>LoadNewPhoto();
            Unloaded += (s,e)=>Stop();
            SizeChanged += (s,e)=>UpgradeIfNeeded();
        }

        // A compact filmstrip stays on the 320px cache. A large/high-DPI card
        // gets a bounded tier based on its physical drawing size, not its DIP name.
        int DesiredEdge() {
            var parent=VisualTreeHelper.GetParent(this) as FrameworkElement;
            double w=parent?.ActualWidth??ActualWidth,h=parent?.ActualHeight??ActualHeight;
            var dpi=VisualTreeHelper.GetDpi(this);
            w*=dpi.DpiScaleX;h*=dpi.DpiScaleY;
            double pixels=Math.Max(w,h);
            if(Source is BitmapSource b && b.PixelWidth>0 && b.PixelHeight>0 && w>0 && h>0) {
                // A crop draws beyond the card; full-image fit may draw less.
                double factor=Stretch==Stretch.UniformToFill?Math.Max(w/b.PixelWidth,h/b.PixelHeight):
                    Math.Min(w/b.PixelWidth,h/b.PixelHeight);
                pixels=factor*Math.Max(b.PixelWidth,b.PixelHeight);
            }
            return Imaging.ThumbnailTier(pixels);
        }
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
            base.OnPropertyChanged(e);
            if(e.Property==StretchProperty) UpgradeIfNeeded();
        }
        protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi) {
            base.OnDpiChanged(oldDpi,newDpi);
            UpgradeIfNeeded();
        }
        void Stop() {
            loading?.Cancel();
            loading=null;requestedEdge=0;
            Source=null;
            ClearValue(ToolTipProperty);
        }
        void LoadNewPhoto() {
            Stop();
            if(IsLoaded && DataContext is Photo) Start(DesiredEdge());
        }
        void UpgradeIfNeeded() {
            if(!IsLoaded || !(DataContext is Photo) || requestedEdge==0)return;
            int edge=DesiredEdge();
            if(edge>requestedEdge)Start(edge);
        }
        async void Start(int edge) {
            var photo=DataContext as Photo;
            if(photo==null)return;
            loading?.Cancel();
            var cancel=new CancellationTokenSource();
            loading=cancel;requestedEdge=edge;
            bool ready=false;
            try {
                var cache=(ThumbnailCache)GetValue(ThumbnailCacheProperty);
                Func<int,Task<BitmapSource>> request=tier=>cache==null?Imaging.LoadThumbnail(photo,null,cancel.Token,tier):
                    cache.Load(photo,cancel.Token,tier);
                BitmapSource image;
                try {image=await request(edge);}
                catch(Exception) when(edge>320 && !cancel.IsCancellationRequested && Source==null) {
                    // A disconnected/locked original may still have an older durable
                    // preview. Don't turn an otherwise browseable card into a blank one.
                    image=await request(320);
                }
                if(!cancel.IsCancellationRequested) {Source=image;ready=image!=null;ClearValue(ToolTipProperty);}
            } catch(OperationCanceledException) { }
            catch(Exception) {
                if(!cancel.IsCancellationRequested && Source==null) ToolTip="预览不可用 · "+photo.Name;
            } finally {
                if(loading==cancel)loading=null;
                cancel.Dispose();
            }
            // The first decoded image supplies the aspect ratio for a crop. Upgrade
            // without clearing the lower-resolution preview while the worker runs.
            if(ready && ReferenceEquals(DataContext,photo))UpgradeIfNeeded();
        }
    }
}
