using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FrameShelf {
    public sealed class Photo {
        public string Id {get;set;}
        public string FilePath {get;set;}
        public string Name { get { return Path.GetFileName(FilePath); } }
        public bool Favorite {get;set;}
        public bool Missing {get;set;}
        public long Stamp {get;set;}
        public long Size {get;set;}
        public long Added {get;set;}
        public string Identity {get;set;}
        public string Detail { get { return Missing ? "找不到原文件" : (new FileInfo(FilePath).Extension.TrimStart('.').ToUpperInvariant()+"  ·  "+(Size/1048576.0).ToString("0.##")+" MB"); } }
        public static Photo Temporary(string path) {
            var f=new FileInfo(path);
            return new Photo {FilePath=f.FullName,Stamp=f.LastWriteTimeUtc.Ticks,Size=f.Exists?f.Length:0,Missing=!f.Exists};
        }
    }
    internal sealed class Library : IDisposable {
        readonly Database db;
        readonly FileTransactionLock fileLock;
        readonly object gate = new object();
        public readonly string Home;
        long revision;
        public long Revision {get {lock(gate)return Interlocked.Read(ref revision)+long.Parse(db.Run("PRAGMA data_version")[0][0]);}}
        void Changed(){Interlocked.Increment(ref revision);}
        const string Columns="p.id,p.path,p.favorite,p.missing,p.stamp,p.size,p.added,p.identity";
        public Library(string home) {
            Home=home; Directory.CreateDirectory(home);
            fileLock=new FileTransactionLock(home);
            using(fileLock.Enter()){
            db=new Database(Path.Combine(home,"library.sqlite"));
            db.Run("CREATE TABLE IF NOT EXISTS photos(id TEXT PRIMARY KEY,path TEXT COLLATE NOCASE UNIQUE NOT NULL,favorite INTEGER NOT NULL DEFAULT 0,missing INTEGER NOT NULL DEFAULT 0,stamp INTEGER,size INTEGER,added INTEGER,identity TEXT)");
            db.Run("CREATE INDEX IF NOT EXISTS by_identity ON photos(identity)");
            db.Run("CREATE TABLE IF NOT EXISTS albums(id TEXT PRIMARY KEY,name TEXT COLLATE NOCASE UNIQUE NOT NULL)");
            db.Run("CREATE TABLE IF NOT EXISTS members(album TEXT REFERENCES albums(id) ON DELETE CASCADE,photo TEXT REFERENCES photos(id) ON DELETE CASCADE,PRIMARY KEY(album,photo))");
            db.Run("CREATE TABLE IF NOT EXISTS roots(path TEXT COLLATE NOCASE PRIMARY KEY)");
            db.Run("CREATE TABLE IF NOT EXISTS prefs(key TEXT PRIMARY KEY,value TEXT)");
            db.Run("CREATE TABLE IF NOT EXISTS recent(path TEXT COLLATE NOCASE PRIMARY KEY,used INTEGER)");
            db.Run("CREATE TABLE IF NOT EXISTS pending(id TEXT PRIMARY KEY,src TEXT,dest TEXT)");
            db.Run("PRAGMA application_id=1179863110");
            UpgradeSchema(db);
            Recover();
            }
        }
        static void UpgradeSchema(Database db) {
            string version = db.Run("PRAGMA user_version")[0][0];
            db.Run("CREATE TABLE IF NOT EXISTS move_proof(id TEXT PRIMARY KEY REFERENCES pending(id) ON DELETE CASCADE, digest TEXT NOT NULL)");
            if (version == "2") return;
            if (version != "0" && version != "1") throw new IOException("图库版本无法识别。");
            // Missing records may share their former path with a newly created file.
            db.Run("PRAGMA foreign_keys=OFF");
            try { db.Transaction(delegate {
                db.Run("CREATE TABLE photos_next(id TEXT PRIMARY KEY,path TEXT COLLATE NOCASE NOT NULL,favorite INTEGER NOT NULL DEFAULT 0,missing INTEGER NOT NULL DEFAULT 0,stamp INTEGER,size INTEGER,added INTEGER,identity TEXT)");
                db.Run("INSERT INTO photos_next SELECT * FROM photos");
                db.Run("DROP TABLE photos");
                db.Run("ALTER TABLE photos_next RENAME TO photos");
                db.Run("CREATE UNIQUE INDEX active_path ON photos(path) WHERE missing=0");
                db.Run("CREATE INDEX by_path ON photos(path)");
                db.Run("CREATE INDEX by_identity ON photos(identity)");
                db.Run("PRAGMA user_version=2");
            }); } finally { db.Run("PRAGMA foreign_keys=ON"); }
        }
        static Photo Row(string[] r){return new Photo{Id=r[0],FilePath=r[1],Favorite=r[2]=="1",Missing=r[3]=="1",Stamp=long.Parse(r[4]),Size=long.Parse(r[5]),Added=long.Parse(r[6]),Identity=r[7]};}
        public List<Photo> List(string view) {lock(gate){
            string sql="SELECT "+Columns+" FROM photos p ";
            var order=" ORDER BY p.added DESC,p.path COLLATE NOCASE";
            if(view=="recent") return db.Run(sql+order).Select(Row).ToList();
            if(view=="favorites") return db.Run(sql+"WHERE p.favorite=1"+order).Select(Row).ToList();
            return db.Run(sql+"JOIN members m ON p.id=m.photo WHERE m.album=?"+order,view).Select(Row).ToList();
        }}
        public Photo ByPath(string path){lock(gate){return db.Run("SELECT "+Columns+" FROM photos p WHERE path=? ORDER BY missing,added DESC LIMIT 1",Path.GetFullPath(path)).Select(Row).FirstOrDefault();}}
        public Photo ById(string id){lock(gate){return db.Run("SELECT "+Columns+" FROM photos p WHERE id=?",id).Select(Row).FirstOrDefault();}}
        public string Pref(string key,string fallback=""){lock(gate){var r=db.Run("SELECT value FROM prefs WHERE key=?",key);return r.Count==0?fallback:r[0][0];}}
        public void SetPref(string key,string value){lock(gate){if(Pref(key)==value)return;db.Run("INSERT OR REPLACE INTO prefs VALUES(?,?)",key,value);Changed();}}
        public List<string> Roots(){lock(gate){return db.Run("SELECT path FROM roots ORDER BY path").Select(r=>r[0]).ToList();}}
        public void AddRoot(string path){lock(gate){db.Run("INSERT OR IGNORE INTO roots VALUES(?)",Path.GetFullPath(path));Changed();}}
        public void RemoveRoot(string path){lock(gate){db.Run("DELETE FROM roots WHERE path=?",path);Changed();}}
        public List<string[]> Albums(){lock(gate){return db.Run("SELECT id,name FROM albums ORDER BY name COLLATE NOCASE");}}
        public string AddAlbum(string name){lock(gate){if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("请输入收藏夹名称。");string id=Guid.NewGuid().ToString("N");db.Run("INSERT INTO albums VALUES(?,?)",id,name.Trim());Changed();return id;}}
        public void RenameAlbum(string id,string name){lock(gate){if(string.IsNullOrWhiteSpace(name))return;db.Run("UPDATE albums SET name=? WHERE id=?",name.Trim(),id);Changed();}}
        public void DeleteAlbum(string id){lock(gate){db.Run("DELETE FROM albums WHERE id=?",id);Changed();}}
        public void Group(string album,IEnumerable<string> ids,bool add){lock(gate){db.Transaction(delegate{
            foreach(string id in ids) {
                if(add) {db.Run("UPDATE photos SET favorite=1 WHERE id=?",id);db.Run("INSERT OR IGNORE INTO members VALUES(?,?)",album,id);}
                else db.Run("DELETE FROM members WHERE album=? AND photo=?",album,id);
            }
        });Changed();}}
        public void Favorite(IEnumerable<string> ids,bool value){lock(gate){db.Transaction(delegate{
            foreach(string id in ids){db.Run("UPDATE photos SET favorite=? WHERE id=?",value?1:0,id);if(!value)db.Run("DELETE FROM members WHERE photo=?",id);}
        });Changed();}}
        public void GroupMany(IEnumerable<string> albums,IEnumerable<string> ids){lock(gate){db.Transaction(delegate{
            foreach(string id in ids){
                db.Run("UPDATE photos SET favorite=1 WHERE id=?",id);
                foreach(string album in albums)db.Run("INSERT OR IGNORE INTO members VALUES(?,?)",album,id);
            }
        });Changed();}}
        public Photo SetFavorite(Photo photo,bool value){lock(gate)using(fileLock.Enter()){
            string id=photo.Id;
            db.Transaction(delegate{
                id=id??Track(photo.FilePath).Id;
                if(ById(id)==null)throw new IOException("这条记录已移除，请重新打开图片。");
                db.Run("UPDATE photos SET favorite=? WHERE id=?",value?1:0,id);
                if(!value)db.Run("DELETE FROM members WHERE photo=?",id);
            });
            Changed();return ById(id);
        }}
        public Photo PreviewFile(string path) {
            var p=ByPath(path);
            return p!=null && !p.Missing && IsSameFile(p) ? p : Photo.Temporary(path);
        }
        public static bool Supported(string path){string ext=Path.GetExtension(path).ToLowerInvariant();return ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".webp";}
        [StructLayout(LayoutKind.Sequential)] struct FileInfoNative{public uint attributes; public System.Runtime.InteropServices.ComTypes.FILETIME creation,access,write; public uint volume,highSize,lowSize,links,highId,lowId;}
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
        static string FileKey(FileStream stream) {FileInfoNative i;if(!GetFileInformationByHandle(stream.SafeFileHandle,out i))return "";return string.Format("{0:X8}-{1:X8}{2:X8}-{3:X8}{4:X8}",i.volume,i.highId,i.lowId,i.creation.dwHighDateTime,i.creation.dwLowDateTime);}
        public Photo Track(string path){lock(gate)using(fileLock.Enter()){
            var f=new FileInfo(path);
            if(!Supported(path)||!f.Exists)throw new IOException("图片不存在或格式不受支持。");
            Photo old=ByPath(f.FullName);

            string key;
            // Wait for writers to release the image before recording its metadata.
            using(var stream=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(stream.Length==0)throw new IOException("图片仍在写入。");
                key=FileKey(stream);
            }
            if(old!=null && key.Length>0 && !string.IsNullOrEmpty(old.Identity) && old.Identity!=key){
                if(!old.Missing){db.Run("UPDATE photos SET missing=1 WHERE id=?",old.Id);Changed();}
                old=null;
            }
            if(old!=null && !old.Missing && old.FilePath==f.FullName && old.Stamp==f.LastWriteTimeUtc.Ticks && old.Size==f.Length)return old;
            if(old==null && key.Length>0) {
                var matches=db.Run("SELECT "+Columns+" FROM photos p WHERE identity=?",key).Select(Row).Where(p=>p.Missing || !IsSameFile(p)).ToList();
                if(matches.Count==1) old=matches[0];
            }
            string id=old==null?Guid.NewGuid().ToString("N"):old.Id;
            if(old==null)db.Run("INSERT INTO photos(id,path,stamp,size,added,identity) VALUES(?,?,?,?,?,?)",id,f.FullName,f.LastWriteTimeUtc.Ticks,f.Length,DateTime.UtcNow.Ticks,key);
            else db.Run("UPDATE photos SET path=?,stamp=?,size=?,identity=?,missing=0 WHERE id=?",f.FullName,f.LastWriteTimeUtc.Ticks,f.Length,key,id);
            Changed();return ByPath(f.FullName);
        }}
        static IEnumerable<string> Files(string root){
            var pending=new Stack<string>();pending.Push(root);
            while(pending.Count>0){
                var dir=pending.Pop();string[] files;
                try{files=Directory.GetFiles(dir);
                    foreach(var sub in Directory.GetDirectories(dir))
                        if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)==0)pending.Push(sub);
                }catch(UnauthorizedAccessException){continue;}catch(IOException){continue;}
                foreach(var f in files)if(Supported(f))yield return f;
            }
        }
        public bool Scan(CancellationToken token){
            lock(gate)using(fileLock.Enter())Recover();
            bool retry=false;
            var previous=List("recent");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var root in Roots())foreach(var path in Files(root)){
                token.ThrowIfCancellationRequested();if(!seen.Add(path))continue;
                try{Track(path);}
                catch(IOException){retry=true;}catch(UnauthorizedAccessException){}
            }
            var missingParents=new Dictionary<string,HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in previous){
                token.ThrowIfCancellationRequested();if(seen.Contains(p.FilePath))continue;
                if(File.Exists(p.FilePath)){try{if(IsSameFile(p)) Track(p.FilePath);else MarkMissing(p);}catch(IOException){}catch(UnauthorizedAccessException){}}
                else {
                    MarkMissing(p);
                    string dir=Path.GetDirectoryName(p.FilePath);
                    HashSet<string> identities;
                    if(!missingParents.TryGetValue(dir,out identities))missingParents[dir]=identities=new HashSet<string>();
                    if(!string.IsNullOrEmpty(p.Identity))identities.Add(p.Identity);
                }
            }
            foreach(var group in missingParents){
                try {
                    foreach(var path in Directory.EnumerateFiles(group.Key)){
                        token.ThrowIfCancellationRequested();
                        if(!Supported(path)||seen.Contains(path))continue;
                        try { lock(gate) {
                            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                                var identity=FileKey(f);
                                if(group.Value.Contains(identity) && db.Run("SELECT 1 FROM photos WHERE identity=? LIMIT 1",identity).Count>0)Track(path);
                            }
                        }} catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                } catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return retry;
        }
        static bool IsSameFile(Photo p) {
            try { using(var file=new FileStream(p.FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                return string.IsNullOrEmpty(p.Identity)||FileKey(file)==p.Identity;
            } catch(FileNotFoundException){return false;} catch(DirectoryNotFoundException){return false;}
        }
        void MarkMissing(Photo p){lock(gate){
            if(p.Missing)return;
            db.Run("UPDATE photos SET missing=1 WHERE id=? AND path=? AND identity=?",p.Id,p.FilePath,p.Identity);
            Changed();
        }}
        public void Relink(Photo p,string path,string confirmedMergeId=null){lock(gate)using(fileLock.Enter()){
            if(!Supported(path)||!File.Exists(path))throw new IOException("请选择支持的图片文件。");
            var original=ById(p.Id);
            if(original==null || (!original.Missing && IsSameFile(original)))throw new IOException("原文件的位置已更新，请重新查看。");
            var existing=ByPath(path);
            db.Transaction(delegate{
                if(existing!=null && !existing.Missing && existing.Id!=p.Id){
                    if(existing.Id!=confirmedMergeId)throw new IOException("目标图片已在图库中，请确认合并。");
                    db.Run("INSERT OR IGNORE INTO members SELECT album,? FROM members WHERE photo=?",p.Id,existing.Id);
                    if(existing.Favorite)db.Run("UPDATE photos SET favorite=1 WHERE id=?",p.Id);
                    db.Run("DELETE FROM photos WHERE id=?",existing.Id);
                }
                db.Run("UPDATE photos SET path=?,identity='',missing=0,stamp=-1 WHERE id=?",Path.GetFullPath(path),p.Id);
                Track(path);
            });Changed();
        }}
        public void ForgetMissing(string id){lock(gate)using(fileLock.Enter()){
            var p=ById(id);
            if(p!=null && p.Missing && !IsSameFile(p))Forget(id);
        }}
        void Forget(string id){lock(gate){db.Run("DELETE FROM photos WHERE id=?",id);Changed();}}
        public void Move(Photo p,string target){lock(gate)using(fileLock.Enter()){
            p=RequireOriginal(p);
            string dest=Path.GetFullPath(target);
            if(string.Equals(dest,p.FilePath,StringComparison.OrdinalIgnoreCase))return;
            if(File.Exists(dest)||ByPath(dest)!=null)throw new IOException("目标中已有同名图片。");
            string digest=null;
            if(!string.Equals(Path.GetPathRoot(dest),Path.GetPathRoot(p.FilePath),StringComparison.OrdinalIgnoreCase))
                digest=Digest(p.FilePath);
            db.Transaction(delegate{
                db.Run("INSERT OR REPLACE INTO pending VALUES(?,?,?)",p.Id,p.FilePath,dest);
                if(digest!=null)db.Run("INSERT INTO move_proof VALUES(?,?)",p.Id,digest);
            });
            try{File.Move(p.FilePath,dest);}catch{db.Run("DELETE FROM pending WHERE id=?",p.Id);throw;}
            FinishMove(p.Id,dest);
        }}
        static string Digest(string path){
            using(var f=File.OpenRead(path))
            using(var hash=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(f));
        }
        Photo RequireOriginal(Photo requested){
            var p=ById(requested.Id);
            if(p==null || p.Missing || !string.Equals(p.FilePath,requested.FilePath,StringComparison.OrdinalIgnoreCase) || !IsSameFile(p))
                throw new IOException("图片位置或文件身份已改变，请刷新后重试。");
            return p;
        }
        void FinishMove(string id,string dest){db.Transaction(delegate{db.Run("UPDATE photos SET path=?,identity='',missing=0,stamp=-1 WHERE id=?",dest,id);Track(dest);db.Run("DELETE FROM pending WHERE id=?",id);});Changed();}
        public void Recycle(Photo p){lock(gate)using(fileLock.Enter()){
            p=RequireOriginal(p);
            db.Run("INSERT OR REPLACE INTO pending VALUES(?,?,?)",p.Id,p.FilePath,"");
            try{ShellFiles.Recycle(p.FilePath);}catch{db.Run("DELETE FROM pending WHERE id=?",p.Id);throw;}
            db.Transaction(delegate{Forget(p.Id);db.Run("DELETE FROM pending WHERE id=?",p.Id);});
        }}
        void Recover(){
            lock(gate)foreach(var r in db.Run("SELECT id,src,dest FROM pending")){
                try { RecoverEntry(r); }
                catch(IOException e) when ((e.HResult & 65535)==32 || (e.HResult & 65535)==33) {
                    // Another application is still using the file. Keep its journal entry for the next scan.
                }
                catch(UnauthorizedAccessException) { /* Retry when the directory is accessible. */ }
            }
        }
        void RecoverEntry(string[] r){
            var original=ById(r[0]);
            if(original!=null && !IsSameFile(original)){
                if(r[2].Length>0 && File.Exists(r[2])){
                    var candidate=new Photo {FilePath=r[2], Identity=original.Identity};
                    var proof=db.Run("SELECT digest FROM move_proof WHERE id=?",r[0]);
                    bool matches=!string.IsNullOrEmpty(candidate.Identity) && IsSameFile(candidate);
                    if(matches || (proof.Count>0 && Digest(r[2])==proof[0][0])){FinishMove(r[0],r[2]);return;}
                }else if(r[2].Length>0){
                    MarkMissing(original);
                    return;
                }
                MarkMissing(original);
            }
            db.Run("DELETE FROM pending WHERE id=?",r[0]);
        }
        public void RememberTarget(string path){lock(gate){db.Run("INSERT OR REPLACE INTO recent VALUES(?,?)",path,DateTime.UtcNow.Ticks);Changed();}}
        public List<string> Targets(){lock(gate){return db.Run("SELECT path FROM recent ORDER BY used DESC LIMIT 5").Select(r=>r[0]).ToList();}}
        public bool HasBackupContent { get { lock(gate) {
            return db.Run("SELECT EXISTS(SELECT 1 FROM photos) OR EXISTS(SELECT 1 FROM albums) OR EXISTS(SELECT 1 FROM roots)")[0][0]=="1";
        } } }
        static string BackupId(Database database){
            return database.Run("SELECT value FROM prefs WHERE key='backupId'").FirstOrDefault()?[0] ?? "";
        }
        public long Backup(string destination){lock(gate)using(fileLock.Enter()){
            destination=Path.GetFullPath(destination);
            string folder=Path.GetDirectoryName(destination);
            if(string.Equals(destination,Path.Combine(Home,"library.sqlite"),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择独立的备份目录。");
            if(!Directory.Exists(Path.GetPathRoot(folder)))throw new IOException("备份盘暂不可用。");
            using(var destinationLock=new FileTransactionLock(folder))
            using(destinationLock.Enter()){
                string id=BackupId(db);
                if(File.Exists(destination)) {
                    using(var old=new Database(destination,true)){
                        Verify(old);
                        if(id.Length==0 || BackupId(old)!=id)
                            throw new IOException("这里已有另一份图库备份。可以从它恢复，或选择其他备份目录。");
                    }
                }
                if(id.Length==0)SetPref("backupId",Guid.NewGuid().ToString("N"));
                long savedRevision=Revision;
                WriteSnapshot(destination);
                return savedRevision;
            }
        }}
        void WriteSnapshot(string destination){
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var snapshot=new Database(temp)){db.CopyTo(snapshot);Verify(snapshot);}
                if(File.Exists(destination))File.Replace(temp,destination,null);else File.Move(temp,destination);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static void Verify(Database other){
            if(other.Run("PRAGMA application_id")[0][0]!="1179863110" ||
                !new[]{"1","2"}.Contains(other.Run("PRAGMA user_version")[0][0]) ||
                other.Run("PRAGMA quick_check")[0][0]!="ok" ||
                other.Run("PRAGMA foreign_key_check").Count!=0)
                throw new IOException("无法识别此图库备份，或备份已经损坏。");
            foreach(string table in new[]{"photos","albums","members","roots","prefs","recent","pending"})
                if(other.Run("SELECT name FROM sqlite_master WHERE type='table' AND name=?",table).Count!=1)
                    throw new IOException("图库备份不完整。");
        }
        public string Restore(string path){lock(gate)using(fileLock.Enter()){
            path=Path.GetFullPath(path);
            if(string.Equals(path,Path.Combine(Home,"library.sqlite"),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择备份文件。");
            string staged=Path.Combine(Home,Guid.NewGuid().ToString("N")+".restore");
            string previous=null;
            try{
                using(var candidate=new Database(staged)){
                    using(var source=new Database(path,true)){Verify(source);source.CopyTo(candidate);}
                    UpgradeSchema(candidate);
                    Verify(candidate);
                    if(HasBackupContent){
                        previous=Path.Combine(Home,"Recovery","library.before-restore.sqlite");
                        WriteSnapshot(previous);
                    }
                    candidate.CopyTo(db);
                }
                Changed();return previous;
            }finally{if(File.Exists(staged))File.Delete(staged);}
        }}
        public void Dispose(){lock(gate){db.Dispose();fileLock.Dispose();}}
    }
}
