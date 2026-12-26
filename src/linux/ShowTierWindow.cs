// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class ShowTierWindow
    {
        internal readonly Window Window = new Window("JAM ShowTier");
        private readonly Label status = Text("Ready");
        private readonly Spinner spinner = new Spinner();
        private readonly Button cancel, scan, apply, historyButton, explain, compare, actions;
        private readonly Button selectAll, clear, conflicts;
        private readonly LinuxAppearance appearance;
        private readonly Box results = Stack();
        private readonly Box sidebar = Stack(10);
        private readonly Label summary = Text("");
        private readonly Label details = Text("", true);
        private readonly ComboBoxText filter = Options("Filter results",
            "All shows", "Proposed moves", "Needs review", "Keep", "Moved", "Merge conflicts");
        private readonly SearchEntry search = new SearchEntry { PlaceholderText = "Search shows" };
        private readonly TreeView table = new TreeView();
        private readonly ListStore store = new ListStore(typeof(int), typeof(bool), typeof(bool), typeof(string),
            typeof(string), typeof(string), typeof(int), typeof(int), typeof(int), typeof(int), typeof(string), typeof(string),
            typeof(string));
        private readonly Lazy<MediaCache> cache = new Lazy<MediaCache>(() =>
            new MediaCache(Path.Combine(LocalData.Root, "episode-durations-v1.json")));
        private readonly MoveHistory history = new MoveHistory(Path.Combine(LocalData.Root, "MoveHistory"));
        private List<Row> rows = new List<Row>();
        private string[] roots;
        private CancellationTokenSource operation;

        internal ShowTierWindow()
        {
            Window.SetDefaultSize(1240, 780);
            Window.SetSizeRequest(680, 440);
            Window.DeleteEvent += (_, e) => {
                if (operation == null) return;
                e.RetVal = true;
                Cancel();
            };
            Window.Destroyed += delegate { Application.Quit(); };
            var body = Stack(10);
            body.BorderWidth = 12;
            Window.Add(body);
            ConfigureLicenseClick(body);

            var header = Line(8);
            var panel = new ToggleButton("_Library") { Active = true, UseUnderline = true,
                TooltipText = "Show or hide library settings" };
            var settingsPane = Scroll(sidebar);
            settingsPane.SetSizeRequest(250, -1);
            panel.Toggled += delegate { settingsPane.Visible = panel.Active; };
            scan = Command("_Scan library", async () => await Scan());
            scan.StyleContext.AddClass("suggested-action");
            historyButton = Command("Move _history", async () => await History());
            cancel = Command("_Cancel", Cancel);
            cancel.NoShowAll = true;
            header.PackStart(panel, false, false, 0);
            header.PackStart(scan, false, false, 0);
            header.PackStart(spinner, false, false, 0);
            status.Ellipsize = Pango.EllipsizeMode.End;
            status.Accessible.Name = "Operation status";
            header.PackStart(status, true, true, 4);
            header.PackStart(cancel, false, false, 0);
            header.PackStart(historyButton, false, false, 0);
            appearance = new LinuxAppearance(Window);
            header.PackEnd(appearance.Controls, false, false, 0);
            body.PackStart(header, false, false, 0);

            var split = new Paned(Orientation.Horizontal) { WideHandle = true, Position = 300 };
            split.Pack1(settingsPane, false, false);
            results.MarginStart = 8;
            split.Pack2(results, true, false);
            body.PackStart(split, true, true, 0);
            var tools = Line();
            tools.PackStart(Heading("Preview"), false, false, 0);
            tools.PackStart(filter, false, false, 4);
            search.WidthChars = 12;
            search.Accessible.Name = "Search shows";
            search.Changed += delegate { Refresh(); };
            search.StopSearch += delegate { search.Text = ""; };
            filter.Changed += delegate { Refresh(); };
            tools.PackStart(search, true, true, 0);
            conflicts = Command("Conflicts", () => {
                search.Text = "";
                filter.Active = Preview.ConflictFilter;
                if (store.IterNChildren() == 1) Compare();
            });
            conflicts.NoShowAll = true;
            tools.PackEnd(conflicts, false, false, 0);
            results.PackStart(tools, false, false, 0);
            summary.Ellipsize = Pango.EllipsizeMode.End;
            results.PackStart(summary, false, false, 0);

            ConfigureTable();
            results.PackStart(Scroll(table), true, true, 0);
            details.Selectable = true;
            var description = Scroll(details);
            details.Margin = 6;
            description.SetSizeRequest(-1, 64);
            results.PackStart(description, false, false, 0);
            var review = Line();
            explain = Command("_Explain decision", Explain);
            compare = Command("Compare _folders", Compare);
            actions = Command("Folder _actions", () => FolderActions(actions));
            foreach (var button in new[] { explain, compare, actions })
                review.PackStart(button, false, false, 0);
            results.PackStart(review, false, false, 0);
            var moves = Line();
            selectAll = Command("Check all moves", () => CheckMoves(true));
            clear = Command("Clear checks", () => CheckMoves(false));
            apply = Command("Apply _moves", async () => await Apply());
            apply.StyleContext.AddClass("suggested-action");
            moves.PackStart(selectAll, false, false, 0);
            moves.PackStart(clear, false, false, 0);
            moves.PackEnd(apply, false, false, 0);
            results.PackEnd(moves, false, false, 0);

            ConfigureSettings();
            Refresh();
        }

        private Row Selected
        {
            get
            {
                if (!table.Selection.GetSelected(out TreeIter iter)) return null;
                int index = (int)store.GetValue(iter, 0);
                return index < rows.Count ? rows[index] : null;
            }
        }

        private void ConfigureTable()
        {
            table.Accessible.Name = "Scan decisions and planned moves";
            table.Model = store;
            table.SearchColumn = 3;
            table.TooltipColumn = 12;
            table.EnableGridLines = TreeViewGridLines.Horizontal;
            var toggle = new CellRendererToggle();
            toggle.Toggled += (_, e) => {
                if (!store.GetIterFromString(out var iter, e.Path)) return;
                var row = rows[(int)store.GetValue(iter, 0)];
                if (!row.CanSelect || operation != null) return;
                row.SelectedForMove = !row.SelectedForMove;
                store.SetValue(iter, 1, row.SelectedForMove);
                UpdateButtons();
            };
            table.AppendColumn(new TreeViewColumn("Move", toggle, "active", 1, "visible", 2));
            string[] columns = { "Show folder", "From", "To", "Main", "Gigas", "High", "Low", "Decision", "Note" };
            for (int i = 0; i < columns.Length; i++)
            {
                int field = i + 3;
                var cell = new CellRendererText { Ypad = 7, Xpad = 5 };
                var col = new TreeViewColumn(columns[i], cell, "text", field)
                    { SortColumnId = field, Resizable = true, Expand = field == 3 || field == 11 };
                if (col.Expand)
                {
                    cell.Ellipsize = Pango.EllipsizeMode.End;
                    col.MinWidth = field == 3 ? 160 : 130;
                }
                col.SetCellDataFunc(cell, (TreeViewColumn column, CellRenderer renderer, ITreeModel model, TreeIter iter) => {
                    var row = rows[(int)model.GetValue(iter, 0)];
                    bool strong = field == 3 || (field == 10 && row.Status != "Keep") ||
                        (row.ChangesTier && (field == 4 || field == 5 || field == 11));
                    cell.Weight = (int)(strong ? Pango.Weight.Bold : Pango.Weight.Normal);
                    cell.Foreground = null;
                    if (field == 3 && (row.IsEmptyFolder || row.HasDuplicateFolder) &&
                        table.StyleContext.LookupColor(row.IsEmptyFolder ? "error_color" : "warning_color", out var color))
                        cell.ForegroundRgba = color;
                });
                table.AppendColumn(col);
            }
            table.Selection.Changed += delegate { SelectionChanged(); };
            table.RowActivated += delegate { if (Selected?.HasDuplicateMergeConflict == true) Compare(); else Explain(); };
            table.ButtonPressEvent += OnTablePress;
            table.PopupMenu += (_, e) => {
                if (Selected == null || operation != null) return;
                FolderActions(table);
                e.RetVal = true;
            };
        }

        [GLib.ConnectBefore]
        private void OnTablePress(object sender, ButtonPressEventArgs e)
        {
            if (e.Event.Button != 3 || e.Event.Window != table.BinWindow ||
                !table.GetPathAtPos((int)e.Event.X, (int)e.Event.Y, out var path)) return;
            table.Selection.SelectPath(path);
            FolderActions(table, e.Event);
            e.RetVal = true;
        }

        private void Refresh()
        {
            var selected = Selected;
            var visible = new HashSet<Row>(Preview.Filter(rows, search.Text.Trim(), filter.Active));
            store.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!visible.Contains(row)) continue;
                string name = row.Show + (row.IsEmptyFolder ? "  · Empty" : "") + (row.HasDuplicateFolder ? "  · Duplicate" : "");
                var iter = store.AppendValues(i, row.CanSelect && row.SelectedForMove, row.CanSelect, name,
                    row.Current, row.Destination, row.Episodes, row.Gigas, row.High, row.Low, row.Decision, row.Note ?? "",
                    GLib.Markup.EscapeText(row.Show + "\n" + row.Detail));
                if (row == selected) table.Selection.SelectIter(iter);
            }
            if (Selected == null && store.GetIterFirst(out var first)) table.Selection.SelectIter(first);
            int count = rows.Count(r => r.HasDuplicateMergeConflict);
            conflicts.Label = "Conflicts (" + count + ")";
            conflicts.Visible = count > 0;
            summary.Text = roots == null ? "Choose your folders and scan to preview the plan." :
                $"{visible.Count:N0} of {rows.Count:N0} shows  ·  {rows.Count(r => r.CanSelect):N0} proposed  ·  " +
                $"{rows.Count(r => r.Status == "Keep"):N0} kept  ·  {rows.Count(r => r.Status == "Review" || r.Status == "Failed"):N0} to review  ·  " +
                $"{rows.Count(r => r.Status == "Moved"):N0} moved";
            summary.TooltipText = summary.Text;
            SelectionChanged();
            UpdateButtons();
        }

        private void SelectionChanged()
        {
            var row = Selected;
            details.Text = row == null ? (roots == null ? "No folders will move until you confirm." :
                rows.Count == 0 ? "No show folders found." : "No shows match this filter.") : row.Show + "  ·  " + row.Detail;
            actions.Sensitive = explain.Sensitive = row != null;
            compare.Sensitive = row != null && rows.Count > 1;
            compare.Label = row?.HasDuplicateMergeConflict == true ? "Preview _merge" : "Compare _folders";
        }

        internal void UpdateButtons()
        {
            int count = rows.Count(r => r.CanSelect && r.SelectedForMove);
            apply.Label = count == 0 ? "Apply _moves" : $"Apply {count:N0} _move" + (count == 1 ? "" : "s");
            apply.Sensitive = clear.Sensitive = count > 0;
            selectAll.Sensitive = rows.Any(r => r.CanSelect && !r.SelectedForMove);
            scan.Sensitive = operation == null && validation.Text.Length == 0;
        }

        private void CheckMoves(bool check)
        {
            foreach (var row in rows.Where(r => r.CanSelect)) row.SelectedForMove = check;
            Refresh();
        }

        private void FolderActions(Widget anchor, Gdk.EventButton trigger = null)
        {
            var row = Selected;
            if (row == null || operation != null) return;
            var menu = new Menu();
            void Add(string label, System.Action action)
            {
                var item = new MenuItem(label);
                item.Activated += delegate {
                    if (operation != null || !rows.Contains(row)) return;
                    try { action(); }
                    catch (Exception ex) { Error(Window, label, ex); }
                };
                menu.Append(item);
            }
            Add("Open folder", () => {
                if (!Directory.Exists(row.FolderPath)) throw new DirectoryNotFoundException("The show folder is unavailable.");
                using var process = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { row.FolderPath } });
            });
            if (row.CanOverride)
            {
                foreach (var tier in Organizer.Tiers.Where(t => t != row.Current))
                    Add("Plan move to " + tier, () => {
                        Organizer.QueueReviewMove(row, Array.IndexOf(Organizer.Tiers, tier), roots, rows);
                        Refresh();
                        status.Text = "Manual move checked for " + tier + ".";
                    });
                if (row.IsManualMove) Add("Restore Review decision", () => { Organizer.ClearReviewOverride(row); Refresh(); });
            }
            menu.ShowAll();
            // Give GTK the original input event for the Wayland popup grab.
            // Keyboard and button actions use a widget anchor on either backend.
            if (trigger != null) menu.PopupAtPointer(trigger);
            else menu.PopupAtWidget(anchor, Gdk.Gravity.SouthWest, Gdk.Gravity.NorthWest, null);
        }
    }
}
