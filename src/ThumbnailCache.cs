using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace FrameShelf {
    // Owned by a window. All lookups and inserts run on its dispatcher.
    internal sealed class ThumbnailCache {
        readonly string root;
        readonly long budget;
        long used;
        const int MaxEntries = 192;
        readonly LinkedList<Entry> recent = new LinkedList<Entry>();
        readonly Dictionary<string, LinkedListNode<Entry>> entries = new Dictionary<string, LinkedListNode<Entry>>();

        sealed class Entry {
            internal string Id, Path, Identity;
            internal long Stamp, Size, Bytes;
            internal int Edge;
            internal BitmapSource Image;

            internal bool Matches(Photo photo) {
                return Path == photo.FilePath && Identity == photo.Identity &&
                    Stamp == photo.Stamp && Size == photo.Size;
            }
        }

        internal ThumbnailCache(string root, long budget = 32L * 1024 * 1024) {
            this.root = root;
            this.budget = budget;
        }

        internal async Task<BitmapSource> Load(Photo photo, CancellationToken token, int edge=320) {
            edge=Imaging.ThumbnailTier(edge);
            token.ThrowIfCancellationRequested();
            // External files have no stable library id. Missing files may need a legacy preview.
            if (photo.Id == null || photo.Missing)
                return await Imaging.LoadThumbnail(photo, root, token,edge);

            LinkedListNode<Entry> node;
            if (entries.TryGetValue(photo.Id, out node) && node.Value.Matches(photo) && node.Value.Edge>=edge) {
                recent.Remove(node);
                recent.AddFirst(node);
                return node.Value.Image;
            }

            var entry = new Entry { Id = photo.Id, Path = photo.FilePath, Identity = photo.Identity,
                Stamp = photo.Stamp, Size = photo.Size, Edge=edge };
            var image = await Imaging.LoadGalleryThumbnail(photo, root, token,edge);
            token.ThrowIfCancellationRequested();
            if (image == null || !image.IsFrozen || !entry.Matches(photo)) return image;

            entry.Image = image;
            // Charge at least a 32-bit surface, including for indexed and grayscale images.
            entry.Bytes = (long)image.PixelWidth * image.PixelHeight * Math.Max(4, (image.Format.BitsPerPixel + 7) / 8);
            if (entry.Bytes > budget) return image;
            if (entries.TryGetValue(entry.Id, out node)) {
                // A slower low-resolution request must not evict a newer high-resolution result.
                if(node.Value.Matches(photo) && node.Value.Edge>=edge) {
                    recent.Remove(node);recent.AddFirst(node);return node.Value.Image;
                }
                if(node.Value.Stamp>entry.Stamp)return image;
                Remove(node);
            }
            while (used + entry.Bytes > budget || entries.Count >= MaxEntries) Remove(recent.Last);
            entries.Add(entry.Id, recent.AddFirst(entry));
            used += entry.Bytes;
            return image;
        }

        void Remove(LinkedListNode<Entry> node) {
            recent.Remove(node);
            entries.Remove(node.Value.Id);
            used -= node.Value.Bytes;
        }
    }
}
