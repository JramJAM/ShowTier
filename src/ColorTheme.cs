// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
#if LINUX
using Brush = System.String;
using System.Text.Json;
#else
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
#endif

namespace AnimeOrganizer
{
    internal sealed class ColorTheme
    {
        private const int MaxBytes = 16 * 1024 * 1024;
        private Dictionary<string, object> definition;

        internal static readonly ColorTheme SystemDefault = new ColorTheme {
            Id = "system:default", Name = "System Default",
            Mode = "Automatic",
#if LINUX
            Description = "Follow desktop colors and appearance."
#else
            Description = "Follow Windows colors and appearance."
#endif
        };

        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Description { get; private set; }
        public string Mode { get; private set; }
        public Brush[] Swatches { get; private set; }
        public bool Dark { get { return Mode == "Dark"; } }
        private readonly Dictionary<object, Brush> resources = new Dictionary<object, Brush>();

        // The gallery previews use the same mapped brushes as the running organizer.
        public Brush this[string role]
        {
            get
            {
                Brush brush;
                return resources.TryGetValue(role, out brush) ? brush : null;
            }
        }

#if LINUX
        // Preserve extension fields when saving imported collections on either platform.
        private static object Decode(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    return value.EnumerateObject().ToDictionary(p => p.Name, p => Decode(p.Value));
                case JsonValueKind.Array: return value.EnumerateArray().Select(Decode).ToArray();
                case JsonValueKind.String: return value.GetString();
                case JsonValueKind.Number when value.TryGetInt32(out int n): return n;
                case JsonValueKind.Null: return null;
                default: return value.Clone();
            }
        }

        private static object Deserialize(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
                return Decode(document.RootElement);
            }
            catch (JsonException ex) { throw new FormatException("Invalid JSON.", ex); }
        }
#else
        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 32 };
        }

        private static object Deserialize(string json)
        {
            return Serializer().DeserializeObject(json);
        }
#endif

        internal static ColorTheme[] Read(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                if (stream.Length > MaxBytes) throw new InvalidDataException("Choose a theme file up to 16 MB.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                    return Parse(reader.ReadToEnd());
            }
        }

        internal static void Save(string path, IList<ColorTheme> themes)
        {
            var collection = new { schemaVersion = 2, collectionVersion = "2.0.0",
                themes = themes.Select(theme => theme.definition).ToArray() };
#if LINUX
            var bytes = JsonSerializer.SerializeToUtf8Bytes(collection);
#else
            var bytes = Encoding.UTF8.GetBytes(Serializer().Serialize(collection));
#endif
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Reduce the collection to 16 MB or less.");
            LocalData.WriteAtomic(path, stream => stream.Write(bytes, 0, bytes.Length));
        }

        internal static ColorTheme[] Parse(string json)
        {
            try
            {
                var root = Deserialize(json) as Dictionary<string, object>;
                if (root == null || !Equals(root["schemaVersion"], 2)) throw new FormatException();
                var entries = root.ContainsKey("themes") ? (object[])root["themes"] : new object[] { root };
                if (entries == null) throw new FormatException();
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SystemDefault.Id };
                var choices = new List<ColorTheme>();
                foreach (var item in entries)
                {
                    var entry = item as Dictionary<string, object>;
                    if (entry == null || !Equals(entry["schemaVersion"], 2)) throw new FormatException();
                    var id = (string)entry["id"];
                    var name = (string)entry["name"];
                    var mode = (string)entry["appearance"];
                    if (String.IsNullOrWhiteSpace(id) || id.Trim() != id || !ids.Add(id) ||
                        String.IsNullOrWhiteSpace(name) || (mode != "light" && mode != "dark"))
                        throw new FormatException();
                    var theme = new ColorTheme { Id = id, Name = name, definition = entry,
                        Description = entry.ContainsKey("description") ? (string)entry["description"] : "",
                        Mode = mode == "dark" ? "Dark" : "Light" };
                    theme.Map(entry["swatches"] as Dictionary<string, object>, entry["roles"] as Dictionary<string, object>);
                    choices.Add(theme);
                }
                return choices.ToArray();
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is InvalidOperationException || ex is FormatException ||
                    ex is KeyNotFoundException || ex is OverflowException || ex is InvalidCastException)) throw;
                throw new InvalidDataException("Choose a schema 2 JSON theme or collection with unique IDs, five swatches and valid color roles.", ex);
            }
        }

        private void Map(Dictionary<string, object> swatches, Dictionary<string, object> roles)
        {
            if (swatches == null || roles == null) throw new FormatException();
            var palette = new Dictionary<string, Brush>();
            for (int i = 1; i <= 5; i++)
            {
                string key = "s" + i;
                string hex = (string)swatches[key];
                if (!Regex.IsMatch(hex ?? "", @"\A#[0-9a-fA-F]{6}\z")) throw new FormatException();
#if LINUX
                var brush = hex;
#else
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();
#endif
                palette.Add(key, brush);
            }
            Swatches = Enumerable.Range(1, 5).Select(i => palette["s" + i]).ToArray();
            Func<string, Brush> role = key => palette[(string)roles[key]];
            resources["WindowSurface"] = role("appBackground");
            resources["Surface"] = resources["StatusNeutral"] = role("surface");
            resources["AlternateRow"] = role("alternateSurface");
            resources["PopupSurface"] = role("elevatedSurface");
            resources["Text"] = resources["HeadingText"] = resources["ArrowBrush"] = role("primaryText");
            resources["Muted"] = role("secondaryText");
            resources["DisabledText"] = role("disabledText");
            resources["HeaderSurface"] = role("navigationBackground");
            resources["HeaderText"] = resources["HeaderSecondaryText"] = role("navigationText");
            resources["InputSurface"] = role("inputBackground");
            resources["InputBorder"] = role("inputBorder");
            resources["InputText"] = role("inputText");
            resources["SurfaceBorder"] = resources["GridLine"] = role("decorativeBorder");
            resources["ControlBorder"] = role("controlBorder");
            resources["AccentEdge"] = role("focusIndicator");
            resources["SelectedBorder"] = role("selectedBorder");
            resources["Selection"] = role("primaryAction");
            resources["SelectionText"] = role("onPrimaryAction");
            resources["ActionHover"] = role("primaryHover");
            resources["HoverText"] = role("onPrimaryHover");
            resources["ActionPressed"] = role("primaryPressed");
            resources["PressedText"] = role("onPrimaryPressed");
            resources["ButtonSurface"] = role("secondaryAction");
            resources["ButtonText"] = resources["ConflictText"] = role("onSecondaryAction");
            resources["OptionSelection"] = role("selectedBackground");
            resources["OptionText"] = role("selectedForeground");
            resources["DuplicateRow"] = resources["StatusMoved"] = role("successBackground");
            resources["SuccessText"] = role("successForeground");
            resources["StatusReview"] = role("warningBackground");
            resources["WarningText"] = role("warningForeground");
            resources["StatusMove"] = role("informationBackground");
            resources["InfoText"] = role("informationForeground");
            resources["ConflictRow"] = resources["StatusFailed"] = role("errorBackground");
            resources["ErrorText"] = role("errorForeground");
        }

#if !LINUX
        internal void Apply(ResourceDictionary target)
        {
            foreach (var pair in resources) target[pair.Key] = pair.Value;
            target[SystemColors.WindowBrushKey] = this["WindowSurface"];
            target[SystemColors.ScrollBarBrushKey] = this["AlternateRow"];
            target[SystemColors.MenuBrushKey] = this["PopupSurface"];
            target[SystemColors.WindowTextBrushKey] = this["Text"];
            target[SystemColors.MenuTextBrushKey] = this["Text"];
            target[SystemColors.GrayTextBrushKey] = this["DisabledText"];
            target[SystemColors.ControlDarkBrushKey] = this["ControlBorder"];
            target[SystemColors.ControlBrushKey] = this["ButtonSurface"];
            target[SystemColors.ControlTextBrushKey] = this["ButtonText"];
            target[SystemColors.HighlightBrushKey] = this["OptionSelection"];
            target[SystemColors.InactiveSelectionHighlightBrushKey] = this["OptionSelection"];
            target[SystemColors.HighlightTextBrushKey] = this["OptionText"];
            target[SystemColors.InactiveSelectionHighlightTextBrushKey] = this["OptionText"];
            target["DarkFrame"] = Dark;
            // The same swatch may represent several statuses. Keep text labels visible.
            target["ContrastLabelVisibility"] = Visibility.Visible;
        }
#endif
    }
}
