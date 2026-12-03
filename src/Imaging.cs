using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;

namespace FrameShelf {
    internal static class Imaging {
        public static string CachePath;
        static readonly SemaphoreSlim workers=new SemaphoreSlim(3);
        public static BitmapSource Decode(string path,int width) {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
                if(width>0)img.DecodePixelWidth=width;img.StreamSource=stream;img.EndInit();img.Freeze();return img;
            }
        }
        static BitmapSource Thumbnail(Photo p){
            if(p.Id==null)return Decode(p.FilePath,300);
            string prefix=Path.Combine(CachePath,p.Id);
            string cache=prefix+"-"+p.Stamp+".png";
            if(File.Exists(cache)){try{return Decode(cache,0);}catch(IOException){}catch(NotSupportedException){}catch(System.IO.FileFormatException){}}
            if(p.Missing)return null;
            BitmapSource img=Decode(p.FilePath,320);
            string temp=cache+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(CachePath);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));
                using(var s=File.Create(temp))encoder.Save(s);
                if(!File.Exists(cache))File.Move(temp,cache);
                foreach(string old in Directory.GetFiles(CachePath,p.Id+"-*.png"))
                    if(!string.Equals(old,cache,StringComparison.OrdinalIgnoreCase))File.Delete(old);
            }catch(IOException){}catch(UnauthorizedAccessException){}finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}}
            return img;
        }
        public static async Task<BitmapSource> LoadThumbnail(Photo p,CancellationToken token){
            await workers.WaitAsync(token).ConfigureAwait(false);
            try{return await Task.Run(()=>{token.ThrowIfCancellationRequested();return Thumbnail(p);},token).ConfigureAwait(false);}
            finally{workers.Release();}
        }
    }
    public sealed class Thumb : Image {
        CancellationTokenSource loading;
        public Thumb(){Loaded+=(s,e)=>Load();DataContextChanged+=(s,e)=>Load();Unloaded+=(s,e)=>Stop();}
        void Stop(){if(loading!=null){loading.Cancel();loading=null;}Source=null;}
        async void Load(){
            Stop();Photo p=DataContext as Photo;if(!IsLoaded||p==null)return;
            var cancel=new CancellationTokenSource();loading=cancel;
            try{var image=await Imaging.LoadThumbnail(p,cancel.Token);if(!cancel.IsCancellationRequested)Source=image;}
            catch(OperationCanceledException){}catch(Exception){if(!cancel.IsCancellationRequested)ToolTip="预览不可用 · "+p.Name;}
            finally{if(loading==cancel)loading=null;cancel.Dispose();}
        }
    }
}
