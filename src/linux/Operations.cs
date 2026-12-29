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
            sidebar.Sensitive = presets.Sensitive = results.Sensitive = dock.Sensitive = panel.Sensitive = false;
            UpdateButtons();
            cancel.Sensitive = cancel.Visible = true;
            spinner.Start();
            status.Text = start;
            var progress = new Progress<string>(message => {
                if (operation == current && !current.IsCancellationRequested) status.Text = message;
            });
            try
            {
                await FinishReads();
                current.Token.ThrowIfCancellationRequested();
                status.Text = await job(current.Token, progress);
            }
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
                sidebar.Sensitive = presets.Sensitive = results.Sensitive = dock.Sensitive = panel.Sensitive = true;
                status.TooltipText = status.Text;
                Refresh();
                if (dock.Visible && activePage == 2) TrackRead(LoadHistory());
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
                OpenDock(0);
                return hits == 0 ? "Scan complete." : $"Scan complete. Reused {hits:N0} cached durations.";
            });
        }

        private async Task Apply()
        {
            if (operation != null || roots == null) return;
            var batch = new MoveBatch(rows);
            if (batch.Count == 0) return;
            if (!Confirm(Window, "Apply planned moves", Preview.Confirmation(batch, visibleRows) +
                "\n\nEach move includes the entire folder.")) return;
            await Run("Checking destinations…", async (token, progress) => {
                await batch.ApplyAsync(roots, history, token, progress);
                if (!batch.Canceled && activeFilter == 1 && !rows.Any(r => r.CanSelect))
                    activeFilter = batch.Failed > 0 ? 2 : 4;
                return batch.Summary;
            });
        }

        private static bool CanUndo(MoveRecord record) =>
            record.State == MoveState.Moved || record.State == MoveState.Moving || record.State == MoveState.Undoing;

        private async Task Restore(MoveRecord[] restore)
        {
            if (operation != null || restore.Length == 0 || !restore.All(CanUndo)) return;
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
