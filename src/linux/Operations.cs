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
        private void Cancel()
        {
            operation?.Cancel();
            cancel.Sensitive = false;
            status.Text = "Canceling safely…";
        }

        private async Task Run(string start, Func<CancellationToken, IProgress<string>, Task<string>> job)
        {
            if (operation != null) return;
            using var current = new CancellationTokenSource();
            operation = current;
            sidebar.Sensitive = results.Sensitive = historyButton.Sensitive = scan.Sensitive = false;
            cancel.Sensitive = cancel.Visible = true;
            spinner.Start();
            status.Text = start;
            var progress = new Progress<string>(message => {
                if (operation == current && !current.IsCancellationRequested) status.Text = message;
            });
            try { status.Text = await job(current.Token, progress); }
            catch (OperationCanceledException) { status.Text = "Canceled. Check the preview and move history for completed moves."; }
            catch (Exception ex)
            {
                ResetPreview();
                status.Text = "Operation stopped.";
                Error(Window, status.Text, ex.GetBaseException());
            }
            finally
            {
                operation = null;
                spinner.Stop();
                cancel.Visible = false;
                sidebar.Sensitive = results.Sensitive = historyButton.Sensitive = true;
                status.TooltipText = status.Text;
                Refresh();
            }
        }

        private async Task Scan()
        {
            if (operation != null || ReadLimits(selectedMode, out var criteria) != null) return;
            string[] locations;
            try { locations = ReadPaths(); }
            catch (Exception ex) { Error(Window, "Check library folders", ex); return; }
            ResetPreview();
            var sorting = selectedMode;
            int parallel = workers.ValueAsInt;
            await Run("Checking library folders…", async (token, progress) => {
                int hits = 0;
                rows = await Task.Run(() => {
                    var media = sorting == SortingMode.Bitrate ? cache.Value : null;
                    int before = media?.Hits ?? 0;
                    try { return Organizer.Scan(locations, sorting, criteria, media, parallel, token, progress); }
                    finally
                    {
                        hits = (media?.Hits ?? 0) - before;
                        media?.Save();
                    }
                });
                roots = locations;
                return hits == 0 ? "Scan complete." : $"Scan complete. Reused {hits:N0} cached durations.";
            });
        }

        private async Task Apply()
        {
            if (operation != null || roots == null) return;
            var pending = rows.Where(r => r.CanSelect && r.SelectedForMove).ToArray();
            if (pending.Length == 0) return;
            string totals = string.Join("\n", Organizer.Tiers.Select(t => t + " · " + pending.Count(r => r.Destination == t)));
            if (!Confirm(Window, "Apply planned moves", $"Move {pending.Length:N0} checked show folder(s)?\n\n" + totals +
                "\n\nThis includes checked rows hidden by the current filter. Each move includes the entire folder.")) return;
            await Run("Checking destinations…", async (token, progress) => {
                int moved = 0, failed = 0;
                string batch = Guid.NewGuid().ToString("N");
                await Task.Run(() => Organizer.ValidateRoots(roots));
                foreach (var row in pending)
                {
                    token.ThrowIfCancellationRequested();
                    status.Text = $"Moving {moved + failed + 1:N0} of {pending.Length:N0} · {row.Show}";
                    try
                    {
                        await Task.Run(() => history.RecordMove(row, batch, token, progress));
                        row.Status = "Moved";
                        row.Detail = "Moved to " + row.TargetPath;
                        moved++;
                    }
                    catch (Exception ex) when (Organizer.FilesystemError(ex))
                    {
                        row.Status = "Failed";
                        row.Detail = ex.Message;
                        failed++;
                    }
                    row.SelectedForMove = false;
                }
                if (filter.Active == 1 && !rows.Any(r => r.CanSelect)) filter.Active = failed > 0 ? 2 : 4;
                return $"{moved:N0} moved · {failed:N0} failed.";
            });
        }

        private static bool CanUndo(MoveRecord record) =>
            record.State == MoveState.Moved || record.State == MoveState.Moving || record.State == MoveState.Undoing;

        private async Task History()
        {
            List<MoveRecord> records = null;
            await Run("Reading move history…", async (token, progress) => {
                var loaded = await Task.Run(history.Load);
                token.ThrowIfCancellationRequested();
                records = loaded;
                return "Move history loaded.";
            });
            if (records == null || operation != null) return;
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
            if (model.GetIterFirst(out var first)) table.Selection.SelectIter(first);
            Update();
            dialog.ShowAll();
            var response = (ResponseType)dialog.Run();
            if (response == ResponseType.Accept && table.Selection.GetSelected(out TreeIter iter))
                selected = new[] { records[(int)model.GetValue(iter, 5)] };
            var restore = selected;
            dialog.Destroy();
            if ((response != ResponseType.Accept && response != ResponseType.Apply) || restore.Length == 0) return;
            string message = restore.Length == 1 ? $"Restore “{restore[0].Show}” to its original folder?"
                : $"Restore {restore.Length:N0} folders from this batch?";
            if (!Confirm(Window, "Undo moves", message)) return;
            ResetPreview();
            await Run("Checking recorded folders…", async (token, progress) => {
                int restored = 0;
                var issues = new List<string>();
                await Task.Run(() => {
                    foreach (var item in restore)
                    {
                        token.ThrowIfCancellationRequested();
                        progress.Report("Restoring “" + item.Show + "”…");
                        try { history.Undo(item, token, progress); restored++; }
                        catch (Exception ex) when (Organizer.FilesystemError(ex)) { issues.Add(item.Show + " · " + ex.Message); }
                    }
                });
                if (issues.Count != 0) Error(Window, "Some folders could not be restored",
                    new IOException(string.Join("\n", issues.Take(6)) + (issues.Count > 6 ? "\nSee move history for details." : "")));
                return $"{restored:N0} restored · {issues.Count:N0} failed. Scan again to refresh.";
            });
        }
    }
}
