using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace FrameShelf {
    internal sealed class DuplicateSearch {
        internal readonly List<Photo> Photos = new List<Photo>();
        internal int Groups { get; private set; }
        internal int Skipped { get; private set; }

        internal static DuplicateSearch Run(List<Photo> candidates, CancellationToken token, IProgress<int> progress = null) {
            token.ThrowIfCancellationRequested();
            var result = new DuplicateSearch();
            var repeatedSizes = new HashSet<long>(candidates.Where(p => !p.Missing && p.Size > 0)
                .GroupBy(p => p.Size).Where(g => g.Count() > 1).Select(g => g.Key));
            var groups = new Dictionary<string, List<Photo>>();
            var ordered = new List<List<Photo>>();
            var buffer = new byte[64 * 1024];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int scanned = 0;
            using (var hash = SHA256.Create()) {
                foreach (var photo in candidates) {
                    token.ThrowIfCancellationRequested();
                    if (photo.Missing || !repeatedSizes.Contains(photo.Size)) continue;
                    string digest;
                    try { digest = ReadDigest(photo, hash, buffer, token); }
                    catch (IOException) { digest = null; }
                    catch (UnauthorizedAccessException) { digest = null; }
                    scanned++;
                    if (progress != null && clock.ElapsedMilliseconds >= 200) {
                        progress.Report(scanned);
                        clock.Restart();
                    }
                    if (digest == null) { result.Skipped++; continue; }
                    List<Photo> matches;
                    if (!groups.TryGetValue(digest, out matches)) {
                        matches = new List<Photo>();
                        groups.Add(digest, matches);
                        ordered.Add(matches);
                    }
                    matches.Add(photo);
                }
            }
            // Keep the selected sort order both within groups and among their first members.
            foreach (var matches in ordered) {
                if (matches.Count < 2) continue;
                result.Groups++;
                foreach (var photo in matches) result.Photos.Add(photo.InDuplicateGroup(result.Groups));
            }
            return result;
        }

        static string ReadDigest(Photo photo, HashAlgorithm hash, byte[] buffer, CancellationToken token) {
            using (var stream = new FileStream(photo.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                buffer.Length, FileOptions.SequentialScan)) {
                // Validate the open handle, not a separate path lookup that could race a replacement.
                if (!Library.MatchesIndexedFile(stream, photo)) return null;
                hash.Initialize();
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0) {
                    token.ThrowIfCancellationRequested();
                    hash.TransformBlock(buffer, 0, count, null, 0);
                }
                hash.TransformFinalBlock(buffer, 0, 0);
                return Convert.ToBase64String(hash.Hash);
            }
        }
    }
}
