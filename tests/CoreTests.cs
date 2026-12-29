// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AnimeOrganizer
{
    internal static class CoreTests
    {
        private static readonly TierCriteria Limits = new TierCriteria(40, 20, 40, 20);
        private static readonly CancellationToken None = CancellationToken.None;
        private static readonly ProgressSink Progress = new ProgressSink();
        private static readonly DateTime FixtureTime = new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc);

        private sealed class ProgressSink : IProgress<string>
        {
            public Action OnReport;
            public void Report(string message)
            {
                if (OnReport != null) OnReport();
            }
        }

        private static void Check(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
        }

        private static void Reject<T>(Action operation) where T : Exception
        {
            try { operation(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + " but operation succeeded.");
        }

        private static void CheckClicks()
        {
            var click = new LicenseClick();
            Check(!click.Begin(4, 4, false) && !click.End(4, 4, true), "Ineligible press");
            Check(!click.Begin(-0.1, 2, true) && !click.Begin(2, 8, true), "Outside press");
            Check(click.Begin(0, 0, true) && click.End(1, 1, true) && !click.End(1, 1, true), "One click");
            Check(click.Begin(7.9, 7.9, true) && !click.End(8, 7, true), "Outside release");
            Check(click.Begin(4, 4, true) && !click.End(4, 4, false), "Ineligible release");
            click.Begin(7, 4, true);
            click.Move(8, 4, true);
            click.Move(7, 4, true);
            Check(!click.End(7, 4, true), "Leave and re-enter");
            click.Begin(2, 1, true);
            click.Move(2, 5, true);
            Check(!click.End(2, 1, true), "Drag and return");
            click.Begin(4, 4, true);
            click.Move(4, 4, false);
            Check(!click.End(4, 4, true), "Modifier or button changed");
            click.Begin(4, 4, true);
            click.Cancel();
            Check(!click.End(4, 4, true), "Lost focus or capture");
        }

        private static void ReviewWorkspace()
        {
            var first = new Row { Show = "First", Status = "Review", ScanHasDuplicateMergeConflict = true };
            var second = new Row { Show = "Second", Status = "Failed" };
            var move = new Row { Show = "Last", Status = "Move", SelectedForMove = true, Destination = "Low" };
            var visible = new[] { first, move, second };
            Check(Preview.FilterCounts(visible, "").SequenceEqual(new[] { 3, 1, 2, 0, 0, 1 }), "Review filter counts.");
            Check(Preview.FilterCounts(visible, "fIr").SequenceEqual(new[] { 1, 0, 1, 0, 0, 1 }), "Counts follow search.");
            Check(Preview.NextReview(visible, second, 1) == first && Preview.NextReview(visible, first, -1) == second &&
                Preview.NextReview(visible, null, -1) == second && Preview.NextReview(new[] { move }, move, 1) == null,
                "Review navigation must wrap in display order, skipping planned moves.");
            var batch = new MoveBatch(visible);
            Check(Preview.Confirmation(batch, new[] { first }).Contains("1 checked folder is hidden") &&
                !Preview.Confirmation(batch, visible).Contains("hidden"), "Hidden checks in confirmation.");
            var item = new EpisodeResult { Entry = new Entry { Length = 1250000000 }, Counts = true, Duration = 500000 };
            Check(Preview.Measure(item, SortingMode.FileSize) == 1.25m &&
                Preview.Measure(item, SortingMode.Bitrate) == 20m, "Chart must display scan units.");
            item.Duration = null;
            Check(!Preview.Measure(item, SortingMode.Bitrate).HasValue, "Never invent a missing duration.");
            item.Counts = false;
            Check(!Preview.Measure(item, SortingMode.FileSize).HasValue, "Do not chart excluded files.");
        }

        public static int Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "showtier-tests-" + Guid.NewGuid().ToString("N"));
#if LINUX
            Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
#else
            Directory.CreateDirectory(root);
#endif
            try
            {
                LocalData.Root = Path.Combine(root, "profile");
                PaletteTests.Run(root);
                CheckClicks();
                ReviewWorkspace();
                Classification(Libraries(root, "tiers"));
                Duplicates(Libraries(root, "duplicates"));
                Bitrate(Libraries(root, "media"));
                Safety(Libraries(root, "safety"));
                CheckedBatch(Libraries(root, "batch"));
                RoundTrip(Libraries(root, "move"), false);
#if LINUX
                LinuxSafety(Libraries(root, "linux"));
                if (Directory.Exists("/dev/shm")) CrossVolume(Libraries(root, "volumes"), "/dev/shm");
                else Console.WriteLine("Skipped cross-volume test because /dev/shm is unavailable.");
#else
                var args = Environment.GetCommandLineArgs();
                if (args.Length == 2) CrossVolume(Libraries(root, "volumes"), args[1]);
                else Console.WriteLine("Use -SecondVolumeDirectory to include Windows cross-volume tests.");
#endif
                Console.WriteLine("Shared ShowTier core tests passed.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
            finally
            {
                Directory.Delete(root, true);
                Check(!Directory.Exists(root), "Core test cleanup failed.");
            }
        }

        private static string[] Libraries(string root, string name)
        {
            return Organizer.NormalizePaths(Organizer.SourceNames.Select(label =>
                Directory.CreateDirectory(Path.Combine(root, name, label)).FullName).ToArray());
        }

        private static string Show(string library, string name, params int[] lengths)
        {
            string folder = Directory.CreateDirectory(Path.Combine(library, name)).FullName;
            for (int i = 0; i < lengths.Length; i++)
                File.WriteAllBytes(Path.Combine(folder, "S01E" + (i + 1).ToString("00") + ".MKV"), new byte[lengths[i]]);
            return folder;
        }

        private static List<Row> Scan(string[] roots, int workers = 1)
        {
            return Organizer.Scan(roots, SortingMode.FileSize, Limits, null, workers, None, Progress);
        }

        private static string Decision(Row row)
        {
            return string.Join("|", row.SourcePath, row.TargetPath, row.Destination, row.Decision, row.Note,
                row.Gigas, row.High, row.Low, row.Episodes, row.SelectedForMove, row.HasDuplicateFolder);
        }

        private static void Classification(string[] roots)
        {
            Check(Path.GetDirectoryName(Settings.FilePath) == LocalData.Root, "Presets must be isolated.");
            var settings = Settings.Defaults();
            settings.Presets[0].Paths = roots;
            settings.Presets[0].Criteria = Limits;
            settings.Save();
            var preset = Settings.Load().Presets.Single();
            Check(preset.Paths.SequenceEqual(roots) && preset.Criteria.HighMin == 20, "Preset round trip.");
            Check(Organizer.NormalizePaths(new[] { roots[0], roots[1], roots[2], "" }).Length == 3, "Optional staging.");
            Reject<IOException>(() => Organizer.NormalizePaths(new[] { roots[0], roots[1], Path.Combine(roots[0], "child") }));
            Check(new TierCriteria(40, 20, 41, 20).ValidationError() != null &&
                new TierCriteria(40, 20, 40, 21).ValidationError() != null, "Overlapping tiers.");
            TierCriteria parsed;
            var fields = Preview.FormatCriteria(Limits, SortingMode.FileSize);
            Check(Preview.ReadCriteria(SortingMode.FileSize, fields, out parsed) == null &&
                parsed.GigasOver == 40 && parsed.LowUnder == 20, "Size units round trip.");
            fields[0] = "0.0000001";
            Check(Preview.ReadCriteria(SortingMode.Bitrate, fields, out parsed) != null, "Reject fractional bits.");
            string stage = roots[3];
            Show(stage, "Upper", 40);
            Show(stage, "Lower", 20);
            string half = Show(stage, "Half", 19, 1, 20, 40, 0);
            Show(half, "Extras", 70);
            foreach (var name in new[] { "OVA 2.mkv", "S00E01.mkv", "Trailer.mp4", "disc.iso" })
                File.WriteAllBytes(Path.Combine(half, name), new byte[70]);
            Show(stage, "Split", 10, 20, 40);
            Show(stage, "Tie", 20, 40);
            Show(roots[1], "Resident", 20, 40);
            var rows = Scan(roots);
            Check(Preview.Filter(rows, "alf", 1).Single().Show == "Half" &&
                Preview.Filter(rows, "", 2).Count == 2, "Preview search and review filter.");
            Check(rows.Select(Decision).SequenceEqual(Scan(roots, Organizer.MaxParallelShows).Select(Decision)),
                "Worker count changed scan results.");
            Check(rows.Single(r => r.Show == "Upper").Destination == "Gigas" &&
                rows.Single(r => r.Show == "Lower").Destination == "High", "Shared cutoff goes to higher tier.");
            var low = rows.Single(r => r.Show == "Half");
            Check(low.Episodes == 4 && low.Low == 2 && low.EpisodeResults.Count == 10 &&
                low.SelectedForMove && low.Destination == "Low", "Half threshold and exclusions.");
            Check(rows.Single(r => r.Show == "Resident").Status == "Keep" &&
                rows.Single(r => r.Show == "Split").Status == "Review", "Current tier tie and no majority.");
            var tie = rows.Single(r => r.Show == "Tie");
            Check(tie.CanOverride && !tie.SelectedForMove, "Staging tie requires review.");
            Organizer.QueueReviewMove(tie, 1, roots, rows);
            Check(tie.IsManualMove && tie.SelectedForMove && tie.TargetPath == Path.Combine(roots[1], tie.Show),
                "Manual override.");
            Organizer.ClearReviewOverride(tie);
            Check(tie.Status == "Review" && !tie.SelectedForMove && tie.TargetPath == null, "Clear manual override.");
        }

        private static void Duplicates(string[] roots)
        {
            Show(roots[0], "Empty");
            Show(roots[1], "Empty", 40);
            var left = Show(roots[0], "Pair", 10, 12);
            var right = Show(roots[1], "Pair", 10, 11, 13);
            Show(left, "Season 2", 10);
            File.Move(Path.Combine(left, "Season 2", "S01E01.MKV"), Path.Combine(left, "Season 2", "01.MKV"));
            var rows = Scan(roots);
            Check(rows.Single(r => r.IsEmptyFolder).HasDuplicateFolder, "Empty duplicate flag.");
            var blocked = rows.Single(r => r.Show == "Empty" && !r.IsEmptyFolder);
            Check(blocked.HasDuplicateMergeConflict, "Occupied destination.");
            Reject<IOException>(() => Organizer.QueueReviewMove(blocked, 0, roots, rows));
            var pair = rows.Where(r => r.Show == "Pair").ToList();
            Check(pair.Count == 2 && pair.All(r => r.HasDuplicateMergeConflict && !r.SelectedForMove) &&
                MergePreview.Peers(pair[0], rows).Single() == pair[1], "Two copies would merge.");
            var comparison = new DuplicateComparison(pair[0], pair[1], null, None);
            Check(comparison.Lines.Any(l => l.Episode == "S02E01"), "Nested season detection.");
            var preview = new MergePreview(left, right, false, None, Progress);
            Check(preview.Lines.Single(l => l.Episode == "S01E01").Result == "Identical" &&
                preview.Lines.Single(l => l.Episode == "S01E02").Result == "Different files" &&
                preview.Lines.Single(l => l.Episode == "S01E03").Result == "Only on right", "Merge preview.");
            Organizer.QueueReviewMove(pair[0], 2, roots, rows);
            Reject<IOException>(() => Organizer.QueueReviewMove(pair[1], 2, roots, rows));
        }

        private static void Bitrate(string[] roots)
        {
            // One second of mono PCM. Use a recognized video suffix so the actual scanner probes the content.
            string media = Path.Combine(Show(roots[3], "Audio \u00e9"), "01.avi");
            using (var writer = new BinaryWriter(File.Create(media)))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(16036);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(8000);
                writer.Write(16000);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(16000);
                writer.Write(new byte[16000]);
            }
            Show(roots[3], "Unreadable", 7);
            var cachePath = Path.Combine(LocalData.Root, "cache.json");
            var cache = new MediaCache(cachePath);
            var limits = new TierCriteria(128352, 100000, 128352, 100000);
            var rows = Organizer.Scan(roots, SortingMode.Bitrate, limits, cache, 2, None, Progress);
            Check(rows.Single(r => r.Gigas == 1).EpisodeResults.Single().Duration == 1000, "Bitrate boundary.");
            Check(rows.Single(r => r.Show == "Unreadable").Status == "Review", "Unreadable duration.");
            cache.Save();
            cache = new MediaCache(cachePath);
            Organizer.Scan(roots, SortingMode.Bitrate, limits, cache, 1, None, Progress);
            Check(cache.Hits == 1, "Only readable durations should be cached.");
        }

        private static void Safety(string[] roots)
        {
            Show(roots[3], "Blocked", 40);
            var row = Scan(roots).Single();
            var canceled = new CancellationToken(true);
            Reject<OperationCanceledException>(() => Organizer.Scan(roots, SortingMode.FileSize, Limits, null, 1, canceled, Progress));
            Reject<OperationCanceledException>(() => Organizer.Move(row, canceled, Progress));
            File.WriteAllText(row.TargetPath, "occupied");
            Reject<IOException>(() => Organizer.Move(row, None, Progress));
            Check(File.ReadAllText(row.TargetPath) == "occupied", "Collision overwrote a file.");
            File.Delete(row.TargetPath);
            File.WriteAllText(Path.Combine(row.SourcePath, "new.txt"), "changed");
            Reject<IOException>(() => Organizer.Move(row, None, Progress));
            Check(Directory.Exists(row.SourcePath) && !Organizer.Exists(row.TargetPath), "Stale preview moved.");
        }

        private static void CheckedBatch(string[] roots)
        {
            foreach (var name in new[] { "First", "Second", "Third", "Unchecked" })
                Show(roots[3], name, 40);
            var rows = Scan(roots);
            rows[3].SelectedForMove = false;
            var history = new MoveHistory(Path.Combine(LocalData.Root, "batch-history"));
            var batch = new MoveBatch(rows);
            Check(batch.Count == 3 && batch.Breakdown.Contains("Gigas: 3"), "Checked batch confirmation.");
            using (var cancel = new CancellationTokenSource())
            {
                batch.ApplyAsync(roots, history, cancel.Token, Progress, done => cancel.Cancel()).GetAwaiter().GetResult();
            }
            Check(batch.Canceled && batch.Moved == 1 && batch.Failed == 0 && batch.Summary.Contains("2 pending") &&
                rows[0].Status == "Moved" && !rows[0].SelectedForMove && rows[1].SelectedForMove &&
                rows[2].SelectedForMove && !rows[3].SelectedForMove, "Canceled batch selection and totals.");

            File.WriteAllText(rows[1].TargetPath, "occupied");
            var remaining = new MoveBatch(rows);
            remaining.ApplyAsync(roots, history, None, Progress).GetAwaiter().GetResult();
            Check(!remaining.Canceled && remaining.Count == 2 && remaining.Moved == 1 && remaining.Failed == 1 &&
                rows[1].Status == "Failed" && rows[2].Status == "Moved" && rows[3].CanSelect &&
                File.ReadAllText(rows[1].TargetPath) == "occupied" && Directory.Exists(rows[1].SourcePath) &&
                Directory.Exists(rows[3].SourcePath), "Collision must not stop later checked moves.");
            var records = history.Load();
            Check(records.Count == 3 && records.Select(r => r.Batch).Distinct().Count() == 2 &&
                records.Where(r => r.Show != "First").Select(r => r.Batch).Distinct().Count() == 1,
                "Each confirmation must have its own history batch.");
            foreach (var record in records.Where(r => r.State == MoveState.Moved))
                history.Undo(record, None, Progress);
            Check(rows.All(row => Directory.Exists(row.SourcePath)), "Restore completed moves from both batches.");
        }

        private static void RoundTrip(string[] roots, bool crossVolume)
        {
            var show = Show(roots[3], "Sample \u00e9", 20);
            var bonus = Show(show, "Extras", 90);
            Directory.CreateDirectory(Path.Combine(show, "Empty"));
            File.WriteAllText(Path.Combine(bonus, "notes.txt"), "preserved");
            File.SetLastWriteTimeUtc(Path.Combine(bonus, "notes.txt"), FixtureTime);
#if LINUX
            File.SetUnixFileMode(Path.Combine(bonus, "notes.txt"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
#endif
            var row = Scan(roots).Single();
            Check(row.SelectedForMove && row.Destination == "High", "Unexpected move preview.");
            if (crossVolume)
            {
                using (var cancel = new CancellationTokenSource())
                {
                    var progress = new ProgressSink { OnReport = cancel.Cancel };
                    Reject<OperationCanceledException>(() => Organizer.Move(row, cancel.Token, progress));
                    Check(!Directory.EnumerateFileSystemEntries(roots[1]).Any() && Directory.Exists(show),
                        "Canceled copy left a partial target or lost its source.");
                }
                // Publish a competing empty directory after the initial destination check.
                var collision = new ProgressSink { OnReport = () => Directory.CreateDirectory(row.TargetPath) };
                Reject<IOException>(() => Organizer.Move(row, None, collision));
                Check(Directory.EnumerateFileSystemEntries(roots[1]).Single() == row.TargetPath &&
                    !Directory.EnumerateFileSystemEntries(row.TargetPath).Any(), "Late collision replaced the target.");
                VerifyContents(show);
                Directory.Delete(row.TargetPath);
                row = Scan(roots).Single();
            }
            string folder = Path.Combine(Path.GetDirectoryName(roots[3]), "history");
            var history = new MoveHistory(folder);
            history.RecordMove(row, Guid.NewGuid().ToString("N"), None, Progress);
            history = new MoveHistory(folder);
            var record = history.Load().Single();
            Check(record.State == MoveState.Moved && !Directory.Exists(show), "Persisted move.");
            VerifyContents(row.TargetPath);
            Directory.CreateDirectory(show);
            Reject<IOException>(() => history.Undo(record, None, Progress));
            Directory.Delete(show);
            var added = Path.Combine(row.TargetPath, "added.txt");
            File.WriteAllText(added, "new");
            Reject<IOException>(() => history.Undo(record, None, Progress));
            File.Delete(added);
#if LINUX
            if (crossVolume)
            {
                // Simulate losing the final history write after publication.
                record.State = MoveState.Moving;
                record.CopyFingerprint = record.Fingerprint;
                record.Fingerprint = "older-source";
                LocalData.Write(Path.Combine(folder, record.Id + ".json"), record);
                record = history.Load().Single();
            }
#endif
            history.Undo(record, None, Progress);
            VerifyContents(show);
            Check(history.Load().Single().State == MoveState.Undone && !Directory.EnumerateFileSystemEntries(roots[1]).Any()
                && Directory.EnumerateFileSystemEntries(roots[3]).Single() == show, "Undo or temporary copy cleanup.");
        }

        private static void VerifyContents(string folder)
        {
#if LINUX
            Check(File.GetUnixFileMode(Path.Combine(folder, "Extras", "notes.txt")) ==
                (UnixFileMode.UserRead | UnixFileMode.UserExecute), "File permissions changed.");
#endif
            Check(File.GetLastWriteTimeUtc(Path.Combine(folder, "Extras", "notes.txt")) == FixtureTime,
                "File modification time changed.");
            Check(File.ReadAllBytes(Path.Combine(folder, "S01E01.MKV")).SequenceEqual(new byte[20]) &&
                File.ReadAllBytes(Path.Combine(folder, "Extras", "S01E01.MKV")).SequenceEqual(new byte[90]) &&
                File.ReadAllText(Path.Combine(folder, "Extras", "notes.txt")) == "preserved" &&
                Directory.Exists(Path.Combine(folder, "Empty")), "Whole folder contents.");
        }

#if LINUX
        [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
        private static extern int mkfifo(string path, uint mode);

        [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
        private static extern int link(string source, string target);

        private static void RejectHardLinkCopy(string[] roots)
        {
            var folder = Show(roots[3], "Linked", 20);
            var other = Path.Combine(folder, "second.bin");
            Check(link(Path.Combine(folder, "S01E01.MKV"), other) == 0, "Hard link creation.");
            var row = Scan(roots).Single(item => item.Show == "Linked");
            Reject<IOException>(() => Organizer.Move(row, None, Progress));
            Check(File.Exists(other) && !Directory.EnumerateFileSystemEntries(roots[1]).Any(),
                "Cross-volume hard links should require manual review.");
        }

        private static void LinuxSafety(string[] roots)
        {
            Show(roots[3], "Case", 20);
            Show(roots[3], "case", 20);
            var link = Path.Combine(roots[3], "link");
            Directory.CreateSymbolicLink(link, roots[0]);
            Reject<IOException>(() => Organizer.ValidateRoots(new[] { link }));
            var pipe = Path.Combine(Show(roots[3], "Pipe", 20), "fifo");
            Check(mkfifo(pipe, 384) == 0, "FIFO creation.");
            var rows = Scan(roots);
            foreach (var unsafeName in new[] { "link", "Pipe" })
            {
                var row = rows.Single(r => r.Show == unsafeName);
                Check(row.Status == "Review" && row.Snapshot == null, "Unsafe inventory.");
                Reject<IOException>(() => Organizer.QueueReviewMove(row, 1, roots, rows));
            }
            foreach (var name in new[] { "Case", "case" })
            {
                var row = rows.Single(r => r.Show == name);
                Check(row.SelectedForMove, "Case-distinct paths should not collide.");
                Organizer.Move(row, None, Progress);
            }
            Check(Directory.GetDirectories(roots[1]).Length == 2, "Case-distinct moves.");
        }

#endif
        private static void CrossVolume(string[] roots, string parent)
        {
            Organizer.ValidateRoots(new[] { parent });
            string target = Path.Combine(parent, "showtier-" + Guid.NewGuid().ToString("N"));
            PlatformPath.CreateDirectory(target, new Entry { Directory = true });
            try
            {
                roots[1] = target;
                RoundTrip(roots, true);
#if LINUX
                RejectHardLinkCopy(roots);
#endif
                Console.WriteLine("Cross-volume cancellation, move and undo passed.");
            }
            finally
            {
                Directory.Delete(target, true);
                Check(!Directory.Exists(target), "Cross-volume test cleanup failed.");
            }
        }
    }
}
