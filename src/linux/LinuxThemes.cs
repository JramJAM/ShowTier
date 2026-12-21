// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Gtk;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private static void Warn(Window parent, string message)
        {
            var alert = new MessageDialog(parent, DialogFlags.Modal, MessageType.Warning,
                ButtonsType.Close, false, "{0}", message);
            alert.Run();
            alert.Destroy();
        }

        private static string[] PickFiles(Window parent)
        {
            var picker = new FileChooserDialog("Add themes or collections", parent,
                FileChooserAction.Open, "_Cancel", ResponseType.Cancel, "_Add", ResponseType.Accept);
            picker.SelectMultiple = true;
            var filter = new FileFilter { Name = "JSON themes" };
            filter.AddPattern("*.[jJ][sS][oO][nN]");
            picker.AddFilter(filter);
            var files = picker.Run() == (int)ResponseType.Accept ? picker.Filenames : Array.Empty<string>();
            picker.Destroy();
            return files;
        }

        private static Widget Preview(ColorTheme theme)
        {
            var box = new Box(Orientation.Vertical, 4) { Margin = 8 };
            var title = new Label(theme.Name + " · " + theme.Mode) {
                Xalign = 0, Ellipsize = Pango.EllipsizeMode.End, MaxWidthChars = 50
            };
            box.PackStart(title, false, false, 0);
            if (theme.Swatches != null)
            {
                // Only validated #RRGGBB strings can reach Pango markup.
                var sample = new Label { Xalign = 0 };
                sample.Markup = string.Concat(theme.Swatches.Select(x => $"<span background='{x}'>       </span>")) +
                    $"  <span background='{theme["Selection"]}' foreground='{theme["SelectionText"]}'> Apply </span>";
                box.PackStart(sample, false, false, 0);
            }
            if (!string.IsNullOrWhiteSpace(theme.Description))
                box.PackStart(new Label(theme.Description) {
                    Xalign = 0, Ellipsize = Pango.EllipsizeMode.End, MaxWidthChars = 50, TooltipText = theme.Description
                }, false, false, 0);
            return box;
        }

        private static int AddUnique(List<ColorTheme> draft, ColorTheme[] incoming)
        {
            var ids = new HashSet<string>(draft.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
            int before = draft.Count;
            draft.AddRange(incoming.Where(t => ids.Add(t.Id)));
            return draft.Count - before;
        }

        private void Save(List<ColorTheme> draft, ColorTheme selected)
        {
            if (error != null) throw new IOException(error);
            if (!themes.SequenceEqual(draft))
            {
                ColorTheme.Save(collection, draft.Skip(1).ToArray());
                themes.Clear();
                themes.AddRange(draft);
                if (choice.StartsWith("custom:", StringComparison.Ordinal) && Selected == null)
                {
                    choice = ColorTheme.SystemDefault.Id;
                    Apply(desktop.ThemeName);
                }
            }
            if (selected != null) Select(Key(selected));
        }

#if DESKTOP_TESTS
        private Action<Dialog, ListBox, Button> inspectGallery;

        internal void Test()
        {
            if (File.Exists(collection) || File.Exists(path))
                throw new InvalidOperationException("Appearance tests require an empty profile.");
            const string roleNames = "appBackground surface alternateSurface elevatedSurface primaryText secondaryText " +
                "disabledText navigationBackground navigationText inputBackground inputBorder inputText decorativeBorder " +
                "controlBorder focusIndicator selectedBorder primaryAction onPrimaryAction primaryHover onPrimaryHover " +
                "primaryPressed onPrimaryPressed secondaryAction onSecondaryAction selectedBackground selectedForeground " +
                "successBackground successForeground warningBackground warningForeground informationBackground " +
                "informationForeground errorBackground errorForeground";
            var roles = roleNames.Split(' ').ToDictionary(name => name, name => name.EndsWith("Text") ? "s2" : "s1");
            var json = System.Text.Json.JsonSerializer.Serialize(new {
                schemaVersion = 2, id = "synthetic", name = "Test <theme>", appearance = "dark",
                swatches = new { s1 = "#212121", s2 = "#FFFFFF", s3 = "#EEEEEE", s4 = "#AAAAAA", s5 = "#FF8800" },
                roles
            });
            var incoming = ColorTheme.Parse(json);
            var draft = new List<ColorTheme>(themes);
            if (AddUnique(draft, incoming) != 1 || AddUnique(draft, incoming) != 0)
                throw new InvalidOperationException("Theme ID handling failed.");
            try
            {
                ColorTheme.Parse(json.Replace("#212121", "invalid"));
                throw new InvalidOperationException("Invalid color was accepted.");
            }
            catch (InvalidDataException) { }
            Save(draft, draft[1]);
            Apply("Adwaita");
            if (provider == null || LocalData.Read<string>(path) != "custom:synthetic" ||
                ColorTheme.Read(collection).Single()["Text"] != "#FFFFFF")
                throw new InvalidOperationException("Theme import or save failed.");
            bool galleryReady = false;
            inspectGallery = (dialog, list, remove) =>
            {
                galleryReady = list.SelectedRow?.Index == 1 && remove.Sensitive && list.GetRowAtIndex(1).CanFocus;
                remove.Click();
                galleryReady &= list.SelectedRow?.Index == 0 && !remove.Sensitive;
                dialog.Respond(ResponseType.Cancel);
            };
            ShowGallery();
            inspectGallery = null;
            if (!galleryReady || ColorTheme.Read(collection).Length != 1)
                throw new InvalidOperationException("Gallery selection or cancellation failed.");
            Apply("HighContrast");
            if (provider != null || toggle.Sensitive) throw new InvalidOperationException("High contrast failed.");
            Apply("Adwaita");
            if (provider == null || !toggle.Sensitive) throw new InvalidOperationException("Theme restore failed.");
            Select("system:light");
            if (IsDark()) throw new InvalidOperationException("Light mode failed.");
            Select("system:dark");
            if (!IsDark()) throw new InvalidOperationException("Dark mode failed.");
            Select(Key(draft[1]));
            draft.RemoveAt(1);
            Save(draft, draft[0]);
            if (provider != null || ColorTheme.Read(collection).Length != 0 || LocalData.Read<string>(path) != draft[0].Id)
                throw new InvalidOperationException("System Default restore failed.");
        }
#endif

        private void ShowGallery()
        {
            if (error != null) { Warn(owner, error); return; }
            var dialog = new Dialog("Color themes", owner, DialogFlags.Modal,
                "_Cancel", ResponseType.Cancel, "_Apply", ResponseType.Apply);
            dialog.SetDefaultSize(540, 450);
            var draft = new List<ColorTheme>(themes);
            var list = new ListBox { SelectionMode = SelectionMode.Single };
            var scroll = new ScrolledWindow();
            scroll.Add(list);
            var body = dialog.ContentArea;
            body.Margin = 12;
            body.Spacing = 8;
            body.PackStart(scroll, true, true, 0);
            var actions = new Box(Orientation.Horizontal, 6);
            var add = new Button("_Import…") { UseUnderline = true };
            var remove = new Button("_Remove") { UseUnderline = true };
            var notice = new Label(Selected == null ? "Manual light or dark mode is active." :
                "Choose a theme and select Apply to save changes.") { Xalign = 0, Wrap = true };
            actions.PackStart(add, false, false, 0);
            actions.PackStart(remove, false, false, 0);
            body.PackStart(actions, false, false, 0);
            body.PackStart(notice, false, false, 0);

            void Refresh(int index)
            {
                foreach (var row in list.Children) row.Destroy();
                foreach (var theme in draft) list.Add(Preview(theme));
                list.ShowAll();
                if (index >= 0) list.SelectRow(list.GetRowAtIndex(index));
                remove.Sensitive = index > 0;
            }

            list.RowSelected += delegate { remove.Sensitive = list.SelectedRow?.Index > 0; };
            dialog.DefaultResponse = ResponseType.Apply;
            remove.Clicked += delegate
            {
                int index = list.SelectedRow?.Index ?? -1;
                if (index <= 0) return;
                draft.RemoveAt(index);
                Refresh(Selected == null ? -1 : Math.Max(0, draft.IndexOf(Selected)));
                notice.Text = "Removed from this list. Apply to save, or Cancel to discard.";
            };
            bool reading = false;
            add.Clicked += async delegate
            {
                var files = PickFiles(dialog);
                if (files.Length == 0) return;
                reading = true;
                body.Sensitive = false;
                dialog.SetResponseSensitive(ResponseType.Apply, false);
                notice.Text = "Reading themes…";
                try
                {
                    var incoming = await Task.Run(() => files.SelectMany(ColorTheme.Read).ToArray());
                    if (!reading) return;
                    int added = AddUnique(draft, incoming);
                    if (added > 0) Refresh(draft.Count - added);
                    notice.Text = $"Added {added}. Skipped {incoming.Length - added} duplicate IDs.";
                }
                catch (Exception ex)
                {
                    if (reading) notice.Text = "No themes added. " + ex.Message;
                }
                finally
                {
                    if (reading)
                    {
                        body.Sensitive = true;
                        reading = false;
                        dialog.SetResponseSensitive(ResponseType.Apply, true);
                    }
                }
            };
            Refresh(draft.IndexOf(Selected));
            dialog.ShowAll();
#if DESKTOP_TESTS
            if (inspectGallery != null)
                GLib.Idle.Add(delegate { inspectGallery(dialog, list, remove); return false; });
#endif
            while (dialog.Run() == (int)ResponseType.Apply)
            {
                try
                {
                    Save(draft, list.SelectedRow == null ? null : draft[list.SelectedRow.Index]);
                    break;
                }
                catch (Exception ex) { Warn(dialog, "Could not save all changes. " + ex.Message); }
            }
            reading = false;
            dialog.Destroy();
        }
    }
}
