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
        private readonly Label status = Text("Ready"), rules = Text(""), modeInfo = Text("");
        private readonly Label checkedCount = Heading(""), shown = Text(""), empty = Text("", true);
        private readonly Spinner spinner = new Spinner();
        private readonly Button cancel, scan, apply, selectAll, clear, hidden, showDock;
        private readonly ToggleButton panel = new ToggleButton("_Library settings") { UseUnderline = true };
        private readonly CheckButton allMoves = new CheckButton();
        private readonly ScrolledWindow settingsPane;
        private readonly LinuxAppearance appearance;
        private readonly Box results = Stack(0), sidebar = Stack(9), dock = Stack(0);
        private readonly Paned leftSplit = new Paned(Orientation.Horizontal) { WideHandle = true, Position = 255 };
        private readonly Paned rightSplit = new Paned(Orientation.Horizontal) { WideHandle = true };
        private readonly string[] filterNames = { "All folders", "Moves", "Review", "Kept", "Moved", "Conflicts" };
        private readonly ToggleButton[] filters = new ToggleButton[6];
        private readonly SearchEntry search = new SearchEntry { PlaceholderText = "Filter shows…    /" };
        private readonly TreeView table = new TreeView();
        private readonly ListStore store = new ListStore(typeof(int), typeof(bool), typeof(bool), typeof(string),
            typeof(string), typeof(string), typeof(int), typeof(int), typeof(int), typeof(int), typeof(string), typeof(string), typeof(string));
        private TreeViewColumn noteColumn;
        private Gdk.RGBA? scanStripe;
        private TreeIter lastPainted;
        private bool striped;
        private int activeFilter;
        private bool refreshing, settingChecks, compact;
        private HashSet<Row> visibleRows = new HashSet<Row>();
        private readonly Lazy<MediaCache> cache = new Lazy<MediaCache>(() =>
            new MediaCache(Path.Combine(LocalData.Root, "episode-durations-v1.json")));
        private readonly MoveHistory history = new MoveHistory(Path.Combine(LocalData.Root, "MoveHistory"));
        private List<Row> rows = new List<Row>();
        private string[] roots;
        private CancellationTokenSource operation;

        internal ShowTierWindow()
        {
            Window.SetDefaultSize(1280, 800);
            Window.SetSizeRequest(680, 440);
            Window.Name = "showtier";
            Window.DeleteEvent += async (_, e) => {
                if (operation == null && pendingReads.All(task => task.IsCompleted)) return;
                e.RetVal = true;
                if (operation != null) { Cancel(); return; }
                if (!Window.Sensitive) return;
                Window.Sensitive = false;
                await FinishReads();
                Window.Destroy();
            };
            Window.Destroyed += delegate { CancelComparison(); Application.Quit(); };
            Window.KeyPressEvent += OnShortcut;
            var body = Stack(0);
            appearance = new LinuxAppearance(Window);
            Window.Add(LinuxAppearance.WithShade(body, appearance.Shade));
            ConfigureLicenseClick(body);

            var header = Bar();
            header.PackStart(Logo(), false, false, 0);
            var title = Heading("JAM ShowTier");
            title.StyleContext.AddClass("title");
            header.PackStart(title, false, false, 0);
            header.PackStart(new Separator(Orientation.Vertical), false, false, 6);
            LimitCombo(presets, 14);
            header.PackStart(presets, false, false, 0);
            panel.TooltipText = "Show or hide library settings (Alt+L)";
            panel.Relief = ReliefStyle.None;
            panel.Image = Image.NewFromIconName("sidebar-show-symbolic", IconSize.Menu);
            panel.Image.MarginEnd = 4;
            panel.AlwaysShowImage = true;
            header.PackStart(panel, false, false, 0);
            scan = Command("_Scan library   F5", async () => await Scan());
            scan.Image = Image.NewFromIconName("view-refresh-symbolic", IconSize.Menu);
            scan.Image.MarginEnd = 4;
            scan.AlwaysShowImage = true;
            header.PackStart(scan, false, false, 4);
            rules.Ellipsize = Pango.EllipsizeMode.End;
            rules.Xalign = 1;
            rules.StyleContext.AddClass("caption");
            var space = Line(0);
            header.PackStart(rules, true, true, 4);
            header.PackStart(space, true, true, 0);
            header.PackStart(new Separator(Orientation.Vertical), false, false, 6);
            header.PackStart(appearance.Controls, false, false, 0);
            header.PackStart(Icon("input-keyboard-symbolic", "Keyboard shortcuts and help (F1)", Help), false, false, 0);
            body.PackStart(header, false, false, 0);
            body.PackStart(new Separator(Orientation.Horizontal), false, false, 0);

            sidebar.StyleContext.AddClass("sidebar");
            settingsPane = Scroll(sidebar);
            settingsPane.SetSizeRequest(230, -1);
            leftSplit.Pack1(settingsPane, false, false);
            leftSplit.Pack2(rightSplit, true, true);
            rightSplit.Pack1(results, true, true);
            rightSplit.Pack2(dock, false, false);
            dock.SetSizeRequest(305, -1);
            bool positioned = false;
            OnResize(rightSplit, width => {
                if (positioned || !dock.Visible || width < 500) return;
                positioned = true;
                rightSplit.Position = width - (Window.AllocatedWidth < 1200 ? 315 : 350);
            });
            body.PackStart(leftSplit, true, true, 0);
            var tools = Bar();
            var heading = Heading("Move preview");
            heading.StyleContext.AddClass("title");
            tools.PackStart(heading, true, true, 0);
            selectAll = Command("Select all moves", () => CheckMoves(true));
            clear = Command("Clear checks", () => CheckMoves(false));
            foreach (var item in new[] { selectAll, clear })
            {
                item.Relief = ReliefStyle.None;
                item.TooltipText = item.Label + ", including moves hidden by filters";
                tools.PackStart(item, false, false, 0);
            }
            search.WidthChars = 14;
            search.MaxWidthChars = 22;
            search.Accessible.Name = "Filter shows";
            search.Changed += delegate { Refresh(); };
            search.StopSearch += delegate { search.Text = ""; };
            tools.PackStart(search, false, false, 4);
            showDock = Icon("sidebar-show-right-symbolic", "Show review tools (1, 2, 3)", () => OpenDock(0));
            tools.PackStart(showDock, false, false, 0);
            results.PackStart(tools, false, false, 0);

            var tabs = Line(4);
            tabs.MarginStart = 8;
            for (int i = 0; i < filters.Length; i++)
            {
                int index = i;
                var button = filters[i] = Tab(filterNames[i], () => {
                    if (refreshing) return;
                    SetFilter(activeFilter == index ? 0 : index);
                });
                tabs.PackStart(button, false, false, 0);
            }
            var tabScroll = new ScrolledWindow { HscrollbarPolicy = PolicyType.Automatic, VscrollbarPolicy = PolicyType.Never };
            tabScroll.Add(tabs);
            results.PackStart(tabScroll, false, false, 0);
            ConfigureTable();
            results.PackStart(Scroll(table), true, true, 0);
            empty.Margin = 14;
            empty.Xalign = .5f;
            empty.Justify = Justification.Center;
            results.PackStart(empty, true, true, 0);
            ConfigureDock();

            var footer = Bar();
            status.Ellipsize = Pango.EllipsizeMode.End;
            status.Accessible.Name = "Operation status";
            cancel = Command("_Cancel", Cancel);
            cancel.NoShowAll = true;
            footer.PackStart(spinner, false, false, 0);
            footer.PackStart(status, true, true, 0);
            footer.PackStart(cancel, false, false, 0);
            footer.PackStart(modeInfo, false, false, 8);
            footer.PackStart(shown, false, false, 4);
            hidden = Command("", () => { search.Text = ""; SetFilter(0); });
            hidden.Relief = ReliefStyle.None;
            hidden.TooltipText = "Show all folders, including hidden checked moves";
            footer.PackStart(hidden, false, false, 0);
            footer.PackStart(checkedCount, false, false, 6);
            apply = Command("Apply _moves", async () => await Apply());
            apply.StyleContext.AddClass("suggested-action");
            apply.TooltipText = "Review checked moves (Ctrl+Enter)";
            footer.PackEnd(apply, false, false, 0);
            body.PackEnd(footer, false, false, 0);
            body.PackEnd(new Separator(Orientation.Horizontal), false, false, 0);

            ConfigureSettings();
            panel.Active = paths.Take(3).Any(entry => string.IsNullOrWhiteSpace(entry.Text));
            panel.Toggled += delegate {
                settingsPane.Visible = panel.Active;
                if (compact) SetDockVisible(!panel.Active);
            };
            body.ShowAll();
            settingsPane.Visible = panel.Active;
            SetDockVisible(true);
            OnResize(Window, width => {
                compact = width < 1200;
                if (compact && panel.Active && dock.Visible) SetDockVisible(false);
                title.Visible = width >= 850;
                modeInfo.Visible = width >= 940;
                rules.Visible = width >= 1080;
                space.Visible = !rules.Visible;
            });
            OnResize(results, width => {
                selectAll.Visible = clear.Visible = width >= 585;
                heading.Visible = width >= 390;
                bool narrow = width < 760;
                table.Columns[2].Title = narrow ? "From" : "Current";
                table.Columns[3].Title = narrow ? "To" : "Destination";
                table.Columns[4].Title = narrow ? "Eps." : "Episodes";
                int chars = width >= 860 ? 19 : 14;
                if (search.WidthChars != chars) search.WidthChars = chars;
            });
            Refresh();
        }

        private static void OnResize(Widget widget, Action<int> arrange)
        {
            // GTK ignores some size requests made during size allocation. Let it finish
            // before changing child visibility or a splitter position.
            int last = 0;
            bool queued = false;
            widget.SizeAllocated += (_, e) => {
                if (e.Allocation.Width == last || queued) return;
                queued = true;
                GLib.Timeout.Add(1, delegate {
                    queued = false;
                    if (widget.IsRealized) arrange(last = widget.AllocatedWidth);
                    return false;
                });
            };
        }

        private static Box Bar() => new Box(Orientation.Horizontal, 5) {
            MarginStart = 12, MarginEnd = 12, MarginTop = 6, MarginBottom = 6
        };

        private static Button Icon(string name, string description, System.Action action)
        {
            var button = new Button(Image.NewFromIconName(name, IconSize.Menu)) { Relief = ReliefStyle.None, TooltipText = description };
            button.Accessible.Name = description;
            button.Clicked += delegate { action(); };
            return button;
        }

        private static ToggleButton Tab(string label, System.Action action)
        {
            var tab = new ToggleButton(label) { Relief = ReliefStyle.None };
            tab.StyleContext.AddClass("tab");
            tab.Clicked += delegate { action(); };
            return tab;
        }

        private static void LimitCombo(ComboBoxText picker, int width)
        {
            foreach (var cell in picker.Cells.OfType<CellRendererText>())
            {
                cell.Ellipsize = Pango.EllipsizeMode.End;
                cell.MaxWidthChars = width;
            }
        }

        private DrawingArea Logo()
        {
            var mark = new DrawingArea { WidthRequest = 24, HeightRequest = 24 };
            mark.Drawn += (_, e) => {
                var cr = e.Cr;
                Gdk.CairoHelper.SetSourceRgba(cr, appearance.Ink(1));
                cr.LineWidth = 3;
                for (int i = 0; i < 3; i++)
                {
                    double y = mark.AllocatedHeight / 2 - 7 + i * 6;
                    cr.MoveTo(2, y);
                    cr.LineTo(12, y + 5);
                    cr.LineTo(22, y);
                    if (i == 0) { cr.LineTo(12, y - 5); cr.Fill(); }
                    else cr.Stroke();
                }
            };
            return mark;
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

        [GLib.ConnectBefore]
        private void BeginTableDraw(object sender, DrawnArgs e)
        {
            scanStripe = appearance.ScanStripe(table.StyleContext);
            lastPainted = TreeIter.Zero;
            if (!scanStripe.HasValue)
                foreach (var column in table.Columns)
                    foreach (var cell in column.Cells) cell.CellBackground = null;
        }

        private void PaintCell(TreeViewColumn column, CellRenderer renderer, ITreeModel model, TreeIter iter)
        {
            if (!scanStripe.HasValue) return;
            // The path is the displayed position after filtering and sorting. Look it up once per row.
            if (!lastPainted.Equals(iter))
            {
                lastPainted = iter;
                using var path = model.GetPath(iter);
                striped = path.Indices[0] % 2 == 1 && !table.Selection.IterIsSelected(iter);
            }
            if (striped) renderer.CellBackgroundRgba = scanStripe.Value;
            else renderer.CellBackground = null;
        }

        private void ConfigureTable()
        {
            table.Accessible.Name = "Scan decisions and planned moves";
            table.Model = store;
            table.SearchColumn = 3;
            table.EnableSearch = false;
            table.TooltipColumn = 11;
            table.EnableGridLines = TreeViewGridLines.Horizontal;
            table.Drawn += BeginTableDraw;
            table.Drawn += delegate { scanStripe = null; };
            var toggle = new CellRendererToggle();
            toggle.Toggled += (_, e) => {
                if (store.GetIterFromString(out var iter, e.Path)) ToggleMove(iter);
            };
            allMoves.Accessible.Name = allMoves.TooltipText = "Check or clear all moves, including hidden rows";
            allMoves.Clicked += delegate { if (!settingChecks) CheckMoves(allMoves.Active); };
            allMoves.Show();
            var checks = new TreeViewColumn("", toggle, "active", 1, "visible", 2) { Widget = allMoves };
            checks.SetCellDataFunc(toggle, PaintCell);
            // Hidden checkboxes do not paint a background. Keep the stripe continuous on those rows.
            var blank = new CellRendererText { Text = " ", Ypad = 0 };
            checks.PackStart(blank, true);
            checks.SetCellDataFunc(blank, (TreeViewColumn column, CellRenderer renderer, ITreeModel model, TreeIter iter) => {
                blank.Visible = !(bool)model.GetValue(iter, 2);
                PaintCell(column, renderer, model, iter);
            });
            table.AppendColumn(checks);
            string[] columns = { "Show folder", "Current", "Destination", "Episodes", "Gigas", "High", "Low", "Decision" };
            for (int i = 0; i < columns.Length; i++)
            {
                int field = i + 3;
                var cell = new CellRendererText { Ypad = 5, Xpad = 5 };
                var col = new TreeViewColumn(columns[i], cell, "text", field)
                    { SortColumnId = field, Resizable = true, Expand = field == 3 };
                if (col.Expand)
                {
                    cell.Ellipsize = Pango.EllipsizeMode.End;
                    col.MinWidth = 172;
                    var folderIcon = new CellRendererPixbuf { IconName = "folder-symbolic", Xpad = 3 };
                    col.PackStart(folderIcon, false);
                    col.Reorder(folderIcon, 0);
                    col.SetCellDataFunc(folderIcon, PaintCell);
                    var badge = new CellRendererText { Xpad = 4, Scale = .87 };
                    col.PackEnd(badge, false);
                    col.SetCellDataFunc(badge, (TreeViewColumn column, CellRenderer renderer, ITreeModel model, TreeIter iter) => {
                        PaintCell(column, renderer, model, iter);
                        var row = rows[(int)model.GetValue(iter, 0)];
                        badge.Text = row.IsEmptyFolder ? row.HasDuplicateFolder ? "Empty · Duplicate" : "Empty" :
                            row.HasDuplicateFolder ? "Duplicate" : "";
                        badge.Foreground = null;
                        if (appearance.UseTierColors && !table.Selection.IterIsSelected(iter))
                            badge.ForegroundRgba = appearance.Ink(row.IsEmptyFolder ? 4 : 3);
                    });
                }
                if (field is >= 6 and <= 9) cell.Xalign = col.Alignment = .5f;
                col.SetCellDataFunc(cell, (TreeViewColumn column, CellRenderer renderer, ITreeModel model, TreeIter iter) => {
                    PaintCell(column, renderer, model, iter);
                    var row = rows[(int)model.GetValue(iter, 0)];
                    bool strong = field == 3 || field == 10 && row.Status != "Keep" ||
                        row.ChangesTier && field == 5 || field is >= 7 and <= 9 && (int)model.GetValue(iter, field) > 0;
                    cell.Weight = (int)(strong ? Pango.Weight.Bold : Pango.Weight.Normal);
                    cell.Foreground = null;
                    if (table.Selection.IterIsSelected(iter) || !appearance.UseTierColors) return;
                    if (field == 3 && (row.IsEmptyFolder || row.HasDuplicateFolder))
                        cell.ForegroundRgba = appearance.Ink(row.IsEmptyFolder ? 4 : 3);
                    if (field is >= 7 and <= 9 && strong) cell.ForegroundRgba = appearance.Ink(field - 7);
                    if (field == 10 && strong)
                        cell.ForegroundRgba = appearance.Ink(row.Status switch {
                            "Failed" => 4, "Review" => 3, "Moved" => 2, _ => 1
                        });
                });
                table.AppendColumn(col);
            }
            var note = new CellRendererText { Ypad = 5, Xpad = 5, Ellipsize = Pango.EllipsizeMode.End };
            noteColumn = new TreeViewColumn("Note", note, "text", 12) {
                SortColumnId = 12, Resizable = true, MinWidth = 190, Expand = true, Visible = false
            };
            noteColumn.SetCellDataFunc(note, PaintCell);
            table.AppendColumn(noteColumn);
            store.SetSortColumnId(3, SortType.Ascending);
            store.SortColumnChanged += delegate { UpdateQueue(); };
            table.Selection.Changed += delegate { if (!refreshing) SelectionChanged(); };
            table.RowActivated += delegate { if (Selected?.HasDuplicateMergeConflict == true) OpenDock(1); else Explain(); };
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

        private void ToggleMove(TreeIter iter)
        {
            var row = rows[(int)store.GetValue(iter, 0)];
            if (!row.CanSelect || operation != null) return;
            row.SelectedForMove = !row.SelectedForMove;
            store.SetValue(iter, 1, row.SelectedForMove);
            UpdateButtons();
        }

        private static string DecisionLabel(Row row)
        {
            string marker = row.Status switch {
                "Move" => "→", "Review" => "⚠", "Keep" => "=", "Moved" => "✓", "Failed" => "!", _ => ""
            };
            return marker + "  " + row.Decision;
        }

        private void SetFilter(int index)
        {
            activeFilter = index;
            if (index == Preview.ConflictFilter) search.Text = "";
            Refresh();
        }

        private void Refresh()
        {
            if (refreshing) return;
            refreshing = true;
            var selected = Selected;
            var query = search.Text.Trim();
            var counts = Preview.FilterCounts(rows, query);
            if (activeFilter == 4 && counts[4] == 0) activeFilter = 0;
            for (int i = 0; i < filters.Length; i++)
            {
                filters[i].Label = $"{filterNames[i]}  {counts[i]:N0}";
                filters[i].Active = activeFilter == i;
                filters[i].Visible = i != 4 || counts[i] > 0;
            }
            visibleRows = new HashSet<Row>(Preview.Filter(rows, query, activeFilter));
            store.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!visibleRows.Contains(row)) continue;
                var iter = store.AppendValues(i, row.CanSelect && row.SelectedForMove, row.CanSelect, row.Show,
                    row.Current, row.Destination ?? "—", row.Episodes, row.Gigas, row.High, row.Low, DecisionLabel(row),
                    GLib.Markup.EscapeText(row.Show + "\n" + row.Detail), row.Note ?? "");
                if (row == selected) table.Selection.SelectIter(iter);
            }
            if (Selected == null && store.GetIterFirst(out var first)) table.Selection.SelectIter(first);
            refreshing = false;
            shown.Text = visibleRows.Count == rows.Count ? "" : $"{visibleRows.Count:N0} of {rows.Count:N0} shown";
            empty.Text = roots == null ? "Choose your library folders, then scan to preview moves.\nNo folders move until you confirm." :
                rows.Count == 0 ? "No show folders found." : "No matching folders. Try another name or filter.";
            empty.Visible = visibleRows.Count == 0;
            SelectionChanged();
            UpdateButtons();
        }

        internal void UpdateButtons()
        {
            int count = rows.Count(r => r.CanSelect && r.SelectedForMove);
            int total = rows.Count(r => r.CanSelect);
            int missing = count - visibleRows.Count(r => r.CanSelect && r.SelectedForMove);
            bool idle = operation == null;
            settingChecks = true;
            allMoves.Active = total > 0 && count == total;
            allMoves.Inconsistent = count > 0 && count < total;
            allMoves.Sensitive = idle && total > 0;
            settingChecks = false;
            checkedCount.Text = $"{count:N0} checked";
            hidden.Label = $"{missing:N0} hidden";
            hidden.Visible = missing > 0;
            hidden.Sensitive = idle;
            apply.Label = $"Apply {count:N0} _move" + (count == 1 ? "" : "s") + "    Ctrl ↵";
            apply.Sensitive = clear.Sensitive = idle && count > 0;
            selectAll.Sensitive = idle && count < total;
            scan.Sensitive = idle && validation.Text.Length == 0;
        }

        private void CheckMoves(bool check)
        {
            if (operation != null) return;
            foreach (var row in rows.Where(r => r.CanSelect)) row.SelectedForMove = check;
            Refresh();
        }

        private void Plan(Row row, int tier)
        {
            if (row == null || operation != null) return;
            try
            {
                if (tier == -1) Organizer.ClearReviewOverride(row);
                else Organizer.QueueReviewMove(row, tier, roots, rows);
                Refresh();
                status.Text = tier == -1 ? "Restored the Review decision." : "Manual move checked for " + Organizer.Tiers[tier] + ".";
            }
            catch (Exception ex) { Error(Window, "Cannot plan move", ex); }
        }

        private void OpenFolder(Row row)
        {
            if (row == null || operation != null) return;
            try
            {
                if (!Directory.Exists(row.FolderPath)) throw new DirectoryNotFoundException("The show folder is unavailable.");
                using var process = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { row.FolderPath } });
            }
            catch (Exception ex) { Error(Window, "Open folder", ex); }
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
            Add("Open folder", () => OpenFolder(row));
            Add("Explain decision", Explain);
            if (rows.Count > 1)
                Add(row.HasDuplicateMergeConflict ? "Preview merge" : "Compare folders", () => OpenDock(1));
            if (row.CanOverride)
            {
                foreach (var tier in Organizer.Tiers.Where(t => t != row.Current))
                    Add("Plan move to " + tier, () => Plan(row, Array.IndexOf(Organizer.Tiers, tier)));
                if (row.IsManualMove) Add("Restore Review decision", () => Plan(row, -1));
            }
            Add(noteColumn.Visible ? "Hide note column" : "Show note column", () => noteColumn.Visible = !noteColumn.Visible);
            menu.ShowAll();
            // Give GTK the original input event for the Wayland popup grab.
            // Keyboard and button actions use a widget anchor on either backend.
            if (trigger != null) menu.PopupAtPointer(trigger);
            else menu.PopupAtWidget(anchor, Gdk.Gravity.SouthWest, Gdk.Gravity.NorthWest, null);
        }
    }
}
