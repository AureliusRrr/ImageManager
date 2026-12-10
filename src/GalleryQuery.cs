using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace FrameShelf {
    internal enum GallerySort { Newest, Oldest, Name, Modified, Largest }
    internal enum FileAvailability { All, Available, Missing }

    // Presentation only: Windows may change logical sorting between releases.
    internal static class FileNameOrder {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int StrCmpLogicalW(string left, string right);

        internal static readonly IComparer<string> Logical = Comparer<string>.Create(StrCmpLogicalW);
    }

    internal static class GalleryQuery {
        public static List<Photo> Apply(List<Photo> photos, string search, GallerySort sort, FileAvailability availability) {
            var terms = search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0 && sort == GallerySort.Newest && availability == FileAvailability.All) return photos;

            IEnumerable<Photo> result = photos;
            if (availability != FileAvailability.All)
                result = result.Where(photo => photo.Missing == (availability == FileAvailability.Missing));
            if (terms.Length > 0)
                result = result.Where(photo => terms.All(term => photo.FilePath.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));

            // The library already orders newest first. LINQ's stable sorting keeps that order for ties.
            switch (sort) {
                case GallerySort.Oldest: result = result.OrderBy(photo => photo.Added); break;
                case GallerySort.Name: result = result.OrderBy(photo => photo.Name, FileNameOrder.Logical); break;
                case GallerySort.Modified: result = result.OrderByDescending(photo => photo.Stamp); break;
                case GallerySort.Largest: result = result.OrderByDescending(photo => photo.Size); break;
            }
            return result.ToList();
        }
    }
}
