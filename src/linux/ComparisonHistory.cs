// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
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
        private readonly ComboBoxText partnerPicker = Options("Compare with");
        private readonly Label comparisonHeading = Heading(""), comparedFolder = Text(""), comparisonInfo = Text("", true);
        private readonly Label comparisonUnits = Text("");
        private readonly TreeView paired = CompactTable("Compared episodes", "Episode", "Left", "Right", "Result");
        private readonly TreeView recorded = CompactTable("Move history", "Show folder", "Move", "Status");
        private readonly Label recordInfo = Text("", true);
        private List<ComparisonChoice> partners = new List<ComparisonChoice>();
        private List<MoveRecord> records = new List<MoveRecord>();
        private Button expandComparison, stopComparison, expandHistory, undo, undoBatch;
        private Row subject, partner;
        private CancellationTokenSource comparing;
        private int historyVersion;
        private readonly List<Task> pendingReads = new List<Task>();

        private void TrackRead(Task read)
        {
            pendingReads.RemoveAll(task => task.IsCompleted);
            pendingReads.Add(read);
        }

        private async Task FinishReads()
        {
            CancelComparison();
            historyVersion++;
            await Task.WhenAll(pendingReads.ToArray());
            pendingReads.Clear();
        }

        private static TreeView CompactTable(string name, params string[] columns)
        {
            var table = new TreeView { EnableGridLines = TreeViewGridLines.Horizontal, TooltipColumn = columns.Length };
            table.Accessible.Name = name;
            var types = Enumerable.Repeat(typeof(string), columns.Length + 1).Append(typeof(int)).ToArray();
            table.Model = new ListStore(types);
            for (int i = 0; i < columns.Length; i++)
            {
                var cell = new CellRendererText { Ypad = 6, Xpad = 4, Ellipsize = Pango.EllipsizeMode.End };
                var column = new TreeViewColumn(columns[i], cell, "text", i) {
                    Expand = true, Resizable = true, MinWidth = i == 0 ? 84 : 62, SortColumnId = i
                };
                table.AppendColumn(column);
            }
            return table;
        }

        private void ConfigureComparison()
        {
            var info = Stack(9);
            info.Margin = 12;
            info.PackStart(comparisonHeading, false, false, 0);
            comparedFolder.Ellipsize = Pango.EllipsizeMode.Middle;
            info.PackStart(comparedFolder, false, false, 0);
            LimitCombo(partnerPicker, 25);
            info.PackStart(partnerPicker, false, false, 0);
            info.PackStart(comparisonInfo, false, false, 0);
            comparison.PackStart(info, false, false, 0);
            comparison.PackStart(Scroll(paired), true, true, 0);
            var bar = Bar();
            comparisonUnits.Ellipsize = Pango.EllipsizeMode.End;
            bar.PackStart(comparisonUnits, true, true, 0);
            stopComparison = Command("Stop", () => comparing?.Cancel());
            expandComparison = Command("Full details…", Compare);
            bar.PackStart(stopComparison, false, false, 0);
            bar.PackStart(expandComparison, false, false, 0);
            bar.PackEnd(Command("‹  Decision", () => OpenDock(0)), false, false, 0);
            comparison.PackEnd(bar, false, false, 0);
            partnerPicker.Changed += delegate {
                if (partnerPicker.Active >= 0 && subject != null) TrackRead(CompareSelected(subject, partners[partnerPicker.Active].Show));
            };
        }

        private void CancelComparison()
        {
            comparing?.Cancel();
            comparing = null;
            subject = null;
        }

        private void ShowComparison(Row row)
        {
            if (row == subject || operation != null) return;
            CancelComparison();
            bool conflict = row.HasDuplicateMergeConflict;
            comparisonHeading.Text = conflict ? "Preview merge" : "Compare folders";
            comparedFolder.Text = row.Show + " · " + row.Library;
            comparedFolder.TooltipText = row.FolderPath;
            subject = row;
            partners = ComparisonChoices(row);
            partnerPicker.RemoveAll();
            foreach (var item in partners) partnerPicker.AppendText(item.Label);
            partnerPicker.Sensitive = partners.Count > 0;
            if (partners.Count == 0)
            {
                ((ListStore)paired.Model).Clear();
                comparisonInfo.Text = "No second folder available. Scan again to refresh.";
                stopComparison.Visible = expandComparison.Sensitive = false;
                return;
            }
            int index = partners.FindIndex(item => item.Show == partner);
            partnerPicker.Active = index >= 0 ? index : 0;
        }

        private async Task CompareSelected(Row left, Row right)
        {
            comparing?.Cancel();
            using var current = new CancellationTokenSource();
            comparing = current;
            partner = right;
            partnerPicker.TooltipText = right.FolderPath;
            bool conflict = left.HasDuplicateMergeConflict;
            var model = (ListStore)paired.Model;
            model.Clear();
            paired.Columns[3].Visible = conflict;
            paired.Columns[1].Title = left.Library == right.Library ? "First" : left.Library;
            paired.Columns[2].Title = left.Library == right.Library ? "Second" : right.Library;
            comparisonUnits.Text = selectedMode == SortingMode.Bitrate ? "Bitrate in Mbps" : "Size in GB";
            comparisonInfo.Text = "Comparing folders…";
            stopComparison.Visible = true;
            expandComparison.Sensitive = false;
            var progress = new Progress<string>(message => { if (comparing == current) comparisonInfo.Text = message; });
            var token = current.Token;
            try
            {
                // Let rapid keyboard navigation settle before reading a large pair of folders.
                await Task.Delay(120, token);
                var result = await Task.Run(() => {
                    if (conflict)
                    {
                        bool metadata = true;
                        try { MediaMetadata.ValidateAvailability(); }
                        catch (IOException) { metadata = false; }
                        var preview = new MergePreview(left, right, metadata, token, progress);
                        return (preview.Lines, "Read-only · " + preview.Summary);
                    }
                    var pair = new DuplicateComparison(left, right, null, token);
                    return (pair.Lines, pair.CoverageSummary);
                }, token);
                if (comparing != current) return;
                token.ThrowIfCancellationRequested();
                comparisonInfo.Text = result.Item2;
                comparisonInfo.TooltipText = conflict ? "Proposed destination · " + left.ScanTargetPath : null;
                string Value(EpisodeResult episode, string files)
                {
                    if (episode == null) return files == "—" ? "—" : "See details";
                    var measure = Preview.Measure(episode, selectedMode);
                    return measure?.ToString("0.###") ?? "—";
                }
                foreach (var line in result.Lines)
                {
                    var tooltip = line.Episode + "\n" + line.Left + "\n" + line.Right;
                    if (conflict) tooltip += "\n" + line.Result;
                    model.AppendValues(line.Episode, Value(line.LeftEpisode, line.Left), Value(line.RightEpisode, line.Right),
                        line.Result ?? "", GLib.Markup.EscapeText(tooltip), 0);
                }
            }
            catch (OperationCanceledException) { if (comparing == current) comparisonInfo.Text = "Comparison canceled."; }
            catch (Exception ex) { if (comparing == current) comparisonInfo.Text = "Comparison failed. " + ex.Message; }
            finally
            {
                if (comparing == current)
                {
                    comparing = null;
                    stopComparison.Visible = false;
                    expandComparison.Sensitive = true;
                }
            }
        }

        private void ConfigureHistory()
        {
            var description = Stack(8);
            description.Margin = 12;
            var header = Line();
            header.PackStart(Heading("Move history"), true, true, 0);
            expandHistory = Command("Full history…", async () => await History());
            header.PackEnd(expandHistory, false, false, 0);
            description.PackStart(header, false, false, 0);
            description.PackStart(Text("Select a move to return an unchanged folder to its original location.", true), false, false, 0);
            recordsPage.PackStart(description, false, false, 0);
            recordsPage.PackStart(Scroll(recorded), true, true, 0);
            recordInfo.Selectable = true;
            recordInfo.Margin = 10;
            var details = Scroll(recordInfo);
            details.SetSizeRequest(-1, 110);
            recordsPage.PackStart(details, false, false, 0);
            var bar = Bar();
            bar.Homogeneous = true;
            undo = Command("Undo selected", async () => {
                if (SelectedRecord is MoveRecord record) await Restore(new[] { record });
            });
            undoBatch = Command("Undo batch", async () => await Restore(SelectedBatch()));
            bar.PackStart(undo, true, true, 0);
            bar.PackStart(undoBatch, true, true, 0);
            recordsPage.PackEnd(bar, false, false, 0);
            recorded.Selection.Changed += delegate { UpdateRecord(); };
        }

        private async Task History()
        {
            if (operation != null || !expandHistory.Sensitive) return;
            var dialog = Sheet(Window, "Move history", 980, 560);
            var table = Table("Recorded moves", true, "Started", "Show folder", "Original location", "Destination", "Status");
            var model = (ListStore)table.Model;
            var detail = Text("", true);
            detail.Selectable = true;
            dialog.ContentArea.PackStart(Scroll(table), true, true, 0);
            dialog.ContentArea.PackStart(detail, false, false, 0);
            var actions = Line();
            MoveRecord[] selected = null;
            var undo = Command("_Undo selected move", () => dialog.Respond(ResponseType.Accept));
            var batch = Command("Undo _batch", () => dialog.Respond(ResponseType.Apply));
            actions.PackStart(undo, false, false, 0);
            actions.PackStart(batch, false, false, 0);
            dialog.ContentArea.PackStart(actions, false, false, 0);
            // Keep the row identity attached through changes of sort order.
            for (int i = 0; i < records.Count; i++)
            {
                var item = records[i];
                model.AppendValues(item.Time, item.Show, item.Original, item.Destination, item.Status, i);
            }
            void Update()
            {
                var current = table.Selection.GetSelected(out TreeIter iter) ? records[(int)model.GetValue(iter, 5)] : null;
                selected = current == null ? Array.Empty<MoveRecord>() : records.Where(r => r.Batch == current.Batch && CanUndo(r)).ToArray();
                undo.Sensitive = current != null && CanUndo(current);
                batch.Sensitive = selected.Length > 0;
                detail.Text = (current == null ? "No move selected." : $"{selected.Length} undoable in this batch. {current.Note}") +
                    (history.UnreadableCount == 0 ? "" : $" {history.UnreadableCount} records could not be read.");
            }
            table.Selection.Changed += delegate { Update(); };
            var current = SelectedRecord;
            if (model.GetIterFirst(out var first))
            {
                using var path = new TreePath(new[] { Math.Max(0, records.IndexOf(current)) });
                table.SetCursor(path, table.Columns[1], false);
                table.ScrollToCell(path, null, false, 0, 0);
            }
            Update();
            dialog.ShowAll();
            var response = (ResponseType)dialog.Run();
            if (response == ResponseType.Accept && table.Selection.GetSelected(out TreeIter iter))
                selected = new[] { records[(int)model.GetValue(iter, 5)] };
            var restore = selected;
            Widgets.CloseDialog(dialog);
            if ((response != ResponseType.Accept && response != ResponseType.Apply) || restore.Length == 0) return;
            await Restore(restore);
        }

        private MoveRecord SelectedRecord => recorded.Selection.GetSelected(out var iter)
            ? records[(int)recorded.Model.GetValue(iter, 4)] : null;

        private MoveRecord[] SelectedBatch()
        {
            var current = SelectedRecord;
            return current == null ? Array.Empty<MoveRecord>() :
                records.Where(r => r.Batch == current.Batch && CanUndo(r)).ToArray();
        }

        private void UpdateRecord()
        {
            var item = SelectedRecord;
            int count = SelectedBatch().Length;
            undo.Sensitive = item != null && CanUndo(item);
            undoBatch.Sensitive = count > 0;
            recordInfo.Text = item == null ? "No move selected." :
                $"{item.Show}  ·  {item.Time}  ·  {count} undoable in batch\n{item.Original}\n→ {item.Destination}\n{item.Note}".TrimEnd();
            if (history.UnreadableCount > 0) recordInfo.Text += $"\n{history.UnreadableCount} records could not be read.";
        }

        private async Task LoadHistory()
        {
            int version = ++historyVersion;
            var model = (ListStore)recorded.Model;
            model.Clear();
            expandHistory.Sensitive = undo.Sensitive = undoBatch.Sensitive = false;
            recordInfo.Text = "Reading move history…";
            try
            {
                var loaded = await Task.Run(history.Load);
                if (historyVersion != version || !Window.IsRealized) return;
                records = loaded;
                expandHistory.Sensitive = true;
                for (int i = 0; i < records.Count; i++)
                {
                    var item = records[i];
                    string Location(string path) => Path.GetFileName(Path.GetDirectoryName(path));
                    model.AppendValues(item.Show, Location(item.Original) + " → " + Location(item.Destination),
                        item.Status, GLib.Markup.EscapeText(item.Original + "\n→ " + item.Destination), i);
                }
                if (model.GetIterFirst(out var first)) recorded.Selection.SelectIter(first);
                UpdateRecord();
            }
            catch (Exception ex)
            {
                if (historyVersion == version && Window.IsRealized) recordInfo.Text = "Could not read move history. " + ex.Message;
            }
        }
    }
}
