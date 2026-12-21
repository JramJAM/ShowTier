// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace AnimeOrganizer
{
    internal static class MediaMetadata
    {
#if LINUX
        private const string Library = "libmediainfo.so.0";
        [DllImport(Library, EntryPoint = "MediaInfoA_New")]
        private static extern IntPtr MediaInfo_New();
        [DllImport(Library, EntryPoint = "MediaInfoA_Delete")]
        private static extern void MediaInfo_Delete(IntPtr handle);
        [DllImport(Library, EntryPoint = "MediaInfoA_Open")]
        private static extern UIntPtr OpenNative(IntPtr handle, string file);
        private static UIntPtr MediaInfo_Open(IntPtr handle, string file)
        {
            // Both MediaInfo path APIs can lose non-ASCII names in the C locale.
            // Hold the verified regular file open through the synchronous probe.
            using var descriptor = PlatformPath.OpenRegularFile(file);
            return OpenNative(handle, "/proc/self/fd/" + descriptor.DangerousGetHandle().ToInt32());
        }
        // Field names and units used below are ASCII.
        [DllImport(Library, EntryPoint = "MediaInfoA_Get")]
        private static extern IntPtr MediaInfo_Get(IntPtr handle, int streamKind, UIntPtr streamNumber,
            string parameter, int infoKind, int searchKind);
        private static string Decode(IntPtr text) { return Marshal.PtrToStringUTF8(text); }
#else
        private const string Library = @"app\MediaInfo.dll";
        private const DllImportSearchPath SearchPath = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32;

        [DllImport(Library, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(SearchPath)]
        private static extern IntPtr MediaInfo_New();

        [DllImport(Library, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(SearchPath)]
        private static extern void MediaInfo_Delete(IntPtr handle);

        [DllImport(Library, ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(SearchPath)]
        private static extern UIntPtr MediaInfo_Open(IntPtr handle, string file);

        [DllImport(Library, ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(SearchPath)]
        private static extern IntPtr MediaInfo_Get(IntPtr handle, int streamKind, UIntPtr streamNumber,
            string parameter, int infoKind, int searchKind);
        private static string Decode(IntPtr text) { return Marshal.PtrToStringUni(text); }
#endif

        public static void ValidateAvailability()
        {
#if !LINUX
            string folder = Path.GetDirectoryName(typeof(MediaMetadata).Assembly.Location);
            if (!File.Exists(Path.Combine(folder, Library)))
                throw new FileNotFoundException("Bitrate mode needs MediaInfo.dll in the app folder next to JAM ShowTier.exe.");
#endif
            try
            {
                var handle = CreateHandle();
                MediaInfo_Delete(handle);
            }
            catch (Exception ex)
            {
                if (!(ex is DllNotFoundException) && !(ex is BadImageFormatException) && !(ex is EntryPointNotFoundException))
                    throw;
#if LINUX
                throw new IOException("Install libmediainfo.so.0 for bitrate mode or use file size instead.", ex);
#else
                throw new IOException("Bitrate mode could not load the bundled 64-bit MediaInfo.dll.", ex);
#endif
            }
        }

        public static decimal? ReadDurationMilliseconds(string file)
        {
            var handle = CreateHandle();
            try
            {
                if (MediaInfo_Open(handle, file) == UIntPtr.Zero)
                    return null;
                const int generalStream = 0;
                const int valueText = 1;
                const int parameterName = 0;
                var text = Decode(
                    MediaInfo_Get(handle, generalStream, UIntPtr.Zero, "Duration", valueText, parameterName));
                decimal duration;
                return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out duration)
                    && duration > 0 ? duration : (decimal?)null;
            }
            finally { MediaInfo_Delete(handle); }
        }

        private static IntPtr CreateHandle()
        {
            var handle = MediaInfo_New();
            if (handle == IntPtr.Zero)
                throw new IOException("MediaInfo could not start reading video metadata.");
            return handle;
        }

        internal static string[] VideoProperties(string path)
        {
            var handle = CreateHandle();
            try
            {
                var fields = new[] { "Format", "Width", "Height", "BitDepth", "StreamSize" };
                if (MediaInfo_Open(handle, path) == UIntPtr.Zero) return new string[fields.Length];
                return Array.ConvertAll(fields, field => Decode(
                    MediaInfo_Get(handle, 1, UIntPtr.Zero, field, 1, 0)));
            }
            finally { MediaInfo_Delete(handle); }
        }
    }
}
