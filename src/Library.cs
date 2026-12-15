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
        public int DuplicateGroup { get; private set; }
        internal Photo InDuplicateGroup(int number) {
            var copy = (Photo)MemberwiseClone();
            copy.DuplicateGroup = number;
            return copy;
        }

        public string FileSize { get { return FormatSize(Size); } }
        internal static string FormatSize(long bytes) {
            if (bytes >= 1073741824) return (bytes / 1073741824.0).ToString("0.##") + " GB";
            if (bytes >= 1048576) return (bytes / 1048576.0).ToString("0.#") + " MB";
            return bytes >= 1024 ? (bytes / 1024.0).ToString("0.#") + " KB" : bytes + " B";
        }
        public static Photo Temporary(string path) {
            return Temporary(new FileInfo(path));
        }
        internal static Photo Temporary(FileInfo f) {
            return new Photo {FilePath=f.FullName,Stamp=f.LastWriteTimeUtc.Ticks,Size=f.Exists?f.Length:0,Missing=!f.Exists};
        }
    }
    internal sealed class Library : IDisposable {
        readonly Database db;
        readonly FileTransactionLock fileLock;
        readonly object gate = new object();
        public readonly string Home;
        long revision, galleryRevision;
        long watchRevision;
        IReadOnlyDictionary<string, bool> watchPaths;
        long DataVersion() { return long.Parse(db.Run("PRAGMA data_version")[0][0]); }
        public long Revision {get {lock(gate)return Interlocked.Read(ref revision)+DataVersion();}}
        internal long ExternalRevision { get { lock (gate) return DataVersion(); } }
        // Local preferences belong in backups but do not change the visible photo list.
        // A different connection might have edited any table, so keep checking data_version.
        internal long GalleryRevision { get { lock (gate) return galleryRevision + DataVersion(); } }
        void Changed(bool gallery = true) {
            Interlocked.Increment(ref revision);
            if (gallery) galleryRevision++;
        }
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
            db.Run("CREATE INDEX IF NOT EXISTS members_by_photo ON members(photo)");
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
        public Photo ByPath(string path, bool includeMissing = true) { lock (gate) {
            var sql = "SELECT " + Columns + " FROM photos p WHERE path=?";
            sql += includeMissing ? " ORDER BY missing,added DESC LIMIT 1" : " AND missing=0";
            return db.Run(sql, Path.GetFullPath(path)).Select(Row).FirstOrDefault();
        } }
        public Photo ById(string id){lock(gate){return db.Run("SELECT "+Columns+" FROM photos p WHERE id=?",id).Select(Row).FirstOrDefault();}}
        internal HashSet<string> AmbiguousFileIdentities() {
            lock (gate) return new HashSet<string>(db.Run("SELECT identity FROM photos WHERE missing=0 AND identity<>'' " +
                "GROUP BY identity HAVING COUNT(*)>1").Select(r => r[0]), StringComparer.Ordinal);
        }
        public string Pref(string key,string fallback=""){lock(gate){var r=db.Run("SELECT value FROM prefs WHERE key=?",key);return r.Count==0?fallback:r[0][0];}}
        public void SetPref(string key,string value){lock(gate){if(Pref(key)==value)return;db.Run("INSERT OR REPLACE INTO prefs VALUES(?,?)",key,value);Changed(gallery: false);}}
        internal IReadOnlyDictionary<string, bool> WatchPaths() {
            lock (gate) {
                long version = GalleryRevision;
                if (watchPaths != null && watchRevision == version) return watchPaths;
                var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                var roots = Roots();
                foreach (string root in roots) paths[root] = true;
                var prefixes = roots.Select(root => root.TrimEnd('\\') + "\\").ToArray();
                // Include missing files so a returning original outside the scan roots is noticed.
                foreach (var row in db.Run("SELECT path FROM photos")) {
                    string file = row[0];
                    bool covered = false;
                    foreach (string prefix in prefixes) {
                        if (file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { covered = true; break; }
                    }
                    if (!covered) paths[Path.GetDirectoryName(file)] = false;
                }
                watchRevision = version;
                watchPaths = paths;
                return paths;
            }
        }

        public List<string> Roots(){lock(gate){return db.Run("SELECT path FROM roots ORDER BY path").Select(r=>r[0]).ToList();}}
        public void AddRoot(string path){lock(gate){db.Run("INSERT OR IGNORE INTO roots VALUES(?)",Path.GetFullPath(path));Changed();}}
        public void RemoveRoot(string path){lock(gate){db.Run("DELETE FROM roots WHERE path=?",path);Changed();}}
        public List<string[]> Albums() { lock(gate) {
            return db.Run("SELECT id,name,(SELECT COUNT(*) FROM members WHERE album=albums.id) FROM albums ORDER BY name COLLATE NOCASE");
        } }
        internal string[] GalleryCounts() { lock(gate) {
            return db.Run("SELECT COUNT(*),COALESCE(SUM(favorite),0) FROM photos")[0];
        } }
        public string AddAlbum(string name){lock(gate){if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("请输入收藏夹名称。");string id=Guid.NewGuid().ToString("N");db.Run("INSERT INTO albums VALUES(?,?)",id,name.Trim());Changed();return id;}}
        public void RenameAlbum(string id,string name){lock(gate){if(string.IsNullOrWhiteSpace(name))return;db.Run("UPDATE albums SET name=? WHERE id=?",name.Trim(),id);Changed();}}
        public void DeleteAlbum(string id){lock(gate){db.Run("DELETE FROM albums WHERE id=?",id);Changed();}}
        public void Group(string album,IEnumerable<string> ids,bool add){lock(gate)using(fileLock.Enter()){db.Transaction(delegate{
            foreach(string id in ids) {
                if(add) {db.Run("UPDATE photos SET favorite=1 WHERE id=?",id);db.Run("INSERT OR IGNORE INTO members VALUES(?,?)",album,id);}
                else db.Run("DELETE FROM members WHERE album=? AND photo=?",album,id);
            }
        });Changed();}}
        internal sealed class FavoriteChange {
            internal readonly bool Added;
            internal readonly Dictionary<string, string[]> Albums = new Dictionary<string, string[]>();
            internal FavoriteChange(bool added) { Added = added; }
        }

        internal FavoriteChange Favorite(IEnumerable<string> ids, bool add) {
            lock (gate) using (fileLock.Enter()) {
                var change = new FavoriteChange(add);
                db.Transaction(() => {
                    foreach (string id in ids) {
                        // A mixed selection may contain favorites that should survive Undo.
                        if (db.Run("SELECT 1 FROM photos WHERE id=? AND favorite=?", id, add ? 0 : 1).Count == 0) continue;
                        change.Albums[id] = add ? Array.Empty<string>() :
                            db.Run("SELECT album FROM members WHERE photo=?", id).Select(r => r[0]).ToArray();
                        db.Run("UPDATE photos SET favorite=? WHERE id=?", add ? 1 : 0, id);
                        if (!add) db.Run("DELETE FROM members WHERE photo=?", id);
                    }
                });
                if (change.Albums.Count > 0) Changed();
                return change;
            }
        }

        internal bool UndoFavorite(FavoriteChange change) {
            lock (gate) using (fileLock.Enter()) {
                bool applied = false;
                db.Transaction(() => {
                    // Avoid overwriting a newer favorite or album edit made in another window.
                    foreach (string id in change.Albums.Keys) {
                        if (db.Run("SELECT 1 FROM photos WHERE id=? AND favorite=? AND NOT EXISTS " +
                            "(SELECT 1 FROM members WHERE photo=photos.id)", id, change.Added ? 1 : 0).Count == 0) return;
                    }
                    foreach (var entry in change.Albums) {
                        db.Run("UPDATE photos SET favorite=? WHERE id=?", change.Added ? 0 : 1, entry.Key);
                        foreach (string album in entry.Value)
                            db.Run("INSERT INTO members(album,photo) SELECT id,? FROM albums WHERE id=?", entry.Key, album);
                    }
                    applied = true;
                });
                if (applied) Changed();
                return applied;
            }
        }
        public void GroupMany(IEnumerable<string> albums,IEnumerable<string> ids){lock(gate)using(fileLock.Enter()){db.Transaction(delegate{
            foreach(string id in ids){
                db.Run("UPDATE photos SET favorite=1 WHERE id=?",id);
                foreach(string album in albums)db.Run("INSERT OR IGNORE INTO members VALUES(?,?)",album,id);
            }
        });Changed();}}
        public Photo SetFavorite(Photo photo,bool value){lock(gate)using(fileLock.Enter()){
            string id=photo.Id;
            db.Transaction(delegate{
                id=id??TrackFile(photo.FilePath, inTransaction: true).Id;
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
        internal List<Photo> PreviewSiblings(Photo first, CancellationToken token) {
            // DirectoryInfo supplies metadata for unindexed files without opening each path again.
            var folder = new DirectoryInfo(Path.GetDirectoryName(first.FilePath));
            var items = new List<Photo> { first };
            const int batchSize = 128;
            var batch = new List<FileInfo>(batchSize);
            foreach (var file in folder.EnumerateFiles()) {
                token.ThrowIfCancellationRequested();
                if (!Supported(file.Name) || string.Equals(file.FullName, first.FilePath, StringComparison.OrdinalIgnoreCase)) continue;
                batch.Add(file);
                if (batch.Count == batchSize) {
                    AppendPreviews(batch, items, token);
                    batch.Clear();
                }
            }
            if (batch.Count > 0) AppendPreviews(batch, items, token);
            token.ThrowIfCancellationRequested();
            return items.OrderBy(p => p.Name, FileNameOrder.Logical).ThenBy(p => p.FilePath, StringComparer.Ordinal).ToList();
        }

        void AppendPreviews(List<FileInfo> files, List<Photo> items, CancellationToken token) {
            var paths = files.Select(f => f.FullName).ToArray();
            var parameters = string.Join(",", Enumerable.Repeat("?", paths.Length));
            var sql = "SELECT " + Columns + " FROM photos p WHERE p.missing=0 AND p.path IN (" + parameters + ")";
            var indexed = new Dictionary<string, Photo>(StringComparer.OrdinalIgnoreCase);
            lock (gate) {
                foreach (var row in db.Run(sql, paths)) indexed[row[1]] = Row(row);
            }
            foreach (var file in files) {
                token.ThrowIfCancellationRequested();
                try {
                    Photo photo;
                    items.Add(indexed.TryGetValue(file.FullName, out photo) && IsSameFile(photo)
                        ? photo : Photo.Temporary(file));
                } catch (IOException) { }
                  catch (UnauthorizedAccessException) { }
            }
        }

        public static bool Supported(string path){string ext=Path.GetExtension(path).ToLowerInvariant();return ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".webp";}
        [StructLayout(LayoutKind.Sequential)] struct FileInfoNative{public uint attributes; public System.Runtime.InteropServices.ComTypes.FILETIME creation,access,write; public uint volume,highSize,lowSize,links,highId,lowId;}
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
        static string FileKey(FileInfoNative i) {
            return string.Format("{0:X8}-{1:X8}{2:X8}-{3:X8}{4:X8}", i.volume, i.highId, i.lowId,
                i.creation.dwHighDateTime, i.creation.dwLowDateTime);
        }
        static string FileKey(FileStream stream) {
            FileInfoNative i;
            return GetFileInformationByHandle(stream.SafeFileHandle, out i) ? FileKey(i) : "";
        }

        static bool MatchesIndexedFile(string path, Photo indexed) {
            // Path is an exact match. Check identity and metadata from the same open handle;
            // size and timestamp alone cannot distinguish a same-name replacement.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return MatchesIndexedFile(stream, indexed);
        }

        internal static bool MatchesIndexedFile(FileStream stream, Photo indexed) {
            FileInfoNative i;
            if (!GetFileInformationByHandle(stream.SafeFileHandle, out i)) return false;
            long size = ((long)i.highSize << 32) | i.lowSize;
            long writeTime = ((long)i.write.dwHighDateTime << 32) | (uint)i.write.dwLowDateTime;
            return size == indexed.Size && writeTime == indexed.Stamp - WindowsFileTimeEpoch &&
                FileKey(i) == indexed.Identity;
        }
        static readonly long WindowsFileTimeEpoch = DateTime.FromFileTimeUtc(0).Ticks;
        public Photo Track(string path) { lock (gate) using (fileLock.Enter()) return TrackFile(path); }

        Photo TrackFile(string path, bool inTransaction = false, string expectedIdentity = null) {
            bool written;
            var photo = TrackFile(path, inTransaction, expectedIdentity, out written);
            if (written && !inTransaction) Changed();
            return photo;
        }

        Photo TrackFile(string path, bool inTransaction, string expectedIdentity, out bool written) {
            written = false;
            if (!Supported(path)) throw new IOException("图片格式不受支持。");
            var file = new FileInfo(path);
            // Keep the path and image stable while reading metadata and updating the index.
            using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                long size = stream.Length;
                if (size == 0) throw new IOException("图片仍在写入。");
                string key = FileKey(stream);
                if (expectedIdentity != null && key != expectedIdentity) return null;
                long stamp = file.LastWriteTimeUtc.Ticks;
                var old = ByPath(file.FullName);
                Photo displaced = null;
                if (old != null) {
                    bool hasIdentity = !string.IsNullOrEmpty(old.Identity);
                    if (hasIdentity && key.Length > 0 && old.Identity != key) {
                        if (!old.Missing) displaced = old;
                        old = null;
                    } else if (old.Missing && (!hasIdentity || key.Length == 0)) {
                        old = null;
                    } else if (key.Length == 0 && hasIdentity) {
                        key = old.Identity;
                    }
                }
                if (old == null && key.Length > 0) {
                    var matches = db.Run("SELECT " + Columns + " FROM photos p WHERE identity=?", key).Select(Row).ToList();
                    old = matches.FirstOrDefault(p => string.Equals(p.FilePath, file.FullName, StringComparison.OrdinalIgnoreCase));
                    if (old == null) {
                        var absent = matches.Where(p => !IsSameFile(p)).Take(2).ToList();
                        if (absent.Count == 1) old = absent[0];
                    }
                }
                if (old == null && expectedIdentity != null) return null;
                if (old != null && !old.Missing && old.FilePath == file.FullName && old.Stamp == stamp && old.Size == size && old.Identity == key) return old;

                string id = old?.Id ?? Guid.NewGuid().ToString("N");
                Action store = () => {
                    if (displaced != null) db.Run("UPDATE photos SET missing=1 WHERE id=?", displaced.Id);
                    if (old == null) db.Run("INSERT INTO photos(id,path,stamp,size,added,identity) VALUES(?,?,?,?,?,?)",
                        id, file.FullName, stamp, size, DateTime.UtcNow.Ticks, key);
                    else db.Run("UPDATE photos SET path=?,stamp=?,size=?,identity=?,missing=0 WHERE id=?",
                        file.FullName, stamp, size, key, id);
                };
                if (displaced != null && !inTransaction) db.Transaction(store);
                else store();
                written = true;
                return ById(id);
            }
        }

        // Keep write transactions short so browsing and other windows can interleave.
        const int ScanBatchSize = 32;
        bool IndexBatch(List<string> paths, CancellationToken token) {
            if (paths.Count > 1) {
                try {
                    lock (gate) using (fileLock.Enter()) {
                        bool changed = false;
                        db.Transaction(() => {
                            foreach (string path in paths) {
                                token.ThrowIfCancellationRequested();
                                bool written;
                                TrackFile(path, true, null, out written);
                                changed |= written;
                            }
                        });
                        if (changed) Changed();
                    }
                    return false;
                } catch (IOException) { }
                  catch (UnauthorizedAccessException) { }
                // Rollback covers the whole batch, including displaced originals. Retry
                // independently so a locked or incomplete file cannot block its neighbors.
            }
            bool retry = false;
            foreach (string path in paths) {
                token.ThrowIfCancellationRequested();
                try { Track(path); }
                catch (IOException) { retry = true; }
                catch (UnauthorizedAccessException) { }
            }
            return retry;
        }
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
        public bool Scan(CancellationToken token, bool verifyEveryRow = false){
            lock(gate)using(fileLock.Enter())Recover();
            bool retry=false;
            var previous=List("recent");
            // The fast path never writes. Anything not proven unchanged goes through the
            // existing locked reconciliation, which re-reads the current database row.
            var indexed = verifyEveryRow ? null : previous
                .Where(p => !p.Missing && p.Size > 0 && !string.IsNullOrEmpty(p.Identity))
                .ToDictionary(p => p.FilePath, StringComparer.Ordinal);
            var pending = new List<string>(ScanBatchSize);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var root in Roots())foreach(var path in Files(root)){
                token.ThrowIfCancellationRequested();if(!seen.Add(path))continue;
                try {
                    Photo snapshot;
                    if (indexed != null && indexed.TryGetValue(path, out snapshot) && MatchesIndexedFile(path, snapshot)) continue;
                    if (verifyEveryRow) { Track(path); continue; }
                } catch(IOException){retry=true;continue;}catch(UnauthorizedAccessException){continue;}
                pending.Add(path);
                if (pending.Count == ScanBatchSize) {
                    retry |= IndexBatch(pending, token);
                    pending.Clear();
                }
            }
            if (pending.Count > 0) retry |= IndexBatch(pending, token);
            var missingParents=new Dictionary<string,HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in previous){
                token.ThrowIfCancellationRequested();if(seen.Contains(p.FilePath))continue;
                try {
                    if (!ReconcileTrackedPath(p) || string.IsNullOrEmpty(p.Identity)) continue;
                    string dir=Path.GetDirectoryName(p.FilePath);
                    HashSet<string> identities;
                    if(!missingParents.TryGetValue(dir,out identities))missingParents[dir]=identities=new HashSet<string>();
                    identities.Add(p.Identity);
                } catch (IOException) { retry = true; } catch (UnauthorizedAccessException) { }
            }
            foreach(var group in missingParents){
                try {
                    foreach(var path in Directory.EnumerateFiles(group.Key)){
                        token.ThrowIfCancellationRequested();
                        if(!Supported(path)||seen.Contains(path))continue;
                        try { lock(gate) using(fileLock.Enter()) {
                            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                                var identity=FileKey(f);
                                if(group.Value.Contains(identity)) TrackFile(path, expectedIdentity: identity);
                            }
                        }} catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                } catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return retry;
        }

        bool ReconcileTrackedPath(Photo snapshot) { lock (gate) using (fileLock.Enter()) {
            var current = ById(snapshot.Id);
            if (current == null || current.FilePath != snapshot.FilePath || current.Identity != snapshot.Identity) return false;
            if (IsSameFile(current)) {
                if (!current.Missing || !string.IsNullOrEmpty(current.Identity))
                    TrackFile(current.FilePath, expectedIdentity: string.IsNullOrEmpty(current.Identity) ? null : current.Identity);
                return false;
            }
            MarkMissing(current);
            return true;
        } }
        static bool IsSameFile(Photo p) {
            try { using(var file=new FileStream(p.FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                return string.IsNullOrEmpty(p.Identity)||FileKey(file)==p.Identity;
            } catch(FileNotFoundException){return false;} catch(DirectoryNotFoundException){return false;}
        }
        void MarkMissing(Photo p){lock(gate){
            if(p.Missing)return;
            db.Run("UPDATE photos SET missing=1 WHERE id=?",p.Id);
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
                TrackFile(path, inTransaction: true);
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
            if(File.Exists(dest)||ByPath(dest, includeMissing: false)!=null)throw new IOException("目标中已有同名图片。");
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
        void FinishMove(string id,string dest){db.Transaction(delegate{db.Run("UPDATE photos SET path=?,identity='',missing=0,stamp=-1 WHERE id=?",dest,id);TrackFile(dest, inTransaction: true);db.Run("DELETE FROM pending WHERE id=?",id);});Changed();}
        public void Recycle(Photo p){lock(gate)using(fileLock.Enter()){
            if (p.DuplicateGroup > 0) {
                var current = ById(p.Id);
                if (current == null || current.Favorite != p.Favorite || string.IsNullOrEmpty(p.Identity) ||
                    !MatchesIndexedFile(p.FilePath, p))
                    throw new IOException("文件或收藏状态已变化，请重新比对。");
                // The active search may hide another path to the same original.
                if (db.Run("SELECT 1 FROM photos WHERE identity=? AND missing=0 AND id<>? LIMIT 1", p.Identity, p.Id).Count != 0)
                    throw new IOException("图库中存在同一文件的其他路径，未移到回收站。");
            }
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
        public void RememberTarget(string path){lock(gate){db.Run("INSERT OR REPLACE INTO recent VALUES(?,?)",path,DateTime.UtcNow.Ticks);Changed(gallery: false);}}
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
