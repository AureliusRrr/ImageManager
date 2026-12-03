using System;
using System.IO;
using System.Runtime.InteropServices;

namespace FrameShelf {
    internal static class ShellFiles {
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation {
            void Advise(IntPtr sink,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr window);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr folder);
            void CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr folder);
            void DeleteItem(IntPtr item,IntPtr sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder,uint attributes,IntPtr name,IntPtr template,IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
        public static void Recycle(string path){
            if(!File.Exists(path))throw new FileNotFoundException("找不到原文件。",path);
            var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            IntPtr item=IntPtr.Zero;Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            try{SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                op.SetOperationFlags(0x00080000|0x20000000|0x4000|0x0004);
                op.DeleteItem(item,IntPtr.Zero);op.PerformOperations();bool aborted;op.GetAnyOperationsAborted(out aborted);
                if(aborted||File.Exists(path))throw new IOException("文件未移到回收站。");
            }finally{if(item!=IntPtr.Zero)Marshal.Release(item);Marshal.FinalReleaseComObject(op);}
        }
    }
}
