using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace FrameShelf {
    internal sealed class DuplicateSearch {
        internal readonly List<Photo> Photos = new List<Photo>();
        // A completed search is a snapshot. Sorting changes its presentation only.
        readonly List<string> digests = new List<string>();
        internal readonly List<Photo> ExtraCopies = new List<Photo>();
        internal int Groups { get { return digests.Count; } }
        internal int Skipped { get; private set; }

        internal static DuplicateSearch Run(List<Photo> candidates, CancellationToken token, IProgress<int> progress = null,
            HashSet<string> indexedAliases = null) {
            token.ThrowIfCancellationRequested();
            var result = new DuplicateSearch();
            var repeatedSizes = new HashSet<long>(candidates.Where(p => !p.Missing && p.Size > 0)
                .GroupBy(p => p.Size).Where(g => g.Count() > 1).Select(g => g.Key));
            // More than one indexed path may resolve to the same on-disk file (for example a junction).
            // A path alias is not an independent backup, so leave every ambiguous row out of cleanup.
            var aliases = new HashSet<string>(candidates.Where(p => !p.Missing && !string.IsNullOrEmpty(p.Identity))
                .GroupBy(p => p.Identity, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key),
                StringComparer.Ordinal);
            var groups = new Dictionary<string, List<Photo>>();
            if (indexedAliases != null) aliases.UnionWith(indexedAliases);
            var ordered = new List<string>();
            var buffer = new byte[64 * 1024];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int scanned = 0;
            using (var hash = SHA256.Create()) {
                foreach (var photo in candidates) {
                    token.ThrowIfCancellationRequested();
                    if (photo.Missing || !repeatedSizes.Contains(photo.Size)) continue;
                    if (string.IsNullOrEmpty(photo.Identity) || aliases.Contains(photo.Identity)) {
                        result.Skipped++;
                        continue;
                    }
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
                        ordered.Add(digest);
                    }
                    matches.Add(photo);
                }
            }
            // Keep the selected sort order both within groups and among their first members.
            foreach (var digest in ordered) {
                token.ThrowIfCancellationRequested();
                var matches = groups[digest];
                if (matches.Count >= 2) result.AddGroup(digest, matches);
            }
            return result;
        }

        void AddGroup(string digest, IEnumerable<Photo> matches) {
            digests.Add(digest);
            bool hasFavorite = matches.Any(p => p.Favorite);
            bool first = true;
            foreach (var photo in matches) {
                var copy = photo.InDuplicateGroup(Groups);
                Photos.Add(copy);
                if (!copy.Favorite && (hasFavorite || !first)) ExtraCopies.Add(copy);
                first = false;
            }
        }

        // Only sort the matched subset. Starting from the indexed page keeps stable
        // tie-breaking consistent with GalleryQuery, even after repeated sort changes.
        internal DuplicateSearch Reorder(List<Photo> page, GallerySort sort) {
            var result = new DuplicateSearch { Skipped = Skipped };
            var membership = Photos.ToDictionary(p => p.Id, p => p.DuplicateGroup);
            var matches = page.Where(p => membership.ContainsKey(p.Id)).ToList();
            var ordered = GalleryQuery.Apply(matches, "", sort, FileAvailability.All);
            foreach (var group in ordered.GroupBy(p => membership[p.Id]))
                result.AddGroup(digests[group.Key - 1], group);
            return result;
        }
        // Group numbers depend on the presentation order. Compare via the digest instead.
        internal bool SameReview(DuplicateSearch other) {
            if (other == null || other.Photos.Count != Photos.Count) return false;
            var snapshots = other.Photos.ToDictionary(p => p.Id);
            foreach (var photo in Photos) {
                Photo previous;
                if (!snapshots.TryGetValue(photo.Id, out previous) ||
                    photo.Favorite != previous.Favorite || photo.Identity != previous.Identity ||
                    photo.FilePath != previous.FilePath ||
                    digests[photo.DuplicateGroup - 1] != other.digests[previous.DuplicateGroup - 1]) return false;
            }
            return true;
        }
        // A selected file may have changed since the scan. Re-read its contents and
        // at least one unselected copy in each partially selected group before recycling.
        internal void VerifyForRecycle(List<Photo> selected, CancellationToken token, IProgress<int> progress = null) {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ids = new HashSet<string>(selected.Select(p => p.Id));
            var buffer = new byte[64 * 1024];
            using (var hash = SHA256.Create()) {
                foreach (var group in Photos.GroupBy(p => p.DuplicateGroup)) {
                    token.ThrowIfCancellationRequested();
                    if (!group.Any(p => ids.Contains(p.Id))) continue;
                    var identities = new HashSet<string>(StringComparer.Ordinal);
                    if (group.Any(p => string.IsNullOrEmpty(p.Identity) || !identities.Add(p.Identity)))
                        throw new IOException("检测到同一文件的多个路径，请重新比对。");
                    string expected = digests[group.Key - 1];
                    bool hasKeeper = false, verifiedKeeper = false;
                    foreach (var photo in group) {
                        token.ThrowIfCancellationRequested();
                        if (ids.Contains(photo.Id)) {
                            if (ReadDigest(photo, hash, buffer, token) != expected)
                                throw new IOException("所选图片已变化，请重新比对。");
                            ids.Remove(photo.Id);
                            if (progress != null && clock.ElapsedMilliseconds >= 120) {
                                progress.Report(selected.Count - ids.Count);
                                clock.Restart();
                            }
                        } else if (!verifiedKeeper) {
                            hasKeeper = true;
                            try { verifiedKeeper = ReadDigest(photo, hash, buffer, token) == expected; }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                    }
                    if (hasKeeper && !verifiedKeeper)
                        throw new IOException("第 " + group.Key + " 组的保留图片已变化或无法读取，请重新比对。");
                }
            }
            if (ids.Count > 0) throw new IOException("重复图片列表已更新，请重新选择。");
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
