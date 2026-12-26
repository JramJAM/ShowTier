// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AnimeOrganizer
{
    // Snapshot all checked rows before confirmation, including those hidden by
    // the current filter. Only the filesystem work runs off the UI thread.
    internal sealed class MoveBatch
    {
        private readonly Row[] pending;
        public int Count { get { return pending.Length; } }
        public int Moved { get; private set; }
        public int Failed { get; private set; }
        public bool Canceled { get; private set; }

        public MoveBatch(IEnumerable<Row> rows)
        {
            pending = rows.Where(row => row.CanSelect && row.SelectedForMove).ToArray();
        }

        public string Breakdown
        {
            get
            {
                return string.Join(Environment.NewLine, Organizer.Tiers.Select(tier =>
                    tier + ": " + pending.Count(row => row.Destination == tier)));
            }
        }

        public string Summary
        {
            get
            {
                return Canceled
                    ? string.Format(CultureInfo.CurrentCulture, "Canceled. {0:N0} moved · {1:N0} failed · {2:N0} pending.",
                        Moved, Failed, Count - Moved - Failed)
                    : string.Format(CultureInfo.CurrentCulture, "Finished. {0:N0} moved · {1:N0} failed.", Moved, Failed);
            }
        }

        public async Task ApplyAsync(string[] roots, MoveHistory history, CancellationToken token,
            IProgress<string> progress, Action<int> updated = null)
        {
            string batch = Guid.NewGuid().ToString("N");
            try
            {
                await Task.Run(() => Organizer.ValidateRoots(roots), token);
                foreach (var row in pending)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report(string.Format(CultureInfo.CurrentCulture, "Moving {0:N0} of {1:N0} · {2}",
                        Moved + Failed + 1, Count, row.Show));
                    try
                    {
                        await Task.Run(() => history.RecordMove(row, batch, token, progress), token);
                        row.Detail = "Moved to " + row.TargetPath;
                        row.Status = "Moved";
                        Moved++;
                    }
                    catch (Exception ex)
                    {
                        if (!Organizer.FilesystemError(ex)) throw;
                        row.Detail = ex.Message;
                        row.Status = "Failed";
                        Failed++;
                    }
                    row.SelectedForMove = false;
                    if (updated != null) updated(Moved + Failed);
                }
            }
            catch (OperationCanceledException) { Canceled = true; }
        }
    }

    [DataContract]
    internal sealed class Preset
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string[] Paths { get; set; }
        [DataMember(EmitDefaultValue = false)] public TierCriteria Criteria { get; set; }
        [DataMember(EmitDefaultValue = false)] public TierCriteria BitrateCriteria { get; set; }
        [DataMember(EmitDefaultValue = false)] public SortingMode Mode { get; set; }
        [DataMember(EmitDefaultValue = false)] public int ParallelShows { get; set; }
    }

    internal enum SortingMode { FileSize, Bitrate }

    [DataContract]
    internal sealed class TierCriteria
    {
        public const decimal BytesPerGb = 1000000000m;
        public const decimal BitsPerMegabit = 1000000m;
        public static readonly TierCriteria DefaultSize = new TierCriteria(4000000000L, 2000000000L, 4000000000L, 2000000000L);
        public static readonly TierCriteria DefaultBitrate = new TierCriteria(40000000L, 20000000L, 40000000L, 20000000L);

        [DataMember] public long GigasOver { get; private set; }
        [DataMember] public long HighMin { get; private set; }
        [DataMember] public long HighMax { get; private set; }
        [DataMember] public long LowUnder { get; private set; }

        public TierCriteria(long gigasOver, long highMin, long highMax, long lowUnder)
        {
            GigasOver = gigasOver;
            HighMin = highMin;
            HighMax = highMax;
            LowUnder = lowUnder;
        }

        public string ValidationError()
        {
            if (GigasOver < 0 || HighMin < 0 || HighMax < 0 || LowUnder < 0)
                return "Limits must be zero or greater.";
            if (HighMin > HighMax)
                return "High's minimum must be less than or equal to its maximum.";
            if (LowUnder > HighMin)
                return "Low overlaps a higher tier. Set Low's limit at or below High's minimum.";
            if (HighMax > GigasOver)
                return "High overlaps Gigas. Set High's maximum at or below Gigas's cutoff.";
            return null;
        }
    }

    [DataContract]
    internal sealed class Settings
    {
        [DataMember] public List<Preset> Presets;
        [DataMember] public string Selected;

        public static readonly string FilePath = Path.Combine(LocalData.Root, "presets.json");

        public static Settings Load()
        {
            if (File.Exists(FilePath))
            {
                var settings = LocalData.Read<Settings>(FilePath);
                if (settings == null || settings.Presets == null || settings.Presets.Any(p =>
                    p == null || string.IsNullOrWhiteSpace(p.Name) || p.Paths == null ||
                    (p.Paths.Length != Organizer.Tiers.Length && p.Paths.Length != Organizer.SourceNames.Length) ||
                    p.Paths.Any(path => path == null)))
                    throw new InvalidDataException("The preset file contains incomplete data.");
                return settings;
            }
            return Defaults();
        }

        public static Settings Defaults()
        {
            return new Settings
            {
                Selected = "Anime Library",
                Presets = new List<Preset> { new Preset
                {
                    Name = "Anime Library",
                    Paths = new[] { string.Empty, string.Empty, string.Empty }
                }}
            };
        }

        public void Save()
        {
            LocalData.Write(FilePath, this);
        }
    }

    internal sealed class Row : INotifyPropertyChanged
    {
        private string status;
        private bool selectedForMove;
        public event PropertyChangedEventHandler PropertyChanged;

        public string Show { get; set; }
        public bool HasDuplicateFolder { get; set; }
        public bool HasDuplicateMergeConflict { get { return ScanHasDuplicateMergeConflict && !IsManualMove; } }
        public bool IsEmptyFolder { get; set; }
        public string Current { get; set; }
        private string destination;
        public string Destination
        {
            get { return destination; }
            set
            {
                if (destination == value) return;
                destination = value;
                Notify("Destination");
                Notify("ChangesTier");
            }
        }
        public bool ChangesTier
        {
            get { return Status != "Review" && Current != Destination && Organizer.Tiers.Contains(Destination); }
        }
        public string Status
        {
            get { return status; }
            set
            {
                if (status == value) return;
                status = value;
                Notify("Status");
                Notify("ChangesTier");
                Notify("CanSelect");
                Notify("Decision");
                Notify("Note");
                Notify("HasDuplicateMergeConflict");
            }
        }
        public bool CanSelect { get { return Status == "Move"; } }
        public string Decision { get { return CanSelect && IsManualMove ? "Manual move" : Status; } }
        public string Note
        {
            get
            {
                if (Status == "Moved") return "Moved to " + Destination + ".";
                if (Status == "Failed") return "Move failed. See details.";
                if (CanSelect && IsManualMove) return "Manual move to " + Destination + ".";
                if (HasDuplicateMergeConflict) return "Same-name folders would merge.";
                return ScanNote ?? Detail;
            }
        }
        public bool SelectedForMove
        {
            get { return selectedForMove; }
            set
            {
                if (selectedForMove == value) return;
                selectedForMove = value;
                Notify("SelectedForMove");
            }
        }
        public string Detail { get; set; }
        public int Episodes { get; set; }
        public int Gigas { get; set; }
        public int High { get; set; }
        public int Low { get; set; }
        internal string SourcePath;
        internal string TargetPath;
        internal string FolderPath { get { return Status == "Moved" ? TargetPath : SourcePath; } }
        internal string Library { get { return Status == "Moved" ? Destination : Current; } }
        internal List<Entry> Snapshot;
        internal string ScanReason;
        internal string ScanNote;
        internal string ScanDestination;
        internal string ScanTargetPath;
        internal bool ScanHasDuplicateMergeConflict;
        internal bool IsManualMove;
        internal bool CanOverride { get { return Status == "Review" || CanSelect && IsManualMove; } }
        internal decimal TotalBytes;
        internal readonly List<EpisodeResult> EpisodeResults = new List<EpisodeResult>();

        private void Notify(string property)
        {
            var changed = PropertyChanged;
            if (changed != null) changed(this, new PropertyChangedEventArgs(property));
        }
    }

    internal sealed class EpisodeResult
    {
        public string File { get { return Entry.Relative; } }
        public string Size { get { return (Entry.Length / TierCriteria.BytesPerGb).ToString("0.###") + " GB"; } }
        public string Bitrate { get { return Duration.HasValue ? (Entry.Length * 8000m / Duration.Value /
            TierCriteria.BitsPerMegabit).ToString("0.###") + " Mbps" : "—"; } }
        public string Outcome { get; set; }
        internal Entry Entry;
        internal bool Counts;
        internal decimal? Duration;
    }

    internal sealed partial class Entry
    {
        public string Relative;
        public bool Directory;
        public long Length;
        public DateTime Written;
        public DateTime Created;
        public FileAttributes Attributes;
    }

    internal static class Organizer
    {
        public const int DefaultParallelShows = 4;
        public const int MaxParallelShows = 5;
        public static readonly string[] Tiers = { "Gigas", "High", "Low" };
        public static readonly string[] SourceNames = Tiers.Concat(new[] { "Staging" }).ToArray();
        private const string TemporaryPrefix = ".__ialo-";
        internal static readonly StringComparer PathComparer = PlatformPath.Comparer;
        internal const StringComparison PathComparison = PlatformPath.Comparison;
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly HashSet<string> VideoExtensions = new HashSet<string>(new[]
        {
            ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".webm", ".mpg", ".mpeg",
            ".ts", ".m2ts", ".mts", ".flv", ".ogm", ".ogv", ".rm", ".rmvb", ".asf", ".vob"
        }, IgnoreCase);
        private static readonly HashSet<string> DiscImages = new HashSet<string>(new[] { ".iso", ".img" }, IgnoreCase);
        private static readonly Regex Extras = new Regex(
            @"(?<![\p{L}\p{N}])(?:ncop|nced)(?:[\s._-]*\d+)?(?![\p{L}\p{N}])|(?:^|[\s\[(_.-])(?:sample|trailer|teaser|creditless)(?:\s*\d+)?(?:$|[\s\])_.-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private const string SupplementLabel = @"(?:extras?|specials?|ovas?)";
        private static readonly Regex SupplementFile = new Regex(
            @"(?<![\p{L}\p{N}])S0+E\d+(?!\d)|(?<![\p{L}\p{N}])" + SupplementLabel +
            @"(?:(?:[ ._-]+(?:episode|ep))?[ ._-]*\d+(?![\p{L}\p{N}])|(?=$|\s*[\])]|\s+[-–—:]\s+))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex ExtraFolder = new Regex(
            @"^(?:(?:bonus|extra|extras)(?:[ ._-]+(?:features|content|material))?|featurettes?|samples?|trailers?|teasers?|creditless(?:[ ._-]+(?:op|ed|openings?|endings?))?|ncop|nced|proof|promo|promos|menus?|bdmv|video_ts|season[ ._-]*0+|" +
            SupplementLabel + @"(?:[ ._-]*\d+)?(?:\s*[&+,/]\s*" + SupplementLabel + @")*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static string[] NormalizePaths(string[] inputs)
        {
            if (inputs.Length != Tiers.Length && inputs.Length != SourceNames.Length)
                throw new ArgumentException("Specify the three libraries and an optional Staging folder.", "inputs");
            bool hasStaging = inputs.Length == SourceNames.Length && !string.IsNullOrWhiteSpace(inputs[Tiers.Length]);
            var paths = new string[hasStaging ? SourceNames.Length : Tiers.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                var path = PlatformPath.Normalize(inputs[i], SourceNames[i]);
                var root = Path.GetPathRoot(path);
                paths[i] = path.Length == root.Length ? root : path.TrimEnd(Path.DirectorySeparatorChar);
            }
            for (int i = 0; i < paths.Length; i++)
                for (int j = i + 1; j < paths.Length; j++)
                    if (ContainsPath(paths[i], paths[j]) || ContainsPath(paths[j], paths[i]))
                        throw new IOException(SourceNames[i] + " and " + SourceNames[j] + " must be separate folders. Neither can contain the other.");
            return paths;
        }

        private static bool ContainsPath(string parent, string child)
        {
            char separator = Path.DirectorySeparatorChar;
            return PathComparer.Equals(parent, child) ||
                child.StartsWith(parent.TrimEnd(separator) + separator, PathComparison);
        }

        public static void ValidateRoots(string[] paths, string[] labels = null)
        {
            var canonical = new string[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    for (var folder = new DirectoryInfo(paths[i]); folder != null; folder = folder.Parent)
                    {
                        var attributes = File.GetAttributes(folder.FullName);
                        if ((attributes & FileAttributes.Directory) == 0 ||
                            (attributes & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Use an existing folder with a path free of symbolic links and junctions.");
                    }
                    canonical[i] = PlatformPath.CanonicalDirectory(paths[i]);
                }
                catch (Exception ex)
                {
                    if (!FilesystemError(ex)) throw;
                    throw new IOException((labels ?? SourceNames)[i] + " folder: " + paths[i] + Environment.NewLine + ex.Message, ex);
                }
            }
            for (int i = 0; i < canonical.Length; i++)
                for (int j = i + 1; j < canonical.Length; j++)
                    if (ContainsPath(canonical[i], canonical[j]) || ContainsPath(canonical[j], canonical[i]))
                        throw new IOException("The selected paths resolve to overlapping folders. Choose separate folders.");
#if LINUX
            PlatformPath.CheckMountAliases(canonical);
#endif
        }

        public static List<Row> Scan(string[] roots, SortingMode mode, TierCriteria criteria, MediaCache cache,
            int parallelShows, CancellationToken token, IProgress<string> progress)
        {
            var criteriaError = criteria.ValidationError();
            if (criteriaError != null) throw new ArgumentException(criteriaError, "criteria");
            if (parallelShows < 1 || parallelShows > MaxParallelShows)
                throw new ArgumentOutOfRangeException("parallelShows");
            token.ThrowIfCancellationRequested();
            bool usesBitrate = mode == SortingMode.Bitrate;
            if (usesBitrate) MediaMetadata.ValidateAvailability();
            ValidateRoots(roots);
            var rows = new List<Row>();
            for (int source = 0; source < roots.Length; source++)
            {
                progress.Report("Finding show folders in " + SourceNames[source] + "…");
                foreach (string folder in Directory.EnumerateDirectories(roots[source]))
                {
                    token.ThrowIfCancellationRequested();
                    rows.Add(new Row
                    {
                        Show = Path.GetFileName(folder), Current = SourceNames[source],
                        Destination = "—", SourcePath = folder
                    });
                }
            }

            int completed = 0;
            var progressLock = new object();
            var sinceReport = Stopwatch.StartNew();
            if (rows.Count > 0)
                progress.Report(string.Format(CultureInfo.CurrentCulture,
                    "Scanning {0:N0} shows · up to {1:N0} at once…", rows.Count, Math.Min(parallelShows, rows.Count)));
            Parallel.ForEach(rows, new ParallelOptions { MaxDegreeOfParallelism = parallelShows, CancellationToken = token }, row =>
            {
                ScanShow(row, roots, criteria, usesBitrate, cache, token);
                lock (progressLock)
                {
                    completed++;
                    if (completed == rows.Count || sinceReport.ElapsedMilliseconds >= 150)
                    {
                        progress.Report(string.Format(CultureInfo.CurrentCulture, "Scanned {0:N0}/{1:N0} shows…", completed, rows.Count));
                        sinceReport.Restart();
                    }
                }
            });
            token.ThrowIfCancellationRequested();
            foreach (var duplicate in rows.GroupBy(row => row.Show, PathComparer)
                .Where(group => group.Select(row => row.Current).Distinct().Count() > 1))
                foreach (var row in duplicate)
                    row.HasDuplicateFolder = true;
            foreach (var collision in rows.Where(r => r.Status == "Move").GroupBy(r => r.TargetPath, PathComparer)
                .Where(group => group.Count() > 1))
                foreach (var row in collision)
                {
                    row.ScanHasDuplicateMergeConflict = row.HasDuplicateFolder;
                    Review(row, row.ScanHasDuplicateMergeConflict
                        ? "Multiple copies would move into the same folder in " + row.Destination + "."
                        : "Multiple shows would use this destination name. Each stays in place for review.");
                }
            foreach (var row in rows)
            {
                row.ScanReason = row.Detail;
                row.ScanDestination = row.Destination;
                row.ScanTargetPath = row.TargetPath;
                row.SelectedForMove = row.CanSelect;
            }
            return rows.OrderBy(row => row.Show, IgnoreCase).ThenBy(row => row.Current).ToList();
        }

        private static void ScanShow(Row row, string[] roots, TierCriteria criteria, bool usesBitrate,
            MediaCache cache, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string folder = row.SourcePath;
            if (string.IsNullOrWhiteSpace(row.Show))
            {
                Review(row, "Give this folder a visible name before moving it.");
                return;
            }
            if (row.Show.StartsWith(TemporaryPrefix, StringComparison.OrdinalIgnoreCase))
            {
                Review(row, "Recovery folder from a previous operation. Inspect this folder before removing it.",
                    "Check the recovery folder.");
                return;
            }
            try
            {
                var snapshot = Inventory(folder, token);
                row.Snapshot = snapshot;
                if (snapshot.Count == 1)
                {
                    row.IsEmptyFolder = true;
                    Review(row, "The show folder is empty.");
                    return;
                }
                string unreadableEpisode = null;
                int unreadableCount = 0;
                foreach (Entry entry in snapshot.Where(item => !item.Directory))
                {
                    token.ThrowIfCancellationRequested();
                    row.TotalBytes += entry.Length;
                    string extension = Path.GetExtension(entry.Relative);
                    bool disc = DiscImages.Contains(extension);
                    if (!disc && !VideoExtensions.Contains(extension)) continue;
                    var result = new EpisodeResult { Entry = entry };
                    row.EpisodeResults.Add(result);
                    if (disc || entry.Length == 0 || IsSupplement(entry.Relative))
                    {
                        result.Outcome = disc ? "Excluded disc image" : entry.Length == 0 ? "Excluded empty video" : "Excluded supplement";
                        continue;
                    }
                    result.Counts = true;
                    row.Episodes++;
                    decimal measure = entry.Length;
                    if (usesBitrate)
                    {
                        var duration = cache.ReadDuration(Path.Combine(folder, entry.Relative), entry, token);
                        result.Duration = duration;
                        if (duration == null)
                        {
                            result.Outcome = "Duration unavailable";
                            unreadableCount++;
                            if (unreadableEpisode == null) unreadableEpisode = entry.Relative;
                            continue;
                        }
                        // File bytes × 8 bits per byte × 1,000 milliseconds per second.
                        measure = entry.Length * 8000m / duration.Value;
                    }
                    if (measure >= criteria.GigasOver) { row.Gigas++; result.Outcome = "Gigas"; }
                    else if (measure >= criteria.HighMin && measure <= criteria.HighMax) { row.High++; result.Outcome = "High"; }
                    else if (measure < criteria.LowUnder) { row.Low++; result.Outcome = "Low"; }
                    else result.Outcome = "Outside configured tiers";
                }
                if (unreadableCount > 0)
                {
                    Review(row, string.Format(CultureInfo.CurrentCulture,
                        "Could not read the duration for {0:N0} of {1:N0} main episodes. First affected file: {2}",
                        unreadableCount, row.Episodes, unreadableEpisode), "Episode duration unavailable.");
                    return;
                }
                var counts = new[] { row.Gigas, row.High, row.Low };
                var qualifying = Enumerable.Range(0, 3)
                    .Where(index => row.Episodes > 0 && counts[index] * 2L >= row.Episodes).ToArray();
                if (qualifying.Length == 0)
                {
                    Review(row, row.Episodes == 0 ? "No main episode videos found. Labeled extras, specials, OVAs, and disc files are excluded."
                        : "No tier contains at least half of the episodes.",
                        row.Episodes == 0 ? "No main episodes found." : "No tier reaches half.");
                    return;
                }
                if (qualifying.Any(index => Tiers[index] == row.Current))
                {
                    row.Status = "Keep";
                    row.Snapshot = null;
                    row.Destination = row.Current;
                    row.Detail = qualifying.Length > 1 ? "Two tiers qualify. The current tier wins the tie."
                        : "The current tier contains at least half of the episodes.";
                    row.ScanNote = qualifying.Length > 1 ? row.Current + " wins the tie."
                        : string.Format("Stays in {0} ({1}/{2}).", row.Current, counts[qualifying[0]], row.Episodes);
                    return;
                }
                if (qualifying.Length > 1)
                {
                    Review(row, "Two tiers qualify and neither is the current tier. The folder stays in place for review.",
                        "Two tiers qualify. Review needed.");
                    return;
                }
                int target = qualifying[0];
                row.Destination = Tiers[target];
                row.TargetPath = Path.Combine(roots[target], row.Show);
                if (Exists(row.TargetPath))
                {
                    row.ScanHasDuplicateMergeConflict = Directory.Exists(row.TargetPath);
                    Review(row, row.ScanHasDuplicateMergeConflict
                        ? "Moving to " + row.Destination + " would merge this show with a same-name folder."
                        : "The destination already contains an item with this name.");
                    return;
                }
                row.Status = "Move";
                row.Detail = "The whole show folder will move, including extras, specials, and OVAs.";
                row.ScanNote = string.Format("Meets {0} threshold ({1}/{2}).", row.Destination, counts[target], row.Episodes);
            }
            catch (Exception ex)
            {
                if (!FilesystemError(ex)) throw;
                Review(row, ex.Message);
            }
        }

        private static void Review(Row row, string detail, string note = null)
        {
            row.Status = "Review";
            row.Detail = detail;
            row.ScanNote = note;
        }

        internal static void QueueReviewMove(Row row, int tier, string[] roots, IEnumerable<Row> rows)
        {
            if (!row.CanOverride) throw new InvalidOperationException("Only Review decisions can be overridden.");
            if (row.Snapshot == null)
                throw new IOException("The scan could not safely inventory this folder. Check its review reason before moving it.");
            if (Tiers[tier] == row.Current)
                throw new IOException("This show is already in " + row.Current + ".");
            string target = Path.Combine(roots[tier], row.Show);
            if (Exists(target))
                throw new IOException("The destination already contains an item with this name: " + target);
            if (rows.Any(other => other != row && other.CanSelect && PathComparer.Equals(other.TargetPath, target)))
                throw new IOException("Another proposed move already uses this destination: " + target);

            row.IsManualMove = true;
            row.Destination = Tiers[tier];
            row.TargetPath = target;
            row.Detail = "Manual move to " + row.Destination + " for this scan.";
            row.Status = "Move";
            row.SelectedForMove = true;
        }

        internal static void ClearReviewOverride(Row row)
        {
            if (!row.CanSelect || !row.IsManualMove) return;
            row.IsManualMove = false;
            row.Destination = row.ScanDestination;
            row.TargetPath = row.ScanTargetPath;
            row.Detail = row.ScanReason;
            row.Status = "Review";
            row.SelectedForMove = false;
        }

        internal static bool IsVideo(string relative)
        {
            return VideoExtensions.Contains(Path.GetExtension(relative));
        }

        internal static bool IsSupplement(string relative)
        {
            var parts = relative.Split(Path.DirectorySeparatorChar);
            var name = Path.GetFileNameWithoutExtension(relative);
            return parts.Take(parts.Length - 1).Any(part => ExtraFolder.IsMatch(part.Trim('[', ']', '(', ')', ' '))) ||
                Extras.IsMatch(name) || SupplementFile.IsMatch(name);
        }

        internal static List<Entry> Inventory(string root, CancellationToken token)
        {
            var items = new List<Entry>();
            var pending = new Stack<FileSystemInfo>();
#if LINUX
            ulong mount = PlatformPath.MountOfParent(root);
#endif
            pending.Push(new DirectoryInfo(root));
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var info = pending.Pop();
                string path = info.FullName;
#if !LINUX
                // NTFS directory enumeration can cache a child's old write time
                // just after its contents change. Query that directory directly.
                if (info is DirectoryInfo && path != root) info.Refresh();
#endif
                var attributes = info.Attributes;
                if (attributes == (FileAttributes)(-1)) throw new DirectoryNotFoundException(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("A linked folder or file requires review: " + path);
                bool directory = (attributes & FileAttributes.Directory) != 0;
                if (!directory && info is DirectoryInfo)
                    throw new IOException("Expected a show folder: " + path);
                var item = new Entry
                {
                    Relative = path.Length == root.Length ? "" : path.Substring(root.Length + 1),
                    Directory = directory, Attributes = attributes, Written = info.LastWriteTimeUtc,
                    Created = info.CreationTimeUtc, Length = directory ? 0 : ((FileInfo)info).Length
                };
#if LINUX
                item.Identity = PlatformPath.Inspect(path, directory, mount);
#endif
                items.Add(item);
                if (directory)
                    foreach (var child in ((DirectoryInfo)info).EnumerateFileSystemInfos())
                        pending.Push(child);
            }
            return items.OrderBy(item => item.Relative, StringComparer.Ordinal).ToList();
        }

        private static void VerifyUnchanged(string root, List<Entry> snapshot, CancellationToken token, bool held = false)
        {
            var current = Inventory(root, token);
            if (current.Count != snapshot.Count || current.Where((entry, index) =>
            {
                var old = snapshot[index];
#if LINUX
                if (entry.Identity != old.Identity) return true;
                // A recovery name starts with a dot. Linux derives Hidden from the name
                // and may report a new creation time after rename on older filesystems.
                if (held && index == 0)
                    return !entry.Directory || entry.Written != old.Written ||
                        ((entry.Attributes ^ old.Attributes) & ~FileAttributes.Hidden) != 0;
#endif
                return entry.Relative != old.Relative || entry.Directory != old.Directory ||
                    entry.Length != old.Length || entry.Written != old.Written ||
                    entry.Created != old.Created || entry.Attributes != old.Attributes;
            }).Any())
                throw new IOException("The show folder changed after the scan. Scan again to refresh the preview.");
        }

        internal static bool Exists(string path)
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        public static bool FilesystemError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException ||
                ex is System.ComponentModel.Win32Exception || ex is System.Security.SecurityException;
        }

        public static void Move(Row row, CancellationToken token, IProgress<string> progress,
            Action<List<Entry>> checkpointCopy = null)
        {
            string root = Path.GetDirectoryName(row.TargetPath);
            ValidateRoots(new[] { Path.GetDirectoryName(row.SourcePath), root },
                new[] { "Source library", "Destination library" });
            VerifyUnchanged(row.SourcePath, row.Snapshot, token);
            if (Exists(row.TargetPath))
                throw new IOException("The destination already contains an item with this name.");
            token.ThrowIfCancellationRequested();
            if (!PlatformPath.TryRename(row.SourcePath, row.TargetPath))
                CopyAcrossVolumes(row, root, token, progress, checkpointCopy);
        }

        private static void Rename(string source, string target)
        {
            if (!PlatformPath.TryRename(source, target))
                throw new IOException("The folder's volume changed during the move. Check both locations.");
        }

        private static void CopyAcrossVolumes(Row row, string targetRoot, CancellationToken token, IProgress<string> progress,
            Action<List<Entry>> checkpointCopy)
        {
            string id = Guid.NewGuid().ToString("N");
            string staging = Path.Combine(targetRoot, TemporaryPrefix + "copy-" + id);
            string holding = Path.Combine(Path.GetDirectoryName(row.SourcePath), TemporaryPrefix + "original-" + id);
            bool published = false;
            bool held = false;
            bool created = false;
            try
            {
                PlatformPath.CreateDirectory(staging, row.Snapshot[0]);
                created = true;
                int total = row.Snapshot.Count(item => !item.Directory);
                int files = 0;
                foreach (var item in row.Snapshot)
                {
                    token.ThrowIfCancellationRequested();
                    string target = Path.Combine(staging, item.Relative);
                    string source = Path.Combine(row.SourcePath, item.Relative);
                    if (item.Directory)
                    {
                        if (item.Relative.Length > 0) PlatformPath.CreateDirectory(target, item);
                        continue;
                    }
                    progress.Report(string.Format(CultureInfo.CurrentCulture, "Copying and verifying {0} · {1:N0}/{2:N0}",
                        row.Show, ++files, total));
                    using (var locked = PlatformPath.OpenSource(source, item))
                    {
                        PlatformPath.CopyFile(locked, source, target, item, token);
                        using (var copy = File.OpenRead(target))
                            if (!Hash(locked, token).SequenceEqual(Hash(copy, token)))
                                throw new IOException("Verification failed for " + item.Relative);
                        PlatformPath.PreserveMetadata(source, target, item, token);
                    }
                }
                foreach (var item in row.Snapshot.Where(entry => entry.Directory).Reverse())
                {
                    PlatformPath.PreserveMetadata(Path.Combine(row.SourcePath, item.Relative),
                        Path.Combine(staging, item.Relative), item, token);
                }
#if LINUX
                var copySnapshot = PlatformPath.VerifyStaging(staging, row.Snapshot, token);
                if (checkpointCopy != null) checkpointCopy(copySnapshot);
#endif
                VerifyUnchanged(row.SourcePath, row.Snapshot, token);
                token.ThrowIfCancellationRequested();
                Rename(row.SourcePath, holding);
                held = true;
                VerifyUnchanged(holding, row.Snapshot, token, true);
#if LINUX
                PlatformPath.VerifyStaging(staging, row.Snapshot, token);
#endif
                token.ThrowIfCancellationRequested();
                Rename(staging, row.TargetPath);
                published = true;
                try { RemoveCopy(holding, row.Snapshot, true); }
                catch (Exception ex)
                {
                    throw new IOException("The verified destination is in place. Some original data could not be removed from " +
                        holding + ". " + ex.Message, ex);
                }
            }
            catch (Exception ex)
            {
                if (published) throw;
                var recovery = new List<string>();
                if (held)
                    try { Rename(holding, row.SourcePath); }
                    catch (Exception restore)
                    { recovery.Add("Original folder: " + holding + ". " + restore.Message); }
                if (created)
                    try { RemoveCopy(staging, row.Snapshot, false); }
                    catch (Exception cleanup)
                    { recovery.Add("Temporary copy: " + staging + ". " + cleanup.Message); }
                if (recovery.Count > 0)
                    throw new IOException(ex.Message + Environment.NewLine + string.Join(Environment.NewLine, recovery), ex);
                throw;
            }
        }

        private static void RemoveCopy(string path, List<Entry> snapshot, bool original)
        {
            foreach (var item in snapshot.AsEnumerable().Reverse())
            {
                string entry = Path.Combine(path, item.Relative);
                if (!Exists(entry)) continue;
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    ((attributes & FileAttributes.Directory) != 0) != item.Directory)
                    throw new IOException("A folder entry changed during cleanup: " + entry);
                if (original && !item.Directory)
                {
                    var file = new FileInfo(entry);
                    if (file.Length != item.Length || file.LastWriteTimeUtc != item.Written ||
                        file.CreationTimeUtc != item.Created)
                        throw new IOException("An original file changed during cleanup: " + entry);
                }
#if LINUX
                PlatformPath.CheckRemoval(entry, item, original);
#else
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
#endif
                if (item.Directory) Directory.Delete(entry, false);
                else File.Delete(entry);
            }
        }

        internal static byte[] Hash(Stream stream, CancellationToken token)
        {
            using (var hash = SHA256.Create())
            {
                var buffer = new byte[1024 * 1024];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    hash.TransformBlock(buffer, 0, read, buffer, 0);
                }
                hash.TransformFinalBlock(buffer, 0, 0);
                return hash.Hash;
            }
        }
    }
}
