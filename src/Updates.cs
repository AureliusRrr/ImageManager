using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FrameShelf {
    internal sealed class ReleaseSource {
        internal const string IndexName = "frameshelf-version.txt";
        static readonly Version FirstInnoRelease = new Version(1, 1, 9);
        internal static Version Current {
            get { var v=Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major,v.Minor,v.Build); }
        }
        internal static string BuildCommit {
            get {
                var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var prefix = Current + "+g";
                return info != null && info.StartsWith(prefix, StringComparison.Ordinal) && info.Length == prefix.Length + 40
                    ? info.Substring(prefix.Length) : null;
            }
        }
        internal static string BuildPlatform { get { return Environment.Is64BitProcess ? "Windows x64" : "Windows x86"; } }
        readonly Uri remote;
        readonly string directory;
        public ReleaseSource(string location) {
            Uri uri;
            if(Uri.TryCreate(location,UriKind.Absolute,out uri) && uri.Scheme == Uri.UriSchemeHttps &&
                uri.UserInfo.Length==0 && uri.Query.Length==0 && uri.Fragment.Length==0 && uri.AbsolutePath.EndsWith("/"+IndexName,StringComparison.Ordinal)) {
                remote=uri; return;
            }
            if(!Path.IsPathRooted(location) || Path.GetPathRoot(location).Length<3 || location.Contains("://"))
                throw new ArgumentException("请输入完整目录路径，或以 /"+IndexName+" 结尾的 HTTPS 地址。");
            directory=Path.GetFullPath(location);
        }
        internal async Task<Version> ReadAsync(){
            string value;
            if(remote==null) {
                value=await Task.Run(()=>{using(var s=File.OpenRead(Path.Combine(directory,IndexName)))return ReadVersion(s);});
            } else {
                var request=(HttpWebRequest)WebRequest.Create(remote);
                request.AllowAutoRedirect=false;
                using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(8)))
                using(timeout.Token.Register(request.Abort))
                using(var response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false)){
                    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("更新清单不可用。");
                    using(var stream=response.GetResponseStream())value=ReadVersion(stream);
                }
            }
            Version version;
            if(!Version.TryParse(value,out version) || version.Revision!=-1 || version.Build<0 || version.Build>65534 ||
                version.Major>255 || version.Minor>255 || version.ToString()!=value)throw new IOException("版本清单格式无效。");
            if(directory!=null && !File.Exists(Package(version)))throw new FileNotFoundException("发布目录中缺少对应的安装包。");
            return version;
        }
        static string ReadVersion(Stream stream){
            byte[] bytes=new byte[65];int count=0,read;
            while(count<bytes.Length && (read=stream.Read(bytes,count,bytes.Length-count))>0)count+=read;
            if(count==bytes.Length)throw new IOException("版本清单过大。");
            return Encoding.UTF8.GetString(bytes,0,count).Trim().TrimStart('\uFEFF');
        }
        internal string Package(Version version){
            string file="FrameShelf-"+version+(version>=FirstInnoRelease?"-x64-Setup.exe":"-x64.msi");
            return remote==null?Path.Combine(directory,file):new Uri(remote,file).AbsoluteUri;
        }
        internal void ShowPackage(Version version){
            if(remote==null) {
                if(!File.Exists(Package(version)))throw new FileNotFoundException("找不到新版安装包。");
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+Package(version)+"\""){UseShellExecute=false});
            } else Process.Start(new ProcessStartInfo(Package(version)){UseShellExecute=true});
        }
    }

    internal sealed partial class MainWindow {
        readonly DispatcherTimer updateTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
        int updateRequest;
        Version availableVersion;
        ReleaseSource availableSource;
        string updateMessage;
        string DefaultUpdateSource(){
            string original=Registry.GetValue(@"HKEY_CURRENT_USER\Software\FrameShelf\Inno","PackagePath",null) as string
                ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\FrameShelf\Install","PackagePath",null) as string;
            return string.IsNullOrEmpty(original)?AppDomain.CurrentDomain.BaseDirectory:Path.GetDirectoryName(original);
        }
        string UpdateSource(){return library.Pref("releaseSource",DefaultUpdateSource());}
        internal void StartUpdateChecks(){
            updateTimer.Tick+=async (s,e)=>await CheckVersion(UpdateSource());
            updateTimer.Start();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async ()=>{if(!closing)await CheckVersion(UpdateSource());}));
        }
        async Task CheckVersion(string location){
            int ticket=++updateRequest;
            try{
                var source=new ReleaseSource(location);
                var latest=await source.ReadAsync();
                if(closing || ticket!=updateRequest)return;
                availableVersion=latest>ReleaseSource.Current?latest:null;
                availableSource=source;
                updateMessage=availableVersion==null?"已是最新版本。":"发现新版本 "+latest+"。";
            }catch(Exception error){
                if(closing || ticket!=updateRequest)return;
                availableVersion=null;
                updateMessage="未能完成检查 · "+error.Message;
            }
            var notice=Find<Button>("UpdateNotice");
            notice.Visibility=availableVersion==null?Visibility.Collapsed:Visibility.Visible;
            notice.Content=availableVersion==null?"":"发现新版 "+availableVersion;
        }
        void OpenUpdateSettings() { OpenSettingsAt(3); }
        UIElement SettingsUpdates(){
            var pane=new StackPanel();
            pane.Children.Add(new TextBlock{Text="发布目录或 HTTPS 版本清单",Margin=new Thickness(0,15,0,6)});
            var field=new TextBox{Text=UpdateSource(),Padding=new Thickness(6)};
            pane.Children.Add(field);
            var status=new TextBlock{Text=updateMessage??"启动时及运行期间每 6 小时检查一次。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,14)};
            pane.Children.Add(status);
            var row=new WrapPanel();
            var check=new Button{Content="保存并检查"};
            var show=new Button{Content="查看新版安装包",Margin=new Thickness(8,0,0,0),IsEnabled=availableVersion!=null};
            row.Children.Add(check);row.Children.Add(show);pane.Children.Add(row);
            field.TextChanged+=(s,e)=>show.IsEnabled=false;
            check.Click+=async (s,e)=>{
                string location=field.Text.Trim();
                try{new ReleaseSource(location);library.SetPref("releaseSource",location);}
                catch(Exception error){status.Text=error.Message;return;}
                field.IsEnabled=check.IsEnabled=show.IsEnabled=false;
                status.Text="正在检查…";
                await CheckVersion(location);
                field.IsEnabled=check.IsEnabled=true;
                status.Text=updateMessage;show.IsEnabled=availableVersion!=null;
            };
            show.Click+=(s,e)=>ReportErrors(()=>{if(availableVersion!=null)availableSource.ShowPackage(availableVersion);});
            return SettingsCard("检查更新", "当前版本 " + ReleaseSource.Current + "。可从发布目录或 HTTPS 版本清单检查。", pane);
        }
    }
}
