// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;
using System.Linq;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class ShowTierWindow
    {
        private readonly Gtk.Entry[] paths = new Gtk.Entry[4];
        private readonly Gtk.Entry[] limits = new Gtk.Entry[4];
        private readonly ComboBoxText presets = Options("Library preset");
        private readonly ComboBoxText mode = Options("Sort by", "File size (GB)", "Bitrate (Mbps)");
        private readonly SpinButton workers = new SpinButton(1, Organizer.MaxParallelShows, 1) { Numeric = true };
        private readonly Label validation = Text("", true);
        private readonly string[][] drafts = new string[2][];
        private SortingMode selectedMode;
        private Settings settings;
        private Button save, delete;
        private bool loading, damaged;

        private void ConfigureSettings()
        {
            sidebar.BorderWidth = 12;
            sidebar.PackStart(Heading("Library preset"), false, false, 0);
            sidebar.PackStart(presets, false, false, 0);
            var presetActions = Line();
            save = Command("Save preset…", SavePreset);
            delete = Command("_Delete…", DeletePreset);
            presetActions.PackStart(save, true, true, 0);
            presetActions.PackStart(delete, false, false, 0);
            sidebar.PackStart(presetActions, false, false, 0);
            sidebar.PackStart(new Separator(Orientation.Horizontal), false, false, 1);
            for (int i = 0; i < paths.Length; i++)
            {
                string name = Organizer.SourceNames[i];
                var box = paths[i] = new Gtk.Entry { WidthChars = 12, PlaceholderText = i == 3 ? "Optional source" : "Choose a folder" };
                box.Accessible.Name = name + " folder";
                box.Changed += delegate { box.TooltipText = box.Text; Edited(); };
                var browse = Command("…", () => Browse(name, box));
                browse.TooltipText = browse.Accessible.Name = "Choose " + name + " folder";
                var line = Line();
                line.PackStart(box, true, true, 0);
                line.PackEnd(browse, false, false, 0);
                var pair = Stack(3);
                pair.PackStart(Heading(i == 3 ? "Staging · optional" : name), false, false, 0);
                pair.PackStart(line, false, false, 0);
                sidebar.PackStart(pair, false, false, 0);
            }

            sidebar.PackStart(new Separator(Orientation.Horizontal), false, false, 1);
            var controls = Line();
            controls.PackStart(Heading("Sort by"), false, false, 0);
            controls.PackEnd(mode, true, true, 0);
            sidebar.PackStart(controls, false, false, 0);
            var grid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
            string[] labels = { "Gigas at least", "High minimum", "High maximum", "Low under" };
            for (int i = 0; i < limits.Length; i++)
            {
                var entry = limits[i] = new Gtk.Entry { WidthChars = 9, Hexpand = true };
                entry.Accessible.Name = labels[i];
                grid.Attach(Text(labels[i]), 0, i, 1, 1);
                grid.Attach(entry, 1, i, 1, 1);
                entry.Changed += delegate { Edited(); };
            }
            sidebar.PackStart(grid, false, false, 0);
            sidebar.PackStart(validation, false, false, 0);
            validation.NoShowAll = true;
            sidebar.PackStart(Text("Shared cutoffs count toward the higher tier. Bitrate includes audio.", true), false, false, 0);
            var parallel = Line();
            workers.Accessible.Name = "Shows scanned at once";
            parallel.PackStart(Text("Shows at once"), false, false, 0);
            parallel.PackEnd(workers, false, false, 0);
            sidebar.PackStart(parallel, false, false, 0);
            mode.Changed += delegate {
                if (loading || mode.Active == -1) return;
                drafts[(int)selectedMode] = limits.Select(e => e.Text).ToArray();
                DisplayLimits((SortingMode)mode.Active);
                Edited();
            };
            presets.Changed += delegate {
                if (loading) return;
                var preset = CurrentPreset;
                LoadPreset(preset);
                if (preset != null) Persist(new Settings { Presets = settings.Presets, Selected = preset.Name });
            };
            try { settings = Settings.Load(); }
            catch (Exception)
            {
                damaged = true;
                settings = Settings.Defaults();
                sidebar.PackStart(Text("Presets are read-only. Repair or rename this file and restart the app.\n" + Settings.FilePath, true),
                    false, false, 0);
                status.Text = "Saved presets could not be read. The original file is unchanged.";
            }
            ShowPresets();
        }

        private Preset CurrentPreset => settings.Presets.FirstOrDefault(p => p.Name == presets.ActiveText);

        private void Browse(string name, Gtk.Entry entry)
        {
            var picker = new FileChooserDialog("Choose " + name + " folder", Window, FileChooserAction.SelectFolder,
                "_Cancel", ResponseType.Cancel, "_Select", ResponseType.Accept) { LocalOnly = true };
            if (Directory.Exists(entry.Text)) picker.SetCurrentFolder(entry.Text);
            if (picker.Run() == (int)ResponseType.Accept) entry.Text = picker.Filename;
            picker.Destroy();
        }

        private void ShowPresets()
        {
            loading = true;
            presets.RemoveAll();
            var ordered = settings.Presets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var preset in ordered) presets.AppendText(preset.Name);
            presets.Active = ordered.Count == 0 ? -1 : Math.Max(0, ordered.FindIndex(p => p.Name == settings.Selected));
            LoadPreset(CurrentPreset);
        }

        private void LoadPreset(Preset preset)
        {
            loading = true;
            for (int i = 0; i < paths.Length; i++) paths[i].Text = preset?.Paths.ElementAtOrDefault(i) ?? "";
            workers.Value = preset?.ParallelShows > 0 ? Math.Min(preset.ParallelShows, Organizer.MaxParallelShows) : Organizer.DefaultParallelShows;
            drafts[0] = Preview.FormatCriteria(preset?.Criteria ?? TierCriteria.DefaultSize, SortingMode.FileSize);
            drafts[1] = Preview.FormatCriteria(preset?.BitrateCriteria ?? TierCriteria.DefaultBitrate, SortingMode.Bitrate);
            DisplayLimits(preset?.Mode == SortingMode.Bitrate ? SortingMode.Bitrate : SortingMode.FileSize);
            delete.Sensitive = !damaged && preset != null;
            Edited();
        }

        private void DisplayLimits(SortingMode selected)
        {
            loading = true;
            mode.Active = (int)(selectedMode = selected);
            for (int i = 0; i < limits.Length; i++) limits[i].Text = drafts[mode.Active][i];
            loading = false;
        }

        private string ReadLimits(SortingMode selected, out TierCriteria criteria)
        {
            var fields = selected == selectedMode ? limits.Select(box => box.Text).ToArray() : drafts[(int)selected];
            return Preview.ReadCriteria(selected, fields, out criteria);
        }

        private void Edited()
        {
            if (loading) return;
            validation.Text = ReadLimits(selectedMode, out _) ?? "";
            validation.Visible = validation.Text.Length != 0;
            save.Sensitive = !damaged && !validation.Visible;
            if (roots != null)
            {
                ResetPreview();
                status.Text = "Settings changed. Scan again to refresh the preview.";
            }
            UpdateButtons();
        }

        private void ResetPreview()
        {
            store.Clear();
            roots = null;
            rows.Clear();
            search.Text = "";
            filter.Active = 0;
            Refresh();
        }

        private bool Persist(Settings updated)
        {
            if (damaged) return false;
            try
            {
                updated.Save();
                settings = updated;
                return true;
            }
            catch (Exception ex) { Error(Window, "Could not save presets", ex); return false; }
        }

        private string[] ReadPaths() => Organizer.NormalizePaths(paths.Select(box => box.Text).ToArray());

        private void SavePreset()
        {
            try
            {
                var locations = ReadPaths();
                string error = ReadLimits(SortingMode.FileSize, out var size);
                if (error != null) throw new InvalidDataException("File size mode. " + error);
                error = ReadLimits(SortingMode.Bitrate, out var bitrate);
                if (error != null) throw new InvalidDataException("Bitrate mode. " + error);
                var dialog = new Dialog("Save library preset", Window, DialogFlags.Modal,
                    "_Cancel", ResponseType.Cancel, "_Save", ResponseType.Ok) { BorderWidth = 12, DefaultResponse = ResponseType.Ok };
                var field = new Gtk.Entry { WidthChars = 36, Text = CurrentPreset?.Name ?? "", MaxLength = 100, ActivatesDefault = true };
                field.Accessible.Name = "Preset name";
                dialog.ContentArea.PackStart(Text("Preset name"), false, false, 5);
                dialog.ContentArea.PackStart(field, false, false, 5);
                dialog.ShowAll();
                field.GrabFocus();
                field.SelectRegion(0, -1);
                var name = dialog.Run() == (int)ResponseType.Ok ? field.Text.Trim() : "";
                dialog.Destroy();
                if (name.Length == 0) return;
                var old = settings.Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (old != null && !Confirm(Window, "Replace preset", "Replace the settings saved for “" + old.Name + "”?")) return;
                var updated = new Settings { Presets = settings.Presets.Where(p => p != old).ToList(), Selected = name };
                updated.Presets.Add(new Preset { Name = name, Paths = locations, Mode = selectedMode, Criteria = size,
                    BitrateCriteria = bitrate, ParallelShows = workers.ValueAsInt });
                if (Persist(updated)) { ShowPresets(); status.Text = "Saved “" + name + "”."; }
            }
            catch (Exception ex) { Error(Window, "Could not save preset", ex); }
        }

        private void DeletePreset()
        {
            var preset = CurrentPreset;
            if (preset == null || !Confirm(Window, "Delete preset", "Delete the saved preset “" + preset.Name + "”?")) return;
            var rest = settings.Presets.Where(p => p != preset).OrderBy(p => p.Name).ToList();
            if (Persist(new Settings { Presets = rest, Selected = rest.FirstOrDefault()?.Name })) ShowPresets();
        }
    }
}
