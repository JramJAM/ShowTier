// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;

namespace AnimeOrganizer
{
    [DataContract]
    internal sealed class CachedDuration
    {
        [DataMember] public string Path;
        [DataMember] public long Length;
        [DataMember] public long Written;
        [DataMember] public long Created;
        [DataMember] public decimal Milliseconds;
        [DataMember] public long LastUsed;
    }

    internal sealed class MediaCache
    {
        private const int EntryLimit = 150000;
        private readonly string path;
        private readonly Dictionary<string, CachedDuration> durations = new Dictionary<string, CachedDuration>(StringComparer.Ordinal);
        private readonly object sync = new object();
        private bool dirty;
        private int hits;

        public int Hits { get { lock (sync) return hits; } }

        public MediaCache(string path)
        {
            this.path = path;
            try
            {
                if (!File.Exists(path)) return;
                var saved = LocalData.Read<List<CachedDuration>>(path);
                if (saved == null) return;
                foreach (var entry in saved)
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.Path) && entry.Milliseconds > 0)
                        durations[entry.Path] = entry;
            }
            catch (Exception ex)
            {
                if (!Organizer.FilesystemError(ex) && !(ex is SerializationException) && !(ex is System.Xml.XmlException)) throw;
            }
        }

        public decimal? ReadDuration(string file, Entry snapshot, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (sync)
            {
                CachedDuration cached;
                if (durations.TryGetValue(file, out cached) && cached.Length == snapshot.Length &&
                    cached.Written == snapshot.Written.Ticks && cached.Created == snapshot.Created.Ticks)
                {
                    hits++;
                    cached.LastUsed = DateTime.UtcNow.Ticks;
                    return cached.Milliseconds;
                }
            }
            // A cache miss reads the video outside the lock so show workers can probe concurrently.
            var duration = MediaMetadata.ReadDurationMilliseconds(file);
            token.ThrowIfCancellationRequested();
            var current = new FileInfo(file);
            if (!duration.HasValue || !current.Exists || current.Length != snapshot.Length ||
                current.LastWriteTimeUtc != snapshot.Written || current.CreationTimeUtc != snapshot.Created ||
                (current.Attributes & FileAttributes.ReparsePoint) != 0)
                return null;
            lock (sync)
            {
                durations[file] = new CachedDuration
                {
                    Path = file, Length = snapshot.Length, Written = snapshot.Written.Ticks,
                    Created = snapshot.Created.Ticks, Milliseconds = duration.Value, LastUsed = DateTime.UtcNow.Ticks
                };
                dirty = true;
            }
            return duration;
        }

        public void Save()
        {
            lock (sync)
            {
                if (!dirty) return;
                try
                {
                    var entries = durations.Values.OrderByDescending(entry => entry.LastUsed).Take(EntryLimit).ToList();
                    LocalData.Write(path, entries);
                    dirty = false;
                }
                catch (Exception ex)
                {
                    if (!Organizer.FilesystemError(ex) && !(ex is SerializationException)) throw;
                }
            }
        }
    }
}
