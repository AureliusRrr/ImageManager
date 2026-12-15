using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace FrameShelf {
    internal enum GallerySort { Newest, Oldest, Name, Modified, Largest }
    internal enum FileAvailability { All, Available, Missing, Duplicates }

    // Presentation only: Windows may change logical sorting between releases.
    internal static class FileNameOrder {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int StrCmpLogicalW(string left, string right);

        internal static readonly IComparer<string> Logical = Comparer<string>.Create(StrCmpLogicalW);
    }

    internal static class GalleryQuery {
        // Parse once per edit. Match slices of the path without allocating a name or directory per photo.
        static IEnumerable<Func<string, bool>> ParseTerms(string search) {
            for (int i = 0; i < search.Length; i++) {
                if (char.IsWhiteSpace(search[i])) continue;
                int start = i;
                bool quoted = false;
                for (; i < search.Length; i++) {
                    if (search[i] == '"') quoted = !quoted;
                    else if (!quoted && char.IsWhiteSpace(search[i])) break;
                }
                string term = search.Substring(start, i - start).Replace("\"", "");
                if (term.Length == 0) continue;
                int colon = term.IndexOf(':');
                if (colon > 0 && colon < term.Length - 1) {
                    string value = term.Substring(colon + 1);
                    switch (term.Substring(0, colon).ToLowerInvariant()) {
                        case "name":
                            yield return path => path.IndexOf(value, FileStart(path), StringComparison.OrdinalIgnoreCase) >= 0;
                            continue;
                        case "folder":
                            yield return path => path.IndexOf(value, 0, FileStart(path), StringComparison.OrdinalIgnoreCase) >= 0;
                            continue;
                        case "ext":
                            string suffix = value.StartsWith(".", StringComparison.Ordinal) ? value : "." + value;
                            yield return path => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
                            continue;
                    }
                }
                yield return path => path.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        static int FileStart(string path) {
            return Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/')) + 1;
        }

        static bool Matches(string path, Func<string, bool>[] terms) {
            foreach (var term in terms)
                if (!term(path)) return false;
            return true;
        }

        public static List<Photo> Apply(List<Photo> photos, string search, GallerySort sort, FileAvailability availability) {
            var terms = ParseTerms(search).ToArray();
            if (terms.Length == 0 && sort == GallerySort.Newest && availability == FileAvailability.All) return photos;

            IEnumerable<Photo> result = photos;
            if (availability != FileAvailability.All)
                result = result.Where(photo => photo.Missing == (availability == FileAvailability.Missing));
            if (terms.Length > 0)
                result = result.Where(photo => Matches(photo.FilePath, terms));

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
