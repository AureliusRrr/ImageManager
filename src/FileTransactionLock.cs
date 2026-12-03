using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace FrameShelf {
    // Explorer can open a second window in another process. Keep filesystem calls and
    // their SQLite journal updates in order, including recovery after process exit.
    internal sealed class FileTransactionLock : IDisposable {
        readonly Mutex mutex;
        public FileTransactionLock(string libraryDirectory) {
            byte[] path = Encoding.UTF8.GetBytes(Path.GetFullPath(libraryDirectory).TrimEnd('\\').ToUpperInvariant());
            using(var hash=SHA256.Create())
                mutex=new Mutex(false,@"Local\FrameShelf.Files."+BitConverter.ToString(hash.ComputeHash(path)).Replace("-",""));
        }
        public IDisposable Enter(){
            try { mutex.WaitOne(); } catch(AbandonedMutexException) { /* Ownership transfers to this thread. */ }
            return new Lease(mutex);
        }
        sealed class Lease : IDisposable {
            readonly Mutex owner;
            public Lease(Mutex owner){this.owner=owner;}
            public void Dispose(){owner.ReleaseMutex();}
        }
        public void Dispose(){mutex.Dispose();}
    }
}
