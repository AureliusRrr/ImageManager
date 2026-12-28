using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace FrameShelf {
    // Isolated diagnostic branch only. No per-thumbnail logging on the UI thread.
    internal static class ScrollProbe {
        internal static readonly bool Enabled=Environment.GetEnvironmentVariable("FRAMESHELF_SCROLL_PROBE")=="1";
        internal static readonly bool SkipPersistence=Enabled && Environment.GetEnvironmentVariable("FRAMESHELF_SCROLL_NO_PERSIST")=="1";
        internal static readonly bool EarlyDisplay=Enabled && Environment.GetEnvironmentVariable("FRAMESHELF_SCROLL_EARLY_DISPLAY")=="1";
        static readonly object gate=new object();
        static readonly Dictionary<string,List<double>> phases=new Dictionary<string,List<double>>();
        static readonly Dictionary<string,int> counts=new Dictionary<string,int>();
        static readonly HashSet<string> decoded=new HashSet<string>();
        static int active;
        internal static int Active => Volatile.Read(ref active);
        internal static long Start()=>Enabled?Stopwatch.GetTimestamp():0;
        internal static void Enter(){if(Enabled)Interlocked.Increment(ref active);}
        internal static void Leave(){if(Enabled)Interlocked.Decrement(ref active);}
        internal static void Count(string name){
            if(!Enabled)return;
            lock(gate){int n;counts.TryGetValue(name,out n);counts[name]=n+1;}
        }
        internal static void Phase(string name,long start){
            if(!Enabled)return;
            double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
            lock(gate){List<double> v;if(!phases.TryGetValue(name,out v))phases.Add(name,v=new List<double>());v.Add(ms);}
        }
        internal static void Decoded(Photo p,int edge){
            if(!Enabled)return;
            lock(gate) {
                int n;
                counts.TryGetValue("originalDecoded",out n);counts["originalDecoded"]=n+1;
                if(!decoded.Add(p.Id+"|"+p.Stamp+"|"+p.Size+"|"+edge)){
                    counts.TryGetValue("repeatDecoded",out n);counts["repeatDecoded"]=n+1;
                }
            }
        }
        internal static void Reset(){lock(gate){phases.Clear();counts.Clear();decoded.Clear();}}
        internal static void Report(string label){
            lock(gate) {
                Console.WriteLine("SCROLL counters "+label+" "+string.Join(" ",counts.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)));
                foreach(var p in phases.OrderBy(x=>x.Key)){
                    var v=p.Value.OrderBy(x=>x).ToArray();
                    Console.WriteLine(FormattableString.Invariant($"SCROLL phase {label} {p.Key} n={v.Length} medianMs={v[v.Length/2]:F2} p95Ms={v[(int)Math.Floor((v.Length-1)*.95)]:F2} sumMs={v.Sum():F1}"));
                }
            }
        }
    }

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

        internal static int ThumbnailTier(double pixels) => pixels<=320 ? 320 : pixels<=448 ? 448 : 640;
        static readonly int[] ThumbnailTiers={320,448,640};
        static BitmapSource ReadCachedThumbnail(string path,int edge) {
            try { return File.Exists(path) ? Decode(path, edge) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (FileFormatException) { return null; }
        }

        static BitmapSource Thumbnail(Photo photo, string cacheRoot, CancellationToken token,int edge,Action<BitmapSource> offer) {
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
            long diskStart=ScrollProbe.Start();
            foreach(int tier in ThumbnailTiers) {
                if(tier<edge) continue;
                var cached=ReadCachedThumbnail(variant(tier),edge);
                if(cached!=null){ScrollProbe.Count("diskHit");ScrollProbe.Phase("diskLookup",diskStart);return cached;}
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

            ScrollProbe.Phase("diskLookup",diskStart);
            token.ThrowIfCancellationRequested();
            long decodeStart=ScrollProbe.Start();
            BitmapSource decoded = Decode(photo.FilePath, edge);
            ScrollProbe.Phase("originalDecode",decodeStart);
            ScrollProbe.Decoded(photo,edge);
            if(token.IsCancellationRequested){ScrollProbe.Count("cancelAfterDecode");ScrollProbe.Count("cancelBeforeSave");}
            token.ThrowIfCancellationRequested();
            if(ScrollProbe.SkipPersistence)return decoded;
            // Experimental handoff: return the immutable decoded bitmap while the same
            // bounded worker finishes writing. No separate unbounded queue or extra decode slot.
            if(offer!=null){offer(decoded);ScrollProbe.Count("earlyOffered");}
            string temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            long persistStart=ScrollProbe.Start();
            try {
                Directory.CreateDirectory(directory);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(decoded));
                long saveStart=ScrollProbe.Start();
                using (var stream = File.Create(temp)) encoder.Save(stream);
                ScrollProbe.Phase("pngSave",saveStart);
                if(token.IsCancellationRequested){ScrollProbe.Count("cancelAfterDecode");ScrollProbe.Count("cancelAfterSave");}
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
                if (jpeg) File.Delete(former);
                File.Delete(Path.Combine(cacheRoot, photo.Id + "-" + stamp + ".png"));
            } catch (IOException) { }
              catch (UnauthorizedAccessException) { }
            finally {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                ScrollProbe.Phase("persistAll",persistStart);
            }
            return decoded;
        }

        public static Task<BitmapSource> LoadThumbnail(Photo photo,string cacheRoot,CancellationToken token,int edge=320) {
            if(!ScrollProbe.EarlyDisplay)return LoadThumbnailCore(photo,cacheRoot,token,edge,null);
            var result=new TaskCompletionSource<BitmapSource>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = CompleteEarly(photo,cacheRoot,token,edge,result);
            return result.Task;
        }
        static async Task CompleteEarly(Photo photo,string cacheRoot,CancellationToken token,int edge,TaskCompletionSource<BitmapSource> result) {
            try {
                var bitmap=await LoadThumbnailCore(photo,cacheRoot,token,edge,b=>result.TrySetResult(b)).ConfigureAwait(false);
                result.TrySetResult(bitmap);
            } catch(OperationCanceledException) {result.TrySetCanceled();}
              catch(Exception ex) {if(!result.TrySetException(ex))ScrollProbe.Count("latePersistException");}
        }
        static async Task<BitmapSource> LoadThumbnailCore(Photo photo,string cacheRoot,CancellationToken token,int edge,Action<BitmapSource> offer) {
            edge=ThumbnailTier(edge);
            long queueStart=ScrollProbe.Start();
            ScrollProbe.Enter();
            bool acquired=false;
            try {
                await workers.WaitAsync(token).ConfigureAwait(false);
                acquired=true;
                ScrollProbe.Phase("workerWait",queueStart);
                long workerStart=ScrollProbe.Start();
                try { return await Task.Run(() => Thumbnail(photo, cacheRoot, token,edge,offer), token).ConfigureAwait(false); }
                finally { ScrollProbe.Phase("workerHeld",workerStart); }
            } catch(OperationCanceledException) {
                ScrollProbe.Count(acquired?"cancelWorker":"cancelQueue");
                throw;
            } finally {
                if(acquired)workers.Release();
                ScrollProbe.Leave();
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
            long uiStart=ScrollProbe.Start();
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
                if(!cancel.IsCancellationRequested) {Source=image;ready=image!=null;ClearValue(ToolTipProperty);if(ready)ScrollProbe.Phase("uiFill",uiStart);}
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
