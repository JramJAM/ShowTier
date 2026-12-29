// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AnimeOrganizer
{
    // Each picker owns its previews. A preview never changes the saved selection.
    internal sealed class PalettePreview
    {
        private readonly int index;
        private bool? appDark;
        internal ColorTheme Current { get; private set; }
        internal ColorTheme Alternate { get; private set; }
        internal bool ChangesName { get { return Alternate != null && Current.Name != Alternate.Name; } }
        internal string ToggleHelp
        {
            get { return Alternate == null ? "" : "Preview " + Alternate.Name + " (" + Alternate.Mode + "). Select the card to apply it."; }
        }

        internal PalettePreview(ColorTheme first, ColorTheme partner, int index)
        {
            Current = first;
            Alternate = partner;
            this.index = index;
        }

        internal void Toggle()
        {
            if (Alternate == null) return;
            ColorTheme old = Current;
            Current = Alternate;
            Alternate = old;
        }

        internal bool FollowMode(bool dark)
        {
            if (appDark == dark) return false;
            appDark = dark;
            if (Alternate == null || Current.Dark == dark) return false;
            Toggle();
            return true;
        }

        internal bool HasOverride(bool dark) { return appDark == dark && Alternate != null && Current.Dark != dark; }

        internal static int Compare(PalettePreview left, PalettePreview right)
        {
            if (left == right) return 0;
            if (left == null) return -1;
            if (right == null) return 1;
            int order = StringComparer.CurrentCultureIgnoreCase.Compare(left.Current.Name, right.Current.Name);
            return order == 0 ? left.index.CompareTo(right.index) : order;
        }
    }

    internal sealed class PaletteLibrary
    {
        private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;
        private readonly string file, preference;
        private byte[] original;
        private Dictionary<string, object> metadata = new Dictionary<string, object>();
        private Dictionary<string, ColorTheme> byId = new Dictionary<string, ColorTheme>(Ids);
        private string unavailable, preferenceWarning, defaultsWarning;
        internal ColorTheme[] Themes { get; private set; }
        internal ColorTheme Selected { get; private set; }
        internal bool? DarkMode { get; private set; }
        internal string Warning { get { return unavailable ?? preferenceWarning ?? defaultsWarning; } }
        internal event Action Changed;

        internal string SelectionLabel
        {
            get
            {
                if (Selected != null)
                    return Selected.Name + (Partner(Selected) == null ? "" : " (" + Selected.Mode + ")");
                return DarkMode == null ? "System Default" : DarkMode.Value ? "Dark mode" : "Light mode";
            }
        }

        internal static string DefaultPath
        {
            get
            {
                string folder = Path.GetDirectoryName(typeof(PaletteLibrary).Assembly.Location);
#if !LINUX
                folder = Path.Combine(folder, "app");
#endif
                return Path.Combine(folder, "assets", "JAM Themes.json");
            }
        }

        internal PaletteLibrary(string appearancePath)
        {
            // The versioned paths are the migration boundary. Never read, rename or
            // overwrite the previous imported library, even for matching default IDs.
            string folder = Path.GetDirectoryName(appearancePath);
            file = Path.Combine(folder, "color-themes-v1.local.json");
            preference = Path.Combine(folder, "appearance-v1.local.json");
            Themes = new ColorTheme[0];
            try
            {
                RejectLink(folder);
                RejectLink(file);
                if (File.Exists(file))
                {
                    original = ReadBytes(file);
                    Install(ColorTheme.ReadDocument(ThemeJson.Utf8.GetString(original), false, out metadata));
                }
            }
            catch (Exception ex)
            {
                if (!FileError(ex)) throw;
                unavailable = "Cannot read saved color themes. Check color-themes-v1.local.json in the settings folder and restart.";
            }

            if (unavailable == null)
            {
                try { LoadDefaults(); }
                catch (Exception ex)
                {
                    if (!FileError(ex)) throw;
                    defaultsWarning = "Cannot load JAM Themes.json. Check the app's assets folder.";
                }
            }

            try
            {
                RejectLink(preference);
                bool legacy = !File.Exists(preference);
                string path = legacy ? appearancePath : preference;
                if (!File.Exists(path)) return;
                object saved = LocalData.Read<object>(path);
                if (saved is bool) DarkMode = (bool)saved;
                else if (Equals(saved, "system:light")) DarkMode = false;
                else if (Equals(saved, "system:dark")) DarkMode = true;
                else if (!legacy && saved is string && ((string)saved).StartsWith("theme:", StringComparison.Ordinal))
                {
                    Selected = Find(((string)saved).Substring(6));
                    if (Selected == null) preferenceWarning = "The selected color theme is unavailable. Using System Default.";
                }
            }
            catch (Exception)
            {
                preferenceWarning = "Cannot read the saved appearance. Using System Default.";
            }
        }

        private void LoadDefaults()
        {
            Dictionary<string, object> bundled;
            var defaults = ColorTheme.ReadDocument(ThemeJson.Utf8.GetString(ReadBytes(DefaultPath)), false, out bundled);
            if (original == null) metadata = bundled;
            var seen = new HashSet<string>(Ids);
            object offered;
            if (metadata.TryGetValue("jamDefaultThemes", out offered) && offered is object[])
                seen.UnionWith(((object[])offered).OfType<string>());
            var next = new List<ColorTheme>(Themes);
            foreach (var theme in defaults)
                if (seen.Add(theme.Id) && !byId.ContainsKey(theme.Id)) next.Add(theme);
            metadata["jamDefaultThemes"] = seen.OrderBy(id => id, Ids).ToArray();
            Install(next.ToArray());
            // Materialize an independent, writable copy once. A later empty library
            // is deliberate. Only newly shipped IDs are offered in future upgrades.
            if (original == null)
            {
                try { Save(Themes); }
                catch (Exception ex)
                {
                    if (!FileError(ex)) throw;
                    defaultsWarning = "Could not save the default themes. Check the settings folder and restart.";
                }
            }
        }

        private void Install(ColorTheme[] items)
        {
            Themes = items;
            byId = items.ToDictionary(t => t.Id, Ids);
        }

        private ColorTheme Find(string id)
        {
            ColorTheme result;
            return id != null && byId.TryGetValue(id, out result) ? result : null;
        }

        internal ColorTheme Partner(ColorTheme item)
        {
            var other = item == null ? null : Find(item.PairedThemeId);
            return other != null && other.Dark != item.Dark && Ids.Equals(other.PairedThemeId, item.Id) ? other : null;
        }

        internal List<PalettePreview> CreatePreviews(bool dark, IEnumerable<PalettePreview> previous = null)
        {
            var manual = new HashSet<string>(Ids);
            if (previous != null)
                foreach (var preview in previous)
                    if (preview != null && preview.HasOverride(dark)) manual.Add(preview.Current.Id);
            var cards = new List<PalettePreview>();
            var grouped = new HashSet<string>(Ids);
            for (int i = 0; i < Themes.Length; i++)
            {
                var first = Themes[i];
                if (grouped.Contains(first.Id)) continue;
                var other = Partner(first);
                if (other != null) grouped.Add(other.Id);
                var card = new PalettePreview(first, other, i);
                card.FollowMode(dark);
                if (card.Alternate != null && manual.Contains(card.Alternate.Id)) card.Toggle();
                cards.Add(card);
            }
            cards.Sort(PalettePreview.Compare);
            return cards;
        }

        internal string ToggleHelp(bool dark)
        {
            var partner = Partner(Selected);
            string target = partner == null ? (dark ? "light mode" : "dark mode") : partner.Name + " (" + partner.Mode + ")";
            return "Click to switch to " + target + ". Right-click or Shift-click to restore System Default.";
        }

        internal void ToggleAppearance(bool dark, bool reset)
        {
            var other = reset ? null : Partner(Selected);
            Choose(other, reset || other != null ? (bool?)null : !dark);
        }

        internal void Select(string id)
        {
            var item = Find(id);
            if (id == null || item != null) Choose(item, null);
        }

        private void Choose(ColorTheme item, bool? mode)
        {
            Selected = item;
            DarkMode = mode;
            try
            {
                RejectLink(Path.GetDirectoryName(preference));
                RejectLink(preference);
                LocalData.Write(preference, item != null ? "theme:" + item.Id :
                    mode == null ? "system:default" : mode.Value ? "system:dark" : "system:light");
                preferenceWarning = null;
            }
            catch (Exception) { preferenceWarning = "Could not remember the appearance. It applies only to this session."; }
            Notify();
        }

        private void Notify()
        {
            if (Changed != null) Changed();
        }

        internal async Task<string> ImportAsync(string path)
        {
            if (unavailable != null) return unavailable;
            int added, skipped;
            try
            {
                var incoming = await Task.Run(() => ColorTheme.Parse(ThemeJson.Utf8.GetString(ReadBytes(path))));
                if (incoming.Length == 0) return "This collection has no themes.";
                var additions = incoming.Where(t => !byId.ContainsKey(t.Id)).ToArray();
                added = additions.Length;
                skipped = incoming.Length - added;
                if (added == 0) return "Skipped " + skipped + ". All theme IDs are already in your library.";
                Save(Themes.Concat(additions).ToArray());
            }
            catch (Exception ex)
            {
                if (!FileError(ex)) throw;
                return "Could not add themes. " + ex.Message;
            }
            Notify();
            return (added == 1 ? "Added 1 theme." : "Added " + added + " themes.") +
                (skipped == 0 ? "" : " Skipped " + skipped + " existing " + (skipped == 1 ? "ID." : "IDs."));
        }

        internal string Remove(string id)
        {
            if (unavailable != null) return unavailable;
            var item = Find(id);
            if (item == null) return "Choose a theme in your library.";
            bool active = item == Selected;
            try { Save(Themes.Where(t => t != item).ToArray()); }
            catch (Exception ex)
            {
                if (!FileError(ex)) throw;
                return "Could not remove theme. " + ex.Message;
            }
            if (active) Choose(null, null);
            else Notify();
            return active ? "Theme removed. System Default selected." : "Theme removed.";
        }

        private static bool FileError(Exception ex)
        {
            return ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException ||
                ex is System.Text.RegularExpressions.RegexMatchTimeoutException;
        }

        private static void RejectLink(string path)
        {
#if LINUX
            if (new FileInfo(path).LinkTarget != null)
#else
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
#endif
                throw new IOException("Choose the actual file or folder instead of a link.");
        }

        private static byte[] ReadBytes(string path)
        {
            RejectLink(path);
            using (var stream = File.OpenRead(path)) return ReadBytes(stream);
        }

        private static byte[] ReadBytes(Stream stream)
        {
            if (stream.Length > ThemeJson.MaxBytes) throw new InvalidDataException("Choose a JSON file up to 16 MiB.");
            var bytes = new byte[stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
            return bytes;
        }

        private byte[] Document(IEnumerable<ColorTheme> items)
        {
            var root = new Dictionary<string, object> { { "Source", "https://github.com/JramJAM" } };
            foreach (var pair in metadata) root.Add(pair.Key, pair.Value);
            root.Add("themes", items.Select(t => t.Definition).ToArray());
            return ThemeJson.Serialize(root);
        }

        private void Save(ColorTheme[] next)
        {
            byte[] bytes = Document(next);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            Write(file, bytes, original);
            original = bytes;
            Install(next);
        }

        private static string Stage(string target, byte[] bytes)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(target));
            RejectLink(folder);
            RejectLink(target);
            string temp = Path.Combine(folder, Path.GetRandomFileName());
#if LINUX
            var stream = new FileStream(temp, new FileStreamOptions {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            });
#else
            var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
#endif
            try
            {
                using (stream)
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                return temp;
            }
            catch { File.Delete(temp); throw; }
        }

        private static void Write(string target, byte[] bytes, byte[] expected)
        {
            string temp = Stage(target, bytes);
            try
            {
                if (expected == null) File.Move(temp, target);
                else
                {
                    RejectLink(target);
                    if ((File.GetAttributes(target) & FileAttributes.ReadOnly) != 0)
                        throw new IOException("This file is read-only.");
                    using (var current = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    {
                        if (!expected.SequenceEqual(ReadBytes(current)))
                            throw new IOException("The library has changed on disk. Restart ShowTier before editing it.");
                        File.Replace(temp, target, null);
                    }
                }
                temp = null;
            }
            finally { if (temp != null) File.Delete(temp); }
        }

        private static bool ValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 250 ||
                name.Any(c => c < ' ' || "<>:\"/\\|?*".IndexOf(c) >= 0)) return false;
#if LINUX
            if (Encoding.UTF8.GetByteCount(name) > 250) return false;
#endif
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Contains(stem)) return false;
            return !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                "123456789\u00b9\u00b2\u00b3".IndexOf(stem[3]) >= 0);
        }

        internal string FileName(ColorTheme item, bool pair)
        {
            if (item == null) return "JAM Themes.json";
            string name = item.Name;
            if (!pair && Themes.Any(t => Ids.Equals(t.Name, item.Name) && t.Dark != item.Dark)) name += " " + item.Mode;
            return ValidName(name) ? name + ".json" : "theme.json";
        }

        private ColorTheme[] Pair(ColorTheme item)
        {
            var other = Partner(item);
            if (other == null) throw new InvalidDataException("Choose a linked light and dark theme.");
            return item.Dark ? new[] { other, item } : new[] { item, other };
        }

        internal void Export(string path, ColorTheme item = null, bool pair = false)
        {
            if (unavailable != null) throw new IOException(unavailable);
            Write(path, Document(item == null ? Themes : pair ? Pair(item) : new[] { item }), null);
        }

        internal void ExportSeparate(string folder, ColorTheme item)
        {
            var variants = Pair(item);
            string[] paths = variants.Select(t => t.Name + (Ids.Equals(variants[0].Name, variants[1].Name)
                ? " " + t.Mode : "")).Select(name => {
                    if (!ValidName(name)) throw new IOException("Choose a valid file name by exporting the theme individually.");
                    var path = Path.Combine(folder, name + ".json");
                    if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A file already exists. Choose a different folder.");
                    return path;
                }).ToArray();
            var staged = new string[2];
            int written = 0;
            try
            {
                for (int i = 0; i < 2; i++) staged[i] = Stage(paths[i], Document(new[] { variants[i] }));
                for (; written < 2; written++) File.Move(staged[written], paths[written]);
            }
            catch (Exception ex)
            {
                if (!FileError(ex)) throw;
                throw new IOException("Exported " + written + " of 2 files. " + ex.Message, ex);
            }
            finally
            {
                for (int i = written; i < 2; i++) if (staged[i] != null) File.Delete(staged[i]);
            }
        }
    }
}
