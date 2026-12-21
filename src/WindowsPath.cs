// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace AnimeOrganizer
{
    internal static class PlatformPath
    {
        internal static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
        internal const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;

        internal static string Normalize(string input, string label)
        {
            input = input.Trim().Trim('"').Replace('/', '\\');
            if (!Regex.IsMatch(input, @"^(?:[A-Za-z]:\\|\\\\[^\\.?][^\\]*\\[^\\]+)"))
                throw new IOException(label + " needs an absolute Windows folder path.");
            return Path.GetFullPath(input);
        }

        internal static bool TryRename(string source, string target)
        {
            if (!Comparer.Equals(Path.GetPathRoot(source), Path.GetPathRoot(target))) return false;
            try
            {
                Directory.Move(source, target);
                return true;
            }
            catch (IOException ex)
            {
                if ((ex.HResult & 0xffff) != 17) throw; // ERROR_NOT_SAME_DEVICE
                return false;
            }
        }

        internal static void CreateDirectory(string path, Entry item)
        {
            Directory.CreateDirectory(path);
        }

        internal static FileStream OpenSource(string path, Entry item)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        internal static void CopyFile(FileStream input, string source, string target, Entry item, CancellationToken token)
        {
            File.Copy(source, target, false);
        }

        internal static void PreserveMetadata(string source, string target, Entry item, CancellationToken token)
        {
            VerifyNamedStreams(source, target, token, item.Directory);
            if (item.Directory)
            {
                Directory.SetCreationTimeUtc(target, item.Created);
                Directory.SetLastWriteTimeUtc(target, item.Written);
                var attributes = item.Attributes &
                    (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System |
                    FileAttributes.Archive | FileAttributes.NotContentIndexed);
                File.SetAttributes(target, attributes == 0 ? FileAttributes.Normal : attributes);
                return;
            }
            var fileAttributes = File.GetAttributes(target);
            if ((fileAttributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(target, fileAttributes & ~FileAttributes.ReadOnly);
            File.SetCreationTimeUtc(target, item.Created);
            File.SetLastWriteTimeUtc(target, item.Written);
            if ((fileAttributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(target, fileAttributes);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder result,
            uint capacity, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StreamData
        {
            public long Length;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string Name;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstStreamW(string name, int level, out StreamData data, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindNextStreamW(IntPtr handle, out StreamData data);

        [DllImport("kernel32.dll")]
        private static extern bool FindClose(IntPtr handle);

        private static string Extended(string path)
        {
            return path.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
        }

        public static string CanonicalDirectory(string path)
        {
            using (var handle = CreateFile(Extended(path), 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                var buffer = new StringBuilder(32768);
                uint written = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 2);
                if (written == 0)
                    written = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 10);
                if (written == 0 || written >= buffer.Capacity)
                    throw new IOException("The folder path could not be resolved: " + path,
                        new Win32Exception(Marshal.GetLastWin32Error()));
                return buffer.ToString().TrimEnd('\\');
            }
        }

        private static string[] NamedStreams(string path)
        {
            var names = new List<string>();
            StreamData data;
            var handle = FindFirstStreamW(Extended(path), 0, out data, 0);
            if (handle == new IntPtr(-1))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 38 || error == 1 || error == 50) return names.ToArray();
                throw new Win32Exception(error);
            }
            try
            {
                do
                {
                    if (!string.Equals(data.Name, "::$DATA", StringComparison.OrdinalIgnoreCase))
                        names.Add(data.Name);
                } while (FindNextStreamW(handle, out data));
                int error = Marshal.GetLastWin32Error();
                if (error != 38) throw new Win32Exception(error);
                return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            finally { FindClose(handle); }
        }

        private static FileStream OpenStream(string path, string name, FileAccess access)
        {
            bool write = access == FileAccess.Write;
            var handle = CreateFile(Extended(path) + name, write ? 0x40000000u : 0x80000000u,
                1, IntPtr.Zero, write ? 1u : 3u, 0x02000000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error);
            }
            return new FileStream(handle, access);
        }

        public static void VerifyNamedStreams(string source, string target, CancellationToken token,
            bool copyDirectoryStreams = false)
        {
            var names = NamedStreams(source);
            if (copyDirectoryStreams)
                foreach (string name in names)
                    using (var input = OpenStream(source, name, FileAccess.Read))
                    using (var output = OpenStream(target, name, FileAccess.Write))
                    {
                        var buffer = new byte[1024 * 1024];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            token.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                        }
                    }
            if (!names.SequenceEqual(NamedStreams(target), StringComparer.OrdinalIgnoreCase))
                throw new IOException("The destination did not preserve alternate data streams for " + source);
            foreach (string name in names)
                using (var input = OpenStream(source, name, FileAccess.Read))
                using (var output = OpenStream(target, name, FileAccess.Read))
                    if (!Organizer.Hash(input, token).SequenceEqual(Organizer.Hash(output, token)))
                        throw new IOException("An alternate data stream failed verification for " + source);
        }
    }
}
