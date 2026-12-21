// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading;

namespace AnimeOrganizer
{
    internal enum MoveState { Moving, Moved, Undoing, Undone, Failed }

    [DataContract]
    internal sealed class MoveRecord
    {
        [DataMember] public string Id;
        [DataMember] public string Batch { get; set; }
        [DataMember] public DateTime StartedUtc;
        [DataMember] public string Show { get; set; }
        [DataMember] public string Original { get; set; }
        [DataMember] public string Destination { get; set; }
        [DataMember] public MoveState State;
        [DataMember] public string Fingerprint;
        [DataMember(EmitDefaultValue = false)] public string CopyFingerprint;
        [DataMember] public string Note { get; set; }

        public string Time { get { return StartedUtc.ToLocalTime().ToString("g"); } }
        public string Status { get { return State == MoveState.Moving || State == MoveState.Undoing ? "Needs review" : State.ToString(); } }
    }

    internal sealed class MoveHistory
    {
        private readonly string folder;
        public int UnreadableCount { get; private set; }

        public MoveHistory(string folder) { this.folder = folder; }

        public List<MoveRecord> Load()
        {
            UnreadableCount = 0;
            var records = new List<MoveRecord>();
            if (!Directory.Exists(folder)) return records;
            foreach (string path in Directory.EnumerateFiles(folder, "*.json"))
            {
                MoveRecord record;
                try
                {
                    record = LocalData.Read<MoveRecord>(path);
                    Guid id;
                    Guid batch;
                    if (record == null || !Guid.TryParseExact(record.Id, "N", out id) ||
                        !Guid.TryParseExact(record.Batch, "N", out batch) ||
                        Path.GetFileNameWithoutExtension(path) != record.Id || record.StartedUtc == default(DateTime) ||
                        !Enum.IsDefined(typeof(MoveState), record.State) || string.IsNullOrWhiteSpace(record.Fingerprint) ||
                        !ValidPaths(record))
                        throw new InvalidDataException("Incomplete move record.");
                }
                catch (Exception ex)
                {
                    if (!Organizer.FilesystemError(ex) && !(ex is SerializationException) &&
                        !(ex is FormatException) && !(ex is System.Xml.XmlException)) throw;
                    UnreadableCount++;
                    continue;
                }
                records.Add(record);
            }
            return records.OrderByDescending(record => record.StartedUtc).ToList();
        }

        public void RecordMove(Row row, string batch, CancellationToken token, IProgress<string> progress)
        {
            token.ThrowIfCancellationRequested();
            var record = new MoveRecord
            {
                Id = Guid.NewGuid().ToString("N"), Batch = batch, StartedUtc = DateTime.UtcNow,
                Show = row.Show, Original = row.SourcePath, Destination = row.TargetPath,
                State = MoveState.Moving, Fingerprint = Fingerprint(row.Snapshot)
            };
            Checkpoint(record);
            Perform(record, row, false, token, progress);
        }

        public void Undo(MoveRecord record, CancellationToken token, IProgress<string> progress)
        {
            token.ThrowIfCancellationRequested();
            Organizer.ValidateRoots(new[] { Path.GetDirectoryName(record.Destination), Path.GetDirectoryName(record.Original) },
                new[] { "Current library", "Original library" });
            if (record.State == MoveState.Moving || record.State == MoveState.Undoing)
                Recover(record, token);
            if (record.State == MoveState.Undone) return;
            if (record.State != MoveState.Moved)
                throw new IOException("This record has no completed move to undo.");

            if (Organizer.Exists(record.Original))
                throw new IOException("The original location is occupied: " + record.Original);
            var snapshot = Organizer.Inventory(record.Destination, token);
            if (Fingerprint(snapshot) != record.Fingerprint)
                throw new IOException("The moved folder has changed since it was recorded: " + record.Destination);
            var reverse = new Row
            {
                Show = record.Show, SourcePath = record.Destination, TargetPath = record.Original, Snapshot = snapshot
            };
            record.State = MoveState.Undoing;
            Checkpoint(record);
            Perform(record, reverse, true, token, progress);
        }

        private void Recover(MoveRecord record, CancellationToken token)
        {
            bool original = Directory.Exists(record.Original);
            bool destination = Directory.Exists(record.Destination);
            if (original == destination)
                throw new IOException("The interrupted move is ambiguous. Check both locations before attempting another move.");
            string current = original ? record.Original : record.Destination;
            bool completed = record.State == MoveState.Moving ? destination : original;
            string expected = completed && record.CopyFingerprint != null ? record.CopyFingerprint : record.Fingerprint;
            if (Fingerprint(Organizer.Inventory(current, token)) != expected)
                throw new IOException("The folder at the recorded location does not match the interrupted move.");

            record.Fingerprint = expected;
            record.CopyFingerprint = null;
            record.State = original ? (record.State == MoveState.Moving ? MoveState.Failed : MoveState.Undone) : MoveState.Moved;
            record.Note = "Verified the folder location after an interrupted operation.";
            Checkpoint(record);
        }

        private void Perform(MoveRecord record, Row row, bool undo, CancellationToken token, IProgress<string> progress)
        {
            try
            {
                Organizer.Move(row, token, progress, copy =>
                {
                    // A Linux copy gets new inodes and birth times. Keep both fingerprints
                    // until the final rename so recovery can check either location.
                    record.CopyFingerprint = Fingerprint(copy);
                    Checkpoint(record);
                });
            }
            catch (Exception ex)
            {
                record.Note = ex is OperationCanceledException ? "Canceled." : ex.Message;
                if (Directory.Exists(row.SourcePath))
                {
                    record.CopyFingerprint = null;
                    record.State = undo ? MoveState.Moved : MoveState.Failed;
                }
                Checkpoint(record);
                throw;
            }

            try
            {
                record.Fingerprint = Fingerprint(Organizer.Inventory(row.TargetPath, CancellationToken.None));
                record.CopyFingerprint = null;
                record.State = undo ? MoveState.Undone : MoveState.Moved;
                record.Note = null;
                Checkpoint(record);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("The folder moved to " + row.TargetPath +
                    ". Its history record could not be finalized. Reopen Move history to verify it.", ex);
            }
        }

        private void Checkpoint(MoveRecord record)
        {
            try { LocalData.Write(Path.Combine(folder, record.Id + ".json"), record); }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Could not write move history. " + ex.Message, ex);
            }
        }

        private static bool ValidPaths(MoveRecord record)
        {
            return ValidFolderPath(record.Original, record.Show) && ValidFolderPath(record.Destination, record.Show) &&
                !Organizer.PathComparer.Equals(record.Original, record.Destination);
        }

        private static bool ValidFolderPath(string path, string name)
        {
            return !string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(name) && Path.IsPathRooted(path) &&
                path == Path.GetFullPath(path) && StringComparer.Ordinal.Equals(Path.GetFileName(path), name);
        }

        private static string Fingerprint(List<Entry> entries)
        {
            using (var contents = new MemoryStream())
            using (var writer = new BinaryWriter(contents))
            using (var hash = SHA256.Create())
            {
                foreach (var entry in entries)
                {
                    writer.Write(entry.Relative);
                    writer.Write(entry.Directory);
#if LINUX
                    writer.Write(entry.Identity.Inode);
                    writer.Write(entry.Identity.Mode);
                    writer.Write(entry.Identity.Changed);
                    writer.Write(entry.Identity.Nanoseconds);
#endif
                    if (entry.Directory) continue;
                    writer.Write(entry.Length);
                    writer.Write(entry.Created.Ticks);
                    writer.Write(entry.Written.Ticks);
                }
                writer.Flush();
                contents.Position = 0;
                return Convert.ToBase64String(hash.ComputeHash(contents));
            }
        }
    }
}
