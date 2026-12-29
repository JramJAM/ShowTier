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
            Widgets.CloseDialog(alert);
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
            Widgets.CloseDialog(picker);
            return files;
        }

        private Widget Preview(ColorTheme theme, bool artwork)
        {
            var box = new Box(Orientation.Vertical, 4) { Margin = 8 };
            var title = new Label(theme.Name + " · " + theme.Mode) {
                Xalign = 0, Ellipsize = Pango.EllipsizeMode.End, MaxWidthChars = artwork ? 26 : 50
            };
            box.TooltipText = string.IsNullOrEmpty(theme.Description) ? theme.Name : theme.Description;
            if (artwork && theme != ColorTheme.SystemDefault && !contrast)
            {
                // Only the validated six-digit swatches are interpolated into markup.
                void Sample(string background, string foreground, string text)
                {
                    var row = new Label { Xalign = 0 };
                    row.Markup = $"<span background='{theme[background]}' foreground='{theme[foreground]}' " +
                        $"font_family='monospace' size='small'> {text} </span>";
                    box.PackStart(row, false, false, 0);
                }
                Sample("HeaderSurface", "HeaderText", "JAM ShowTier               ");
                Sample("OptionSelection", "OptionText", "Alder Creek    High  → Move");
                Sample("Surface", "Text", "Atlas Station  Gigas = Keep");
            }
            box.PackStart(title, false, false, 0);
            if (theme.Swatches != null && !contrast)
            {
                // Only validated #RRGGBB strings can reach Pango markup.
                var sample = new Label { Xalign = 0 };
                sample.Markup = string.Concat(theme.Swatches.Select(x => $"<span background='{x}'>     </span>"));
                box.PackStart(sample, false, false, 0);
            }
            if ((!artwork || theme == ColorTheme.SystemDefault) && !string.IsNullOrWhiteSpace(theme.Description))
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
        private Action<Dialog, Button, List<ToggleButton>> inspectPalette;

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
                galleryReady &= list.SelectedRow?.Index == 1 && remove.Sensitive && list.GetRowAtIndex(1).CanFocus;
                remove.Click();
                galleryReady &= list.SelectedRow?.Index == 0 && !remove.Sensitive;
                dialog.Respond(ResponseType.Cancel);
            };
            inspectPalette = (dialog, manager, cards) =>
            {
                galleryReady = cards.Count == 2 && cards[1].Active && !cards[0].Active;
                manager.Click();
                galleryReady &= cards.Count == 2 && cards[1].Active;
                dialog.Respond(ResponseType.Close);
            };
            ShowGallery();
            inspectPalette = null;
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
            var dialog = new Dialog("Color themes", owner, DialogFlags.Modal, "_Done", ResponseType.Close);
            dialog.SetDefaultSize(656, themes.Count == 1 ? 255 : 470);
            var body = dialog.ContentArea;
            body.Margin = 12;
            body.Spacing = 10;
            var table = new Grid { ColumnSpacing = 10, RowSpacing = 10, ColumnHomogeneous = true };
            var viewport = new ScrolledWindow();
            viewport.Add(table);
            body.PackStart(viewport, true, true, 0);
            var notice = new Label { Xalign = 0, Wrap = true };
            body.PackStart(notice, false, false, 0);
            var manage = new Button("_Add/remove themes") { UseUnderline = true, Halign = Align.Start };
            body.PackStart(manage, false, false, 0);
            var buttons = new List<ToggleButton>();
            bool updating = false;
            void UpdateSelection()
            {
                updating = true;
                for (int i = 0; i < buttons.Count; i++) buttons[i].Active = themes[i] == Selected;
                notice.Text = contrast ? "Desktop high contrast takes priority." : Selected == null ?
                    "Manual light or dark mode is active." : Selected.Name + " selected.";
                updating = false;
            }
            void Refresh()
            {
                updating = true;
                foreach (var widget in table.Children) widget.Destroy();
                buttons.Clear();
                table.Attach(new Label($"Imported themes   {themes.Count - 1}") { Xalign = 0 }, 0, 1, 1, 1);
                table.Attach(new Label("Select a theme to apply it") { Xalign = 1 }, 1, 1, 1, 1);
                for (int i = 0; i < themes.Count; i++)
                {
                    var theme = themes[i];
                    var card = new ToggleButton { Hexpand = true };
                    card.Accessible.Name = theme.Name + " · " + theme.Mode;
                    card.Add(Preview(theme, true));
                    card.Clicked += delegate {
                        if (updating) return;
                        try { Select(Key(theme)); }
                        catch (Exception ex) { Warn(dialog, ex.Message); }
                        UpdateSelection();
                    };
                    buttons.Add(card);
                    if (i == 0) table.Attach(card, 0, 0, 2, 1);
                    else table.Attach(card, (i - 1) % 2, 2 + (i - 1) / 2, 1, 1);
                }
                table.ShowAll();
                UpdateSelection();
            }
            manage.Clicked += delegate {
                if (ManageThemes(dialog))
                {
                    Refresh();
                    if (themes.Count > 1 && dialog.AllocatedHeight < 450) dialog.Resize(dialog.AllocatedWidth, 470);
                }
                manage.GrabFocus();
            };
            [GLib.ConnectBefore]
            void Navigate(object sender, KeyPressEventArgs e)
            {
                int index = buttons.FindIndex(button => button.HasFocus);
                if (index < 0) return;
                int next = e.Event.Key switch {
                    Gdk.Key.Home => 0, Gdk.Key.End => buttons.Count - 1,
                    Gdk.Key.Left => index - 1, Gdk.Key.Right => index + 1,
                    Gdk.Key.Up => Math.Max(0, index - 2),
                    Gdk.Key.Down => index == 0 ? 1 : index + 2,
                    _ => -1
                };
                if (next < 0 || next >= buttons.Count) return;
                buttons[next].GrabFocus();
                buttons[next].Click();
                e.RetVal = true;
            }
            dialog.KeyPressEvent += Navigate;
            Refresh();
            dialog.ShowAll();
            buttons[Math.Max(0, themes.IndexOf(Selected))].GrabFocus();
#if DESKTOP_TESTS
            if (inspectPalette != null)
                GLib.Timeout.Add(100, delegate { inspectPalette(dialog, manage, buttons); return false; });
#endif
            dialog.Run();
            Widgets.CloseDialog(dialog);
        }

        private bool ManageThemes(Window parent)
        {
            var dialog = new Dialog("Add/remove themes", parent, DialogFlags.Modal,
                "_Cancel", ResponseType.Cancel, "_Save changes", ResponseType.Apply);
            dialog.SetDefaultSize(520, 410);
            var draft = new List<ColorTheme>(themes);
            var list = new ListBox { SelectionMode = SelectionMode.Single };
            var scroll = new ScrolledWindow();
            scroll.Add(list);
            var body = dialog.ContentArea;
            body.Margin = 12;
            body.Spacing = 8;
            body.PackStart(scroll, true, true, 0);
            var actions = new Box(Orientation.Horizontal, 6);
            var add = new Button("_Add from JSON…") { UseUnderline = true };
            var remove = new Button("_Remove selected") { UseUnderline = true };
            var notice = new Label("Add a theme or collection. Removing a theme leaves its original file unchanged.") { Xalign = 0, Wrap = true };
            actions.PackStart(add, false, false, 0);
            actions.PackStart(remove, false, false, 0);
            body.PackStart(actions, false, false, 0);
            body.PackStart(notice, false, false, 0);

            void Refresh(int index)
            {
                foreach (var row in list.Children) row.Destroy();
                foreach (var theme in draft) list.Add(Preview(theme, false));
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
                notice.Text = Selected != null && !draft.Contains(Selected) ? "Saving will switch to System Default." :
                    "Removed from this list. Save changes to update the gallery.";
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
                GLib.Timeout.Add(100, delegate { inspectGallery(dialog, list, remove); return false; });
#endif
            bool saved = false;
            while (dialog.Run() == (int)ResponseType.Apply)
            {
                try
                {
                    var current = Selected;
                    Save(draft, current != null && !draft.Contains(current) ? ColorTheme.SystemDefault : null);
                    saved = true;
                    break;
                }
                catch (Exception ex) { Warn(dialog, "Could not save all changes. " + ex.Message); }
            }
            reading = false;
            Widgets.CloseDialog(dialog);
            return saved;
        }
    }
}
