using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;

namespace AnimeOrganizer
{
    internal sealed class ColorTheme
    {
        private sealed class Collection
        {
            public int schemaVersion { get; set; }
            public Entry[] themes { get; set; }
        }

        private sealed class Entry
        {
            public int schemaVersion { get; set; }
            public string id { get; set; }
            public string name { get; set; }
            public string appearance { get; set; }
            public string description { get; set; }
            public Dictionary<string, string> swatches { get; set; }
            public Dictionary<string, string> roles { get; set; }
        }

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

        internal static List<ColorTheme> Load()
        {
            var choices = new List<ColorTheme> {
                new ColorTheme { Id = "system:default", Name = "System Default",
                    Description = "Follow Windows colors and appearance.", Mode = "Automatic" }
            };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("modern-color-schemes.json"))
            {
                if (stream == null) return choices;
                using (var reader = new StreamReader(stream))
                    choices.AddRange(Parse(reader.ReadToEnd()));
            }
            return choices;
        }

        internal static ColorTheme[] Parse(string json)
        {
            try
            {
                var catalog = new JavaScriptSerializer().Deserialize<Collection>(json);
                if (catalog == null || catalog.schemaVersion != 2 || catalog.themes == null)
                    return new ColorTheme[0];
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var choices = new List<ColorTheme>();
                foreach (var entry in catalog.themes)
                {
                    if (entry == null || entry.schemaVersion != 2 || String.IsNullOrWhiteSpace(entry.name) ||
                        !Regex.IsMatch(entry.id ?? "", @"\A[a-z0-9][a-z0-9-]*\z") || !ids.Add(entry.id) ||
                        (entry.appearance != "light" && entry.appearance != "dark") ||
                        entry.swatches == null || entry.roles == null) return new ColorTheme[0];
                    var theme = new ColorTheme { Id = entry.id, Name = entry.name, Description = entry.description,
                        Mode = entry.appearance == "dark" ? "Dark" : "Light" };
                    theme.Map(entry);
                    choices.Add(theme);
                }
                return choices.ToArray();
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            catch (KeyNotFoundException) { }
            catch (OverflowException) { }
            return new ColorTheme[0];
        }

        private void Map(Entry entry)
        {
            var palette = new Dictionary<string, Brush>();
            for (int i = 1; i <= 5; i++)
            {
                string key = "s" + i;
                string hex = entry.swatches[key];
                if (!Regex.IsMatch(hex ?? "", @"\A#[0-9a-fA-F]{6}\z")) throw new FormatException();
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();
                palette.Add(key, brush);
            }
            Swatches = Enumerable.Range(1, 5).Select(i => palette["s" + i]).ToArray();
            Func<string, Brush> role = key => palette[entry.roles[key]];
            resources["WindowSurface"] = resources[SystemColors.WindowBrushKey] = role("appBackground");
            resources["Surface"] = resources["StatusNeutral"] = role("surface");
            resources["AlternateRow"] = resources[SystemColors.ScrollBarBrushKey] = role("alternateSurface");
            resources["PopupSurface"] = resources[SystemColors.MenuBrushKey] = role("elevatedSurface");
            resources["Text"] = resources["HeadingText"] = resources["ArrowBrush"] =
                resources[SystemColors.WindowTextBrushKey] = resources[SystemColors.MenuTextBrushKey] = role("primaryText");
            resources["Muted"] = role("secondaryText");
            resources["DisabledText"] = resources[SystemColors.GrayTextBrushKey] = role("disabledText");
            resources["HeaderSurface"] = role("navigationBackground");
            resources["HeaderText"] = resources["HeaderSecondaryText"] = role("navigationText");
            resources["InputSurface"] = role("inputBackground");
            resources["InputBorder"] = role("inputBorder");
            resources["InputText"] = role("inputText");
            resources["SurfaceBorder"] = resources["GridLine"] = role("decorativeBorder");
            resources["ControlBorder"] = resources[SystemColors.ControlDarkBrushKey] = role("controlBorder");
            resources["AccentEdge"] = role("focusIndicator");
            resources["SelectedBorder"] = role("selectedBorder");
            resources["Selection"] = role("primaryAction");
            resources["SelectionText"] = role("onPrimaryAction");
            resources["ActionHover"] = role("primaryHover");
            resources["HoverText"] = role("onPrimaryHover");
            resources["ActionPressed"] = role("primaryPressed");
            resources["PressedText"] = role("onPrimaryPressed");
            resources["ButtonSurface"] = resources[SystemColors.ControlBrushKey] = role("secondaryAction");
            resources["ButtonText"] = resources["ConflictText"] = resources[SystemColors.ControlTextBrushKey] = role("onSecondaryAction");
            resources["OptionSelection"] = resources[SystemColors.HighlightBrushKey] =
                resources[SystemColors.InactiveSelectionHighlightBrushKey] = role("selectedBackground");
            resources["OptionText"] = resources[SystemColors.HighlightTextBrushKey] =
                resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = role("selectedForeground");
            resources["DuplicateRow"] = resources["StatusMoved"] = role("successBackground");
            resources["SuccessText"] = role("successForeground");
            resources["StatusReview"] = role("warningBackground");
            resources["WarningText"] = role("warningForeground");
            resources["StatusMove"] = role("informationBackground");
            resources["InfoText"] = role("informationForeground");
            resources["ConflictRow"] = resources["StatusFailed"] = role("errorBackground");
            resources["ErrorText"] = role("errorForeground");
        }

        internal void Apply(ResourceDictionary target)
        {
            foreach (var pair in resources) target[pair.Key] = pair.Value;
            target["DarkFrame"] = Dark;
            // The same swatch may represent several statuses. Keep text labels visible.
            target["ContrastLabelVisibility"] = Visibility.Visible;
        }
    }
}
