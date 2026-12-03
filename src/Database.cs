using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FrameShelf {
    // Windows 11 ships the UTF-16 SQLite interface in winsqlite3.dll.
    internal sealed class Database : IDisposable {
        const string Dll = "winsqlite3.dll";
        IntPtr handle;
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string file, out IntPtr db);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt, int index, string value, int length, IntPtr destructor);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Ansi)] static extern IntPtr sqlite3_backup_init(IntPtr dest,string destName,IntPtr src,string srcName);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_step(IntPtr backup, int pages);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_finish(IntPtr backup);

        public Database(string path, bool readOnly = false) {
            int result = readOnly
                ? sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path + "\0"), out handle, 1, IntPtr.Zero)
                : sqlite3_open16(path, out handle);
            if(result!=0) { string error=Error(); Dispose(); throw new IOException(error); }
            sqlite3_busy_timeout(handle, 3000);
            Run("PRAGMA foreign_keys=ON");
        }
        string Error() { return Marshal.PtrToStringUni(sqlite3_errmsg16(handle)); }
        public List<string[]> Run(string sql, params object[] args) {
            var rows = new List<string[]>();
            IntPtr stmt;
            if(sqlite3_prepare16_v2(handle,sql,-1,out stmt,IntPtr.Zero)!=0) throw new IOException(Error());
            try {
                for(int i=0;i<args.Length;i++) {
                    string value = Convert.ToString(args[i], System.Globalization.CultureInfo.InvariantCulture);
                    if(sqlite3_bind_text16(stmt,i+1,value,value.Length*2,new IntPtr(-1))!=0) throw new IOException(Error());
                }
                int result;
                while((result=sqlite3_step(stmt))==100) {
                    string[] row=new string[sqlite3_column_count(stmt)];
                    for(int c=0;c<row.Length;c++) row[c]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,c));
                    rows.Add(row);
                }
                if(result!=101) throw new IOException(Error());
            } finally { sqlite3_finalize(stmt); }
            return rows;
        }
        public void Transaction(Action body) {
            Run("BEGIN IMMEDIATE");
            try { body(); Run("COMMIT"); } catch { Run("ROLLBACK"); throw; }
        }
        public void CopyTo(Database destination) {
            IntPtr b=sqlite3_backup_init(destination.handle,"main",handle,"main");
            if(b==IntPtr.Zero) throw new IOException(destination.Error());
            int result=sqlite3_backup_step(b,-1);
            int finish=sqlite3_backup_finish(b);
            if(result!=101 || finish!=0) throw new IOException(destination.Error());
        }
        public void Dispose() { if(handle!=IntPtr.Zero){sqlite3_close(handle);handle=IntPtr.Zero;} }
    }
}
