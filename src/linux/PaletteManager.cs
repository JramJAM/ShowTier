// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Threading.Tasks;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private sealed class Manager
        {
            private readonly PaletteLibrary library;
            internal readonly Dialog Dialog;
            internal readonly Box Rows = Stack(8);
            internal readonly Label Status = Caption();
            internal readonly Button Add, ExportAll;
            private readonly Box body = Stack(12);
            private readonly Box shade = NewShade();
            private bool busy;

            internal Manager(Window parent, PaletteLibrary library)
            {
                this.library = library;
                Dialog = ThemeDialog(parent, "Add/remove themes", body, shade);
                Dialog.SetDefaultSize(545, 520);
                body.PackStart(Caption("Your themes", "palette-title"), false, false, 0);
                var hint = Text("Imports go to User Themes.json. Removing a theme edits the file shown below its name.", true);
                body.PackStart(hint, false, false, 0);
                var commands = Line();
                Add = Command("_Add themes…", async () => {
                    string path = Pick("Add themes", FileChooserAction.Open);
                    if (path != null) await Import(path);
                });
                Add.StyleContext.AddClass("suggested-action");
                ExportAll = Command("Export _collection…", () => Export(null));
                commands.PackStart(Add, false, false, 0);
                commands.PackStart(ExportAll, false, false, 0);
                body.PackStart(commands, false, false, 0);
                Rows.Valign = Align.Start;
                Rows.MarginEnd = 8;
                var scroll = new ScrolledWindow { HscrollbarPolicy = PolicyType.Never, MinContentHeight = 70 };
                scroll.Accessible.Name = "Color themes";
                scroll.Add(Rows);
                body.PackStart(scroll, true, true, 0);
                Status.Accessible.Role = Atk.Role.Statusbar;
                Status.SingleLineMode = false;
                Status.Wrap = true;
                Status.Lines = 3;
                body.PackStart(Status, false, false, 0);
                var close = Command("_Close", () => Dialog.Respond(ResponseType.Close));
                close.Halign = Align.End;
                close.WidthRequest = 88;
                body.PackStart(close, false, false, 0);
                Populate();
                if (library.Warning != null) Feedback(Status, library.Warning);
            }

            internal void Show(Box parentShade)
            {
                parentShade.Show();
                try
                {
                    Dialog.ShowAll();
                    Add.GrabFocus();
                    do { Dialog.Run(); } while (busy);
                }
                finally
                {
                    parentShade.Hide();
                    CloseDialog(Dialog);
                }
            }

            private void Populate()
            {
                foreach (var child in Rows.Children) child.Destroy();
                if (library.Themes.Length == 0) Rows.Add(Text("No themes added yet."));
                foreach (var theme in library.Themes)
                {
                    var row = Line(8);
                    row.StyleContext.AddClass("palette-item");
                    var title = Stack(3);
                    title.MarginStart = 11;
                    title.MarginTop = title.MarginBottom = 8;
                    title.PackStart(Caption(theme.Name, "palette-name"), false, false, 0);
                    title.PackStart(Caption($"{theme.Mode} · {library.OwnerName(theme)} · {theme.Id}"), false, false, 0);
                    string description = $"{theme.Name}, {theme.Mode} ({theme.Id})";
                    title.TooltipText = description;
                    row.PackStart(title, true, true, 0);
                    var menu = new Menu();
                    void Option(string text, System.Action action)
                    {
                        var item = new MenuItem(text);
                        item.Activated += delegate { action(); };
                        menu.Append(item);
                    }
                    Option("Export theme…", () => Export(theme));
                    if (library.Partner(theme) != null)
                    {
                        Option("Export light and dark together…", () => Export(theme, pair: true));
                        Option("Export light and dark separately…", () => Export(theme, separate: true));
                    }
                    menu.ShowAll();
                    var export = new MenuButton { Label = "Export ▾", Popup = menu, Valign = Align.Center };
                    export.Accessible.Name = "Export " + description;
                    row.PackStart(export, false, false, 0);
                    var remove = Command("Remove…", () => Remove(theme));
                    remove.Accessible.Name = "Remove " + description;
                    remove.MarginEnd = 11;
                    remove.Valign = Align.Center;
                    row.PackStart(remove, false, false, 0);
                    Rows.PackStart(row, false, false, 0);
                }
                Rows.ShowAll();
            }

            private bool Accept(Dialog child)
            {
                shade.Show();
                try { return child.Run() == (int)ResponseType.Accept; }
                finally { shade.Hide(); }
            }

            private string Pick(string title, FileChooserAction action, string name = null)
            {
                var chooser = new FileChooserDialog(title, Dialog, action, "_Cancel", ResponseType.Cancel,
                    action == FileChooserAction.Open ? "_Add" : "_Export", ResponseType.Accept);
                try
                {
                    if (name != null) chooser.CurrentName = name;
                    if (action != FileChooserAction.SelectFolder)
                    {
                        var filter = new FileFilter { Name = "JSON themes" };
                        filter.AddPattern("*.[jJ][sS][oO][nN]");
                        chooser.AddFilter(filter);
                    }
                    return Accept(chooser) ? chooser.Filename : null;
                }
                finally { CloseDialog(chooser); }
            }

            internal async Task Import(string path)
            {
                if (busy) return;
                busy = true;
                body.Sensitive = false;
                Feedback(Status, "Adding themes…");
                try
                {
                    var before = library.Themes;
                    Feedback(Status, await library.ImportAsync(path));
                    if (before != library.Themes) Populate();
                }
                catch (Exception ex) { Feedback(Status, ex.Message); }
                finally
                {
                    busy = false;
                    body.Sensitive = true;
                    Add.GrabFocus();
                }
            }

            private void Remove(ColorTheme theme)
            {
                var confirm = new MessageDialog(Dialog, DialogFlags.Modal, MessageType.Question,
                    ButtonsType.None, false, "{0}", $"Remove {theme.Name} ({theme.Mode})?") {
                    Title = "Remove theme",
                    SecondaryText = theme.Id + "\nThis edits " + library.OwnerName(theme) + "." +
                        (theme == library.Selected ? " ShowTier will use System Default." : "")
                };
                confirm.AddButton("_Cancel", ResponseType.Cancel);
                confirm.AddButton("_Remove", ResponseType.Accept);
                confirm.DefaultResponse = ResponseType.Cancel;
                try { if (!Accept(confirm)) return; }
                finally { CloseDialog(confirm); }
                var before = library.Themes;
                Feedback(Status, library.Remove(theme.Id));
                if (before != library.Themes) Populate();
                Add.GrabFocus();
            }

            private void Export(ColorTheme item, bool pair = false, bool separate = false)
            {
                try
                {
                    string path = separate ? Pick("Export light and dark separately", FileChooserAction.SelectFolder)
                        : Pick("Export a copy", FileChooserAction.Save, library.FileName(item, pair));
                    if (path == null) return;
                    if (separate) library.ExportSeparate(path, item);
                    else library.Export(path, item, pair);
                    Feedback(Status, separate ? "Exported light and dark separately." :
                        item == null ? "Exported collection." : pair ? "Exported light and dark together." : "Exported theme.");
                }
                catch (Exception ex) { Feedback(Status, "Could not export. " + ex.Message); }
            }
        }

        private void ManageThemes(Window parent, Box shade) => new Manager(parent, library).Show(shade);
    }
}
