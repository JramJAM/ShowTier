// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AnimeOrganizer
{
    internal sealed class HistoryWindow
    {
        private readonly Window window;
        private readonly MoveHistory history;
        private readonly DataGrid grid;
        private readonly Button undo;
        private readonly Button undoBatch;
        private readonly Button close;
        private readonly TextBlock details;
        private readonly TextBlock status;
        private List<MoveRecord> records = new List<MoveRecord>();
        private CancellationTokenSource operation;
        private bool closeAfterWork;
        private bool attemptedUndo;

        public HistoryWindow(Window owner, MoveHistory history)
        {
            this.history = history;
            var body = new DockPanel { Margin = new Thickness(20) };
            window = ReviewWindows.Dialog(owner, "Move history", body, 1100, 640);
            var header = ReviewWindows.Heading("Move history");
            header.Margin = new Thickness(0, 0, 0, 12);
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);

            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var actionRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            undo = ReviewWindows.Action(owner, "_Undo selected move");
            undoBatch = ReviewWindows.Action(owner, "Undo _batch");
            close = ReviewWindows.Action(owner, "Close");
            undoBatch.Margin = close.Margin = new Thickness(7, 0, 0, 0);
            actionRow.Children.Add(undo);
            actionRow.Children.Add(undoBatch);
            actionRow.Children.Add(close);
            details = ReviewWindows.Text("");
            status = ReviewWindows.Text("");
            footer.Children.Add(actionRow);
            footer.Children.Add(details);
            footer.Children.Add(new ScrollViewer { Content = status, MaxHeight = 104, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);

            grid = ReviewWindows.Table("Recorded show folder moves");
            ReviewWindows.Column(grid, "Started", "Time", 145);
            ReviewWindows.Column(grid, "Show folder", "Show", 165);
            ReviewWindows.Column(grid, "Original location", "Original", 1, true);
            ReviewWindows.Column(grid, "Destination", "Destination", 1, true);
            ReviewWindows.Column(grid, "Status", "Status", 105);
            body.Children.Add(grid);
            grid.SelectionChanged += delegate { UpdateActions(); };
            undo.Click += async delegate
            {
                var record = grid.SelectedItem as MoveRecord;
                if (record != null) await Restore(new[] { record });
            };
            undoBatch.Click += async delegate
            {
                var record = grid.SelectedItem as MoveRecord;
                if (record != null) await Restore(BatchFor(record).Where(CanUndo).ToArray());
            };
            close.Click += delegate
            {
                if (operation == null) window.Close();
                else operation.Cancel();
            };
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (operation == null) return;
                args.Cancel = true;
                closeAfterWork = true;
                operation.Cancel();
            };
            Reload();
        }

        public bool Show()
        {
            window.ShowDialog();
            return attemptedUndo;
        }

        internal static bool CanUndo(MoveRecord record)
        {
            return record.State == MoveState.Moved || record.State == MoveState.Moving || record.State == MoveState.Undoing;
        }

        private IEnumerable<MoveRecord> BatchFor(MoveRecord selected)
        {
            return records.Where(record => record.Batch == selected.Batch);
        }

        private void Reload()
        {
            var selected = grid.SelectedItem as MoveRecord;
            records = history.Load();
            grid.ItemsSource = records;
            grid.SelectedItem = selected == null ? records.FirstOrDefault()
                : records.FirstOrDefault(record => record.Id == selected.Id);
            UpdateActions();
        }

        private void UpdateActions()
        {
            var record = grid.SelectedItem as MoveRecord;
            undo.IsEnabled = operation == null && record != null && CanUndo(record);
            int count = record == null ? 0 : BatchFor(record).Count(CanUndo);
            undoBatch.IsEnabled = operation == null && count > 0;
            details.Text = record == null ? (records.Count == 0 ? "No moves have been recorded." : "Select a move to see its batch.")
                : string.Format(CultureInfo.CurrentCulture, "{0:N0} undoable in this batch. {1}", count, record.Note).Trim();
            if (history.UnreadableCount > 0)
                details.Text += string.Format(CultureInfo.CurrentCulture, " {0:N0} history records could not be read.", history.UnreadableCount);
        }

        internal static bool ConfirmUndo(Window owner, MoveRecord[] selected)
        {
            string message = selected.Length == 1 ? "Restore “" + selected[0].Show + "” to its original folder?"
                : string.Format(CultureInfo.CurrentCulture, "Restore {0:N0} show folders from this batch?", selected.Length);
            return ReviewWindows.Confirm(owner, message, "Undo moves", selected.Length == 1 ? "_Undo move" : "_Undo batch");
        }

        private async Task Restore(MoveRecord[] selected)
        {
            if (operation != null || selected.Length == 0 || !ConfirmUndo(window, selected)) return;

            attemptedUndo = true;
            var current = new CancellationTokenSource();
            operation = current;
            var token = current.Token;
            var progress = new Progress<string>(text =>
            {
                if (operation == current && !token.IsCancellationRequested) status.Text = text;
            });
            grid.IsEnabled = false;
            close.Content = "Cancel undo";
            status.Text = "Checking recorded folders…";
            UpdateActions();
            try { status.Text = await UndoAsync(history, selected, token, progress); }
            finally
            {
                operation.Dispose();
                operation = null;
                grid.IsEnabled = true;
                close.Content = "Close";
                try { Reload(); }
                catch (Exception ex) { status.Text += Environment.NewLine + "Could not reload move history. " + ex.Message; }
                if (closeAfterWork) window.Close();
            }
        }

        internal static async Task<string> UndoAsync(MoveHistory history, MoveRecord[] selected,
            CancellationToken token, IProgress<string> progress)
        {
            int undone = 0;
            var issues = new List<string>();
            try
            {
                await Task.Run(() =>
                {
                    foreach (var record in selected)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            history.Undo(record, token, progress);
                            undone++;
                        }
                        catch (Exception ex)
                        {
                            if (!Organizer.FilesystemError(ex)) throw;
                            issues.Add(record.Show + " · " + ex.Message);
                        }
                    }
                });
            }
            catch (OperationCanceledException) { issues.Add("Undo was canceled."); }
            catch (Exception ex) { issues.Add(ex.Message); }
            return string.Format(CultureInfo.CurrentCulture, "{0:N0} restored.", undone) +
                (issues.Count == 0 ? "" : Environment.NewLine + string.Join(Environment.NewLine, issues));
        }
    }
}
