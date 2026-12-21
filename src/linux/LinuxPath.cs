// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace AnimeOrganizer
{
    internal sealed partial class Entry
    {
        internal PlatformPath.Identity Identity;
        internal PlatformPath.Identity? StagedIdentity;
    }

    internal static class PlatformPath
    {
        internal static readonly StringComparer Comparer = StringComparer.Ordinal;
        internal const StringComparison Comparison = StringComparison.Ordinal;

        internal static string Normalize(string input, string label)
        {
            // Spaces, quotes and backslashes are legal parts of a Linux name.
            if (!Path.IsPathFullyQualified(input) || Array.IndexOf(input.Split('/'), "..") >= 0)
                throw new IOException(label + " needs an absolute Linux folder path without '..'.");
            return Path.GetFullPath(input);
        }

        internal static string CanonicalDirectory(string path)
        {
            return Path.TrimEndingDirectorySeparator(Normalize(path, "The library"));
        }

        // A bind mount can expose the same library under another absolute path.
        internal static void CheckMountAliases(string[] paths)
        {
            var seen = new HashSet<(ulong Device, ulong Inode)>();
            foreach (string path in paths)
            {
                Stat root = ReadStat(path);
                if (!seen.Add((root.Device, root.Inode))) throw Overlap();
            }
            foreach (string path in paths)
                for (var parent = Directory.GetParent(path); parent != null; parent = parent.Parent)
                {
                    Stat info = ReadStat(parent.FullName);
                    if (seen.Contains((info.Device, info.Inode))) throw Overlap();
                }
        }

        private static IOException Overlap() =>
            new IOException("The selected paths resolve to overlapping folders. Choose separate folders.");

        // Linux statx has the same layout on all architectures. Only the fields used
        // here are declared. Never follow a link to classify an entry.
        [StructLayout(LayoutKind.Explicit, Size = 256)]
        private struct Stat
        {
            [FieldOffset(0)] public uint Mask;
            [FieldOffset(16)] public uint Links;
            [FieldOffset(20)] public uint User;
            [FieldOffset(24)] public uint Group;
            [FieldOffset(28)] public ushort Mode;
            [FieldOffset(32)] public ulong Inode;
            [FieldOffset(96)] public long Changed;
            [FieldOffset(104)] public uint Nanoseconds;
            [FieldOffset(112)] public long Written;
            [FieldOffset(120)] public uint WrittenNanoseconds;
            [FieldOffset(136)] public ulong Device;
            [FieldOffset(144)] public ulong Mount;
        }

        private const int CurrentDirectory = -100, NoFollow = 0x100, EmptyPath = 0x1000;
        private const uint BasicStats = 0x7ff, MountId = 0x1000, NoReplace = 1;
        private const int CrossDevice = 18, NotSupported = 95;

        [DllImport("libc", SetLastError = true)]
        private static extern int statx(int directory, string path, int flags, uint mask, out Stat info);

        [DllImport("libc", SetLastError = true)]
        private static extern int renameat2(int oldDirectory, string from, int newDirectory, string to, uint flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int mkdir(string path, uint mode);

        [DllImport("libc", SetLastError = true)]
        private static extern int open(string path, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern nint llistxattr(string path, IntPtr list, nuint size);

        [DllImport("libc", SetLastError = true)]
        private static extern int utimensat(int directory, string path, long[] times, int flags);

        private static IOException Failure(string path, int error) =>
            new IOException(path + ": " + Marshal.GetPInvokeErrorMessage(error));

        private static Stat ReadStat(string path, int descriptor = CurrentDirectory)
        {
            // A name decoded with replacement characters may not round-trip to
            // the directory entry that was enumerated. Never operate on a guess.
            if (path.Contains('\ufffd'))
                throw new IOException("A filename cannot be represented safely. Check the folder's UTF-8 names.");
            int flags = descriptor == CurrentDirectory ? NoFollow : EmptyPath;
            if (statx(descriptor, descriptor == CurrentDirectory ? path : "", flags,
                BasicStats | MountId, out var info) != 0)
                throw Failure(path, Marshal.GetLastPInvokeError());
            if ((info.Mask & MountId) == 0)
                throw new IOException("Cannot check mount boundaries. Use a Linux kernel with statx mount IDs.");
            return info;
        }

        internal static ulong MountOfParent(string path) => ReadStat(Path.GetDirectoryName(path)).Mount;

        internal readonly record struct Identity(ulong Mount, ulong Inode, ushort Mode, long Changed, uint Nanoseconds);

        internal static Identity Inspect(string path, bool directory, ulong mount) =>
            Identify(path, ReadStat(path), directory, mount);

        private static Identity Identify(string path, Stat info, bool directory, ulong mount)
        {
            if ((info.Mode & 0xf000) != (directory ? 0x4000 : 0x8000))
                throw new IOException("A link or special file requires review: " + path);
            if (info.Mount != mount)
                throw new IOException("A mounted folder or file requires review: " + path);
            // Renaming a folder or removing a child updates directory ctime.
            return new Identity(mount, info.Inode, info.Mode, directory ? 0 : info.Changed,
                directory ? 0 : info.Nanoseconds);
        }

        internal static bool TryRename(string source, string target)
        {
            // A check followed by ordinary rename can replace a newly created
            // empty folder. Fail closed on filesystems lacking RENAME_NOREPLACE.
            if (renameat2(CurrentDirectory, source, CurrentDirectory, target, NoReplace) == 0) return true;
            int error = Marshal.GetLastPInvokeError();
            if (error == CrossDevice) return false;
            throw Failure(target, error);
        }

        internal static void CreateDirectory(string path, Entry item)
        {
            if (mkdir(path, 0x1c0) != 0) // 0700 and exclusive, even for staging
                throw Failure(path, Marshal.GetLastPInvokeError());
            item.StagedIdentity = Inspect(path, true, MountOfParent(path));
        }

        internal static SafeFileHandle OpenRegularFile(string path)
        {
            // O_NONBLOCK also prevents a replacement FIFO from hanging the copy.
            const int NonBlocking = 0x800, NoFollowLast = 0x20000, CloseOnExec = 0x80000;
            int descriptor = open(path, NonBlocking | NoFollowLast | CloseOnExec);
            if (descriptor < 0) throw Failure(path, Marshal.GetLastPInvokeError());
            var handle = new SafeFileHandle((IntPtr)descriptor, true);
            try
            {
                Stat info = ReadStat(path, descriptor);
                Identify(path, info, false, info.Mount);
                return handle;
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        internal static FileStream OpenSource(string path, Entry item)
        {
            var handle = OpenRegularFile(path);
            try
            {
                Stat info = ReadStat(path, handle.DangerousGetHandle().ToInt32());
                if (Identify(path, info, false, item.Identity.Mount) != item.Identity)
                    throw new IOException("A source file changed during the move: " + path);
                if (info.Links != 1)
                    throw new IOException("A cross-volume move would break hard links: " + path);
                return new FileStream(handle, FileAccess.Read);
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        internal static void CopyFile(FileStream input, string source, string target, Entry item, CancellationToken token)
        {
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            Stat file = ReadStat(target, output.SafeFileHandle.DangerousGetHandle().ToInt32());
            item.StagedIdentity = Identify(target, file, false, MountOfParent(target));
            var buffer = new byte[1024 * 1024];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                token.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
            }
            output.Flush(true);
            input.Position = 0;
        }

        internal static void PreserveMetadata(string source, string target, Entry item, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Stat from = ReadStat(source);
            Stat to = ReadStat(target);
            CheckStagedIdentity(target, item, to);
            if (Identify(source, from, item.Directory, item.Identity.Mount) != item.Identity)
                throw new IOException("The source changed during the move: " + source);
            if (from.User != to.User || from.Group != to.Group || (from.Mode & 0xc00) != 0)
                throw new IOException("Cannot safely preserve ownership or special permissions for " + source);
            if (item.Directory && (from.Mode & 0x80) == 0)
                throw new IOException("Write permission is needed to remove the original directory: " + source);
            CheckAttributes(source);
            CheckAttributes(target);
            // DateTime drops the last two digits of a nanosecond timestamp.
            // Preserve the filesystem value and leave the access time alone.
            const long omit = (1L << 30) - 2;
            var times = new long[] { 0, omit, from.Written, from.WrittenNanoseconds };
            if (utimensat(CurrentDirectory, target, times, NoFollow) != 0)
                throw Failure(target, Marshal.GetLastPInvokeError());
            var mode = (UnixFileMode)(from.Mode & 0xfff);
            File.SetUnixFileMode(target, mode);
            var saved = ReadStat(target);
            if (saved.Mode != from.Mode || saved.Written != from.Written || saved.WrittenNanoseconds != from.WrittenNanoseconds)
                throw new IOException("Cannot preserve permissions or modification time for " + source);
            item.StagedIdentity = CheckStagedIdentity(target, item, saved);
        }

        private static void CheckAttributes(string path)
        {
            nint size = llistxattr(path, IntPtr.Zero, 0);
            if (size < 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != NotSupported) throw Failure(path, error);
            }
            if (size > 0)
                throw new IOException("Cannot preserve extended attributes or access control lists across volumes: " + path);
        }

        private static Identity CheckStagedIdentity(string path, Entry item, Stat info)
        {
            if (item.StagedIdentity is not Identity staged || info.Inode != staged.Inode)
                throw new IOException("An entry in the temporary copy changed: " + path);
            return Identify(path, info, item.Directory, staged.Mount);
        }

        internal static List<Entry> VerifyStaging(string path, List<Entry> snapshot, CancellationToken token)
        {
            var copy = Organizer.Inventory(path, token);
            if (copy.Count != snapshot.Count)
                throw new IOException("The temporary copy changed before publication.");
            for (int i = 0; i < copy.Count; i++)
            {
                Entry file = copy[i], source = snapshot[i];
                if (file.Identity != source.StagedIdentity || file.Relative != source.Relative ||
                    file.Length != source.Length || file.Written != source.Written)
                    throw new IOException("The temporary copy changed: " + file.Relative);
            }
            return copy;
        }

        internal static void CheckRemoval(string path, Entry item, bool original)
        {
            if (!original) CheckStagedIdentity(path, item, ReadStat(path));
            if (original && Inspect(path, item.Directory, item.Identity.Mount) != item.Identity)
                throw new IOException("An original changed during cleanup: " + path);
        }
    }
}
