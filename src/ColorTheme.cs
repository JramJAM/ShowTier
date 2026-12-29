// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
#if LINUX
using Brush = System.String;
#else
using System.Windows;
using System.Windows.Media;
#endif

namespace AnimeOrganizer
{
    internal sealed class ColorTheme
    {
        internal Dictionary<string, object> Definition { get; private set; }
        public string PairedThemeId { get; private set; }
        public double ScrimOpacity { get; private set; }
        private readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>();
        public Brush Role(string role) { return colors[role]; }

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

        internal static readonly string[] Roles = {
            "appBackground", "navigationBackground", "surface", "alternateSurface", "elevatedSurface",
            "primaryText", "secondaryText", "navigationText", "disabledText", "decorativeBorder",
            "controlBorder", "selectedBorder", "focusIndicator", "navigationFocus", "primaryAction",
            "onPrimaryAction", "primaryHover", "onPrimaryHover", "primaryPressed", "onPrimaryPressed",
            "secondaryAction", "onSecondaryAction", "inputBackground", "inputText", "placeholder",
            "inputBorder", "selectedBackground", "selectedForeground", "linkText", "linkHover",
            "modalScrim", "graphicAccent", "successBackground", "successForeground", "warningBackground",
            "warningForeground", "errorBackground", "errorForeground", "informationBackground", "informationForeground"
        };

        internal static ColorTheme[] Parse(string json)
        {
            Dictionary<string, object> metadata;
            return ReadDocument(json, true, out metadata);
        }

        private static string Text(Dictionary<string, object> entry, string key, bool empty = false)
        {
            object value;
            if (!entry.TryGetValue(key, out value) || !(value is string) ||
                (!empty && string.IsNullOrWhiteSpace((string)value)))
                throw new InvalidDataException("Expected text for " + key + ".");
            return (string)value;
        }

        private static void CheckSchema(Dictionary<string, object> entry)
        {
            object version;
            if (entry.TryGetValue("schemaVersion", out version) &&
                (!(version is ThemeJson.Number) || ((ThemeJson.Number)version).Raw != "2"))
                throw new InvalidDataException("Only schema version 2 is supported when supplied.");
            entry.Remove("schemaVersion");
            entry.Remove("collectionVersion");
        }

        private static double Opacity(Dictionary<string, object> entry, out bool isDefault)
        {
            var number = entry["scrimOpacity"] as ThemeJson.Number;
            if (number == null) throw new InvalidDataException("Expected a number for scrimOpacity.");
            return number.Opacity(out isDefault);
        }

        // Only normalize fields defined by Theme Builder. Nested extensions stay intact.
        private static double Normalize(Dictionary<string, object> entry)
        {
            CheckSchema(entry);
            object value;
            if (entry.TryGetValue("sourceOrder", out value))
            {
                int order;
                if (!(value is ThemeJson.Number) || !int.TryParse(((ThemeJson.Number)value).Raw,
                    NumberStyles.None, CultureInfo.InvariantCulture, out order) || order < 1)
                    throw new InvalidDataException("Expected a positive whole number for sourceOrder.");
                entry.Remove("sourceOrder");
            }
            bool isDefault;
            if (entry.TryGetValue("treatments", out value))
            {
                var options = value as Dictionary<string, object>;
                if (options == null) throw new InvalidDataException("Expected a treatments object.");
                foreach (var state in new[] { "hover", "pressed", "selected", "focus", "disabled" })
                    if (options.ContainsKey(state))
                    {
                        Text(options, state);
                        options.Remove(state);
                    }
                if (options.ContainsKey("scrimOpacity"))
                {
                    Opacity(options, out isDefault);
                    if (!entry.ContainsKey("scrimOpacity")) entry["scrimOpacity"] = options["scrimOpacity"];
                    options.Remove("scrimOpacity");
                }
                if (options.Count == 0) entry.Remove("treatments");
            }
            if (!entry.ContainsKey("scrimOpacity")) return .48;
            double opacity = Opacity(entry, out isDefault);
            if (isDefault) entry.Remove("scrimOpacity");
            return opacity;
        }

        internal static ColorTheme[] ReadDocument(string json, bool allowSingle, out Dictionary<string, object> metadata)
        {
            var root = ThemeJson.Parse(json);
            if (allowSingle && !root.ContainsKey("themes") && root.ContainsKey("swatches"))
                root = new Dictionary<string, object> { { "themes", new object[] { root } } };
            if (root.ContainsKey("collectionVersion")) Text(root, "collectionVersion");
            CheckSchema(root);
            object items;
            if (!root.TryGetValue("themes", out items) || !(items is object[]))
                throw new InvalidDataException("Expected a collection with a themes array.");
            root.Remove("Source");
            root.Remove("themes");
            metadata = root;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var choices = new List<ColorTheme>();
            foreach (var item in (object[])items)
            {
                var entry = item as Dictionary<string, object>;
                if (entry == null) throw new InvalidDataException("Expected a theme object.");
                string id = Text(entry, "id");
                string partner = entry.ContainsKey("pairedThemeId") ? Text(entry, "pairedThemeId") : null;
                if (id.Trim() != id || !ids.Add(id) || (partner != null && partner.Trim() != partner))
                    throw new InvalidDataException("Use unique IDs without surrounding whitespace.");
                string mode = Text(entry, "appearance");
                if (mode != "light" && mode != "dark") throw new InvalidDataException("Expected light or dark.");
                string description = entry.ContainsKey("description") ? Text(entry, "description", true) : "";
                if (description == "") entry.Remove("description");
                var theme = new ColorTheme {
                    Id = id, PairedThemeId = partner, Name = Text(entry, "name"), Definition = entry,
                    Description = description, Mode = mode == "dark" ? "Dark" : "Light", ScrimOpacity = Normalize(entry)
                };
                object swatches, roles;
                entry.TryGetValue("swatches", out swatches);
                entry.TryGetValue("roles", out roles);
                theme.Map(swatches as Dictionary<string, object>, roles as Dictionary<string, object>);
                choices.Add(theme);
            }
            return choices.ToArray();
        }

        private void Map(Dictionary<string, object> swatches, Dictionary<string, object> roles)
        {
            if (swatches == null || roles == null) throw new InvalidDataException("Use five #RRGGBB swatches and valid roles.");
            var palette = new Dictionary<string, Brush>();
            for (int i = 1; i <= 5; i++)
            {
                string key = "s" + i;
                string hex = Text(swatches, key);
                if (!Regex.IsMatch(hex ?? "", @"\A#[0-9a-fA-F]{6}\z")) throw new InvalidDataException("Use five #RRGGBB swatches and valid roles.");
#if LINUX
                var brush = hex;
#else
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();
#endif
                palette.Add(key, brush);
            }
            Swatches = Enumerable.Range(1, 5).Select(i => palette["s" + i]).ToArray();
            foreach (string key in Roles)
            {
                Brush brush;
                if (!palette.TryGetValue(Text(roles, key), out brush))
                    throw new InvalidDataException("Expected a swatch from s1 to s5 for " + key + ".");
                colors.Add(key, brush);
            }
            Func<string, Brush> role = Role;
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
