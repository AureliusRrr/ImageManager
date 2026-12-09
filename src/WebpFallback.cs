using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrameShelf {
    internal static class WebpFallback {
        const string LibraryName = "FrameShelfWebp.dll";
        const int MaxInput = 256 * 1024 * 1024;
        const int MaxPixels = 128 * 1024 * 1024;
        const DllImportSearchPath Search = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32;

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        static extern int frameshelf_webp_info([In] byte[] bytes, UIntPtr length, out int width, out int height);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(Search)]
        static extern int frameshelf_webp_decode([In] byte[] bytes, UIntPtr length, int width, int height, [Out] byte[] pixels, UIntPtr capacity);

        internal static BitmapSource Decode(string path, int maxEdge, out Size originalSize) {
            byte[] bytes;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new BinaryReader(stream)) {
                long length = stream.Length;
                if (length <= 0 || length > MaxInput) throw InvalidImage();
                bytes = reader.ReadBytes((int)length);
                if (bytes.Length != length) throw InvalidImage();
            }
            var lengthArg = new UIntPtr((uint)bytes.Length);
            int width, height;
            if (frameshelf_webp_info(bytes, lengthArg, out width, out height) == 0 || width <= 0 || height <= 0)
                throw InvalidImage();
            originalSize = new Size(width, height);
            int edge = Math.Max(width, height);
            if (maxEdge > 0 && edge > maxEdge) {
                width = Math.Max(1, (int)((width * (long)maxEdge + edge / 2) / edge));
                height = Math.Max(1, (int)((height * (long)maxEdge + edge / 2) / edge));
            }
            if ((long)width * height > MaxPixels) throw InvalidImage();
            int stride = checked(width * 4);
            var pixels = new byte[checked(stride * height)];
            if (frameshelf_webp_decode(bytes, lengthArg, width, height, pixels, new UIntPtr((uint)pixels.Length)) == 0)
                throw InvalidImage();
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            bitmap.Freeze();
            return bitmap;
        }

        static FileFormatException InvalidImage() {
            return new FileFormatException("无法读取静态 WebP 图片。");
        }
    }
}
