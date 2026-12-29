// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace AnimeOrganizer
{
    internal sealed class MergePreview
    {
        internal readonly List<CoverageLine> Lines = new List<CoverageLine>();
        internal readonly string Summary;

        internal static List<Row> Peers(Row selected, IEnumerable<Row> rows)
        {
            return rows.Where(row => row != selected &&
                (string.Equals(row.FolderPath, selected.ScanTargetPath, Organizer.PathComparison) ||
                 row.HasDuplicateMergeConflict && string.Equals(row.ScanTargetPath, selected.ScanTargetPath,
                     Organizer.PathComparison)))
                .OrderByDescending(row => string.Equals(row.FolderPath, selected.ScanTargetPath, Organizer.PathComparison))
                .ToList();
        }

        private static ILookup<string, Entry> Videos(string folder, CancellationToken token)
        {
            return Organizer.Inventory(folder, token).Where(entry => !entry.Directory && Organizer.IsVideo(entry.Relative))
                .ToLookup(entry => Organizer.IsSupplement(entry.Relative) ? "Bonus: " + entry.Relative :
                    DuplicateComparison.EpisodeKey(entry.Relative), Organizer.PathComparer);
        }

        internal MergePreview(Row left, Row right, bool readMetadata, CancellationToken token, IProgress<string> progress)
            : this(left.FolderPath, right.FolderPath, readMetadata, token, progress,
                left.EpisodeResults.ToDictionary(item => item.File, StringComparer.Ordinal),
                right.EpisodeResults.ToDictionary(item => item.File, StringComparer.Ordinal))
        {
        }

        // A merge preview reads a new inventory. Never label a changed or ambiguous file with a scan value.
        private static EpisodeResult MatchEpisode(List<Entry> files, Dictionary<string, EpisodeResult> scanned)
        {
            EpisodeResult item;
            if (files.Count != 1 || scanned == null || !scanned.TryGetValue(files[0].Relative, out item)) return null;
            var file = files[0];
            return item.Entry.Length == file.Length && item.Entry.Written == file.Written &&
                item.Entry.Created == file.Created ? item : null;
        }

        internal MergePreview(string left, string right, bool readMetadata, CancellationToken token, IProgress<string> progress)
            : this(left, right, readMetadata, token, progress, null, null)
        {
        }

        private MergePreview(string left, string right, bool readMetadata, CancellationToken token, IProgress<string> progress,
            Dictionary<string, EpisodeResult> leftScan, Dictionary<string, EpisodeResult> rightScan)
        {
            var a = Videos(left, token);
            var b = Videos(right, token);
            var keys = a.Select(group => group.Key).Union(b.Select(group => group.Key), Organizer.PathComparer)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray();
            for (int i = 0; i < keys.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                string key = keys[i];
                var first = a[key].ToList();
                var second = b[key].ToList();
                var line = new CoverageLine
                {
                    Episode = key.StartsWith("~") ? "Filename · " + key.Substring(1) : key,
                    Left = Describe(first), Right = Describe(second),
                    LeftEpisode = MatchEpisode(first, leftScan), RightEpisode = MatchEpisode(second, rightScan)
                };
                if (first.Count == 0) line.Result = "Only on right";
                else if (second.Count == 0) line.Result = "Only on left";
                else if (first.Count > 1 || second.Count > 1) line.Result = "Multiple candidates";
                else
                {
                    if (progress != null) progress.Report(string.Format(CultureInfo.CurrentCulture,
                        "Comparing {0} ({1:N0} of {2:N0})…", line.Episode, i + 1, keys.Length));
                    try { ComparePair(line, left, first[0], right, second[0], readMetadata, token); }
                    catch (Exception ex)
                    {
                        if (!Organizer.FilesystemError(ex)) throw;
                        line.Result = "Unverified";
                        line.Episode += Environment.NewLine + ex.Message;
                    }
                }
                Lines.Add(line);
            }
            Summary = Lines.Count == 0 ? "Neither folder contains recognized video files." :
                string.Join("   ·   ", Lines.GroupBy(line => line.Result)
                    .Select(group => group.Key + " (" + group.Count().ToString("N0") + ")"));
        }

        private static string Describe(List<Entry> entries)
        {
            return entries.Count == 0 ? "—" : string.Join(Environment.NewLine, entries.Select(entry =>
                entry.Relative + "  (" + entry.Length.ToString("N0") + " bytes)"));
        }

        private static void ComparePair(CoverageLine line, string left, Entry first, string right, Entry second,
            bool readMetadata, CancellationToken token)
        {
            string leftPath = Path.Combine(left, first.Relative);
            string rightPath = Path.Combine(right, second.Relative);
            using (var a = File.OpenRead(leftPath))
            using (var b = File.OpenRead(rightPath))
            {
                if (a.Length != first.Length || b.Length != second.Length ||
                    File.GetLastWriteTimeUtc(leftPath) != first.Written || File.GetLastWriteTimeUtc(rightPath) != second.Written)
                    throw new IOException("A file changed during the preview. Reopen the preview to compare it again.");
                if (a.Length == b.Length && Organizer.Hash(a, token).SequenceEqual(Organizer.Hash(b, token)))
                {
                    line.Result = "Identical";
                    return;
                }
                line.Result = "Different files";
                if (!readMetadata) return;
                token.ThrowIfCancellationRequested();
                var aVideo = MediaMetadata.VideoProperties(leftPath);
                var bVideo = MediaMetadata.VideoProperties(rightPath);
                string[] units = { "", " px wide", " px high", "-bit", " video stream bytes" };
                for (int i = 0; i < units.Length; i++)
                {
                    if (string.IsNullOrEmpty(aVideo[i]) || string.IsNullOrEmpty(bVideo[i]) || aVideo[i] == bVideo[i]) continue;
                    line.Result = "Different encodes";
                    line.Left += Environment.NewLine + aVideo[i] + units[i];
                    line.Right += Environment.NewLine + bVideo[i] + units[i];
                }
            }
        }
    }
}
