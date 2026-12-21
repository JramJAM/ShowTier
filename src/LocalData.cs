// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;
using System.Runtime.Serialization.Json;

namespace AnimeOrganizer
{
    internal static class LocalData
    {
#if CORE_TESTS
        internal static string Root { get; set; }
#elif LINUX
        internal static string Root
        {
            get
            {
                var directory = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                if (string.IsNullOrEmpty(directory) || !Path.IsPathFullyQualified(directory))
                    directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                if (!Path.IsPathFullyQualified(directory))
                    throw new IOException("Set a home directory or an absolute XDG_CONFIG_HOME to save ShowTier settings.");
                return Path.Combine(directory, "jam-video-library-sorter");
            }
        }
#else
        internal static string Root
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Intelligent Anime Library Organizer"); }
        }
#endif

        public static T Read<T>(string path)
        {
            using (var stream = File.OpenRead(path))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        public static void Write<T>(string path, T data)
        {
            WriteAtomic(path, stream => new DataContractJsonSerializer(typeof(T)).WriteObject(stream, data));
        }

        internal static void WriteAtomic(string path, Action<Stream> write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = File.Create(temporary))
                {
                    write(stream);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
