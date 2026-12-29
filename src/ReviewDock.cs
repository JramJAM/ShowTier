// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AnimeOrganizer
{
    internal sealed partial class MainWindow
    {
        private int activeReview;
        private CancellationTokenSource dockRead;
        private Task dockWork = Task.FromResult(0);
        private ComboBox comparePicker;
        private DataGrid comparisonGrid, historyGrid;
        private TextBlock compareMessage, historyMessage;
        private Button expandComparison, expandHistory, undoSelected, undoBatch;
        private Button stopComparison;
        private Row compareLeft;
        private bool compareMerge;
        private List<Row> compareRows;
        private ComparisonReport report;
        private string selectedMoveId;
        private List<MoveRecord> dockRecords;

        private void InitializeReviewDock()
        {
            comparePicker = Find<ComboBox>("ComparePicker");
            comparisonGrid = Find<DataGrid>("ComparisonGrid");
            compareMessage = Find<TextBlock>("CompareMessage");
            expandComparison = Find<Button>("ExpandComparisonButton");
            stopComparison = Find<Button>("StopComparison");
            stopComparison.Click += delegate
            {
                if (dockRead == null || activeReview != 2) return;
                dockRead.Cancel();
                compareMessage.Text = "Comparison canceled. Choose another folder to compare.";
            };
            comparePicker.SelectionChanged += delegate { ComparePartner(); };
            expandComparison.Click += delegate
            {
                var partner = comparePicker.SelectedItem as ComparisonChoice;
                if (operation != null || partner == null || report == null) return;
                new ComparisonWindow(Window, compareLeft, compareRows, mediaCache, compareMerge).Expand(partner.Show, report);
            };
            Find<Button>("BackToDecision").Click += delegate { ShowReviewTab(1); };

            historyGrid = Find<DataGrid>("HistoryGrid");
            historyMessage = Find<TextBlock>("HistoryMessage");
            expandHistory = Find<Button>("ExpandHistoryButton");
            undoSelected = Find<Button>("UndoSelectedButton");
            undoBatch = Find<Button>("UndoBatchButton");
            historyGrid.SelectionChanged += delegate { UpdateHistorySelection(); };
            expandHistory.Click += delegate
            {
                if (operation != null || dockRead != null) return;
                ShowFullHistory();
                if (activeReview == 3 && dockRead == null) LoadDockHistory();
            };
            undoSelected.Click += async delegate { await UndoFromDock(false); };
            undoBatch.Click += async delegate { await UndoFromDock(true); };
        }

        // Reads may still be inside a native probe when cancellation is requested.
        // Serialize replacements and let scan, apply and undo await the final read.
        private Task WaitForReviewDockAsync() { return dockWork; }

        private void CancelReviewDock()
        {
            activeReview = 0;
            if (dockRead != null) dockRead.Cancel();
            compareLeft = null;
            compareRows = null;
            if (comparePicker == null) return;
            comparePicker.ItemsSource = null;
            ClearComparison();
            var source = Find<TextBlock>("CompareSource");
            source.Text = "";
            source.ToolTip = null;
            historyGrid.ItemsSource = null;
            historyMessage.Text = "";
            dockRecords = null;
            UpdateHistorySelection();
        }

        private void ReadDock<T>(TextBlock message, Func<CancellationToken, IProgress<string>, T> read, Action<T> show)
        {
            if (dockRead != null) dockRead.Cancel();
            dockRead = new CancellationTokenSource();
            dockWork = ReadDockAsync(dockWork, dockRead, message, read, show);
        }

        private async Task ReadDockAsync<T>(Task previous, CancellationTokenSource current, TextBlock message,
            Func<CancellationToken, IProgress<string>, T> read, Action<T> show)
        {
            var token = current.Token;
            var progress = new Progress<string>(text =>
            {
                if (dockRead == current && !token.IsCancellationRequested) message.Text = text;
            });
            try
            {
                await previous;
                token.ThrowIfCancellationRequested();
                // Arrowing through results should not start a new disk scan for each intermediate row.
                if (message == compareMessage) await Task.Delay(120, token);
                var result = await Task.Run(() => read(token, progress), token);
                if (!token.IsCancellationRequested) show(result);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    message.Text = (activeReview == 3 ? "Could not load move history. " : "Comparison failed. ") + ex.Message;
            }
            finally
            {
                if (dockRead == current)
                {
                    dockRead = null;
                    stopComparison.Visibility = Visibility.Collapsed;
                    expandHistory.IsEnabled = true;
                }
                current.Dispose();
            }
        }

        private void UpdateReviewDock(Row selected, int tab)
        {
            if (comparePicker == null || operation != null) return;
            if (tab != activeReview)
            {
                CancelReviewDock();
                activeReview = tab;
                if (tab == 3) LoadDockHistory();
            }
            if (tab != 2) return;
            if (rows == null || !rows.Contains(selected)) selected = null;
            bool merge = selected != null && selected.HasDuplicateMergeConflict;
            var candidates = merge && rows != null ? MergePreview.Peers(selected, rows) : rows;
            if (selected == compareLeft && selected != null && compareMerge == merge &&
                candidates != null && compareRows != null && (merge ? candidates.SequenceEqual(compareRows) : candidates == compareRows))
                return;

            compareLeft = null;
            comparePicker.ItemsSource = null;
            ClearComparison();
            compareMerge = merge;
            compareRows = candidates;
            Find<TextBlock>("CompareHeading").Text = merge ? "Preview merge" : "Compare folders";
            Find<TextBlock>("CompareUnit").Text = mode == SortingMode.Bitrate ? "Bitrate in Mbps" : "File size in GB";
            var source = Find<TextBlock>("CompareSource");
            source.Text = selected == null ? "" : selected.Show + " · " + selected.Library;
            source.ToolTip = selected == null ? null : selected.FolderPath;
            if (selected == null || candidates == null || candidates.Count < (merge ? 1 : 2))
            {
                comparePicker.IsEnabled = false;
                compareMessage.Text = selected == null ? "Select a folder in the move preview."
                    : merge ? "The conflicting folder is unavailable. Scan again to refresh the preview."
                    : "Scan at least two show folders to compare them.";
                return;
            }
            comparePicker.IsEnabled = true;
            comparePicker.ItemsSource = ComparisonWindow.Choices(selected, candidates, merge);
            compareLeft = selected;
            comparePicker.SelectedIndex = 0;
        }

        private void ClearComparison()
        {
            if (dockRead != null) dockRead.Cancel();
            report = null;
            comparisonGrid.ItemsSource = null;
            comparisonGrid.Columns[1].Header = "First";
            comparisonGrid.Columns[2].Header = "Second";
            expandComparison.IsEnabled = false;
            stopComparison.Visibility = Visibility.Collapsed;
            compareMessage.ToolTip = comparePicker.ToolTip = null;
            compareMessage.Text = "";
        }

        private void ComparePartner()
        {
            if (activeReview != 2 || operation != null || compareLeft == null) return;
            var partner = comparePicker.SelectedItem as ComparisonChoice;
            ClearComparison();
            if (partner == null)
            {
                compareMessage.Text = "Choose a second show folder to compare.";
                return;
            }
            Row left = compareLeft, right = partner.Show;
            bool merge = compareMerge;
            comparisonGrid.Columns[1].Header = left.Library == right.Library ? "First" : left.Library;
            comparisonGrid.Columns[2].Header = left.Library == right.Library ? "Second" : right.Library;
            comparePicker.ToolTip = right.FolderPath;
            compareMessage.Text = merge ? "Checking both folders. Files stay separate." : "Comparing episodes…";
            stopComparison.Visibility = Visibility.Visible;
            ReadDock(compareMessage, (token, progress) => ComparisonReport.Read(left, right, merge, mediaCache, token, progress),
                result =>
                {
                    report = result;
                    compareMessage.Text = merge ? "Destination · " + LibraryLabel(left.ScanTargetPath) +
                        ". Files stay separate." + Environment.NewLine + report.Summary :
                        string.Format(CultureInfo.CurrentCulture, "{0:N0} episodes compared with {1:N0}.", left.Episodes, right.Episodes);
                    compareMessage.ToolTip = merge ? "Proposed destination: " + left.ScanTargetPath :
                        string.Join(Environment.NewLine, report.LeftSummary, report.RightSummary, report.Summary);
                    comparisonGrid.ItemsSource = report.Lines.Select(line => new
                    {
                        Episode = line.Episode, Result = line.Result,
                        Left = DockMeasure(line.LeftEpisode, line.Left), Right = DockMeasure(line.RightEpisode, line.Right)
                    }).ToList();
                    expandComparison.IsEnabled = true;
                });
        }

        private object DockMeasure(EpisodeResult item, string description)
        {
            decimal? measure = item == null ? null : Preview.Measure(item, mode);
            return new
            {
                Value = measure.HasValue ? measure.Value.ToString(mode == SortingMode.Bitrate ? "0.0##" : "0.###")
                    : description == "—" ? "—" : item == null ? "See files" : "N/A",
                Tier = item == null ? null : item.Outcome,
                Detail = item == null ? description : description + Environment.NewLine + item.Outcome + " · " + item.Size
            };
        }

        private void LoadDockHistory()
        {
            expandHistory.IsEnabled = false;
            historyGrid.ItemsSource = null;
            dockRecords = null;
            UpdateHistorySelection();
            historyMessage.Text = "Loading move history…";
            ReadDock(historyMessage, (token, progress) => history.Load(), records =>
            {
                dockRecords = records;
                historyMessage.Text = history.UnreadableCount == 0 ? "" : string.Format(CultureInfo.CurrentCulture,
                    "{0:N0} history records could not be read.", history.UnreadableCount);
                var entries = records.Select(record => new HistoryEntry
                {
                    Record = record,
                    Route = LibraryLabel(record.Original) + " → " + LibraryLabel(record.Destination)
                }).ToList();
                historyGrid.ItemsSource = entries;
                historyGrid.SelectedItem = entries.FirstOrDefault(entry => entry.Record.Id == selectedMoveId) ?? entries.FirstOrDefault();
                if (historyGrid.SelectedItem != null) historyGrid.ScrollIntoView(historyGrid.SelectedItem);
                UpdateHistorySelection();
            });
        }

        private sealed class HistoryEntry
        {
            public MoveRecord Record { get; set; }
            public string Route { get; set; }
        }

        private string LibraryLabel(string path)
        {
            string parent = Path.GetDirectoryName(path);
            if (scannedRoots != null)
                for (int i = 0; i < scannedRoots.Length; i++)
                    if (Organizer.PathComparer.Equals(parent, scannedRoots[i])) return Organizer.SourceNames[i];
            string name = Path.GetFileName(parent);
            return string.IsNullOrEmpty(name) ? parent : name;
        }

        private void UpdateHistorySelection()
        {
            var entry = historyGrid.SelectedItem as HistoryEntry;
            var record = entry == null || dockRecords == null ? null : entry.Record;
            int count = record == null ? 0 : dockRecords.Count(move => move.Batch == record.Batch && HistoryWindow.CanUndo(move));
            undoSelected.IsEnabled = operation == null && record != null && HistoryWindow.CanUndo(record);
            undoBatch.IsEnabled = operation == null && count > 0;
            if (record != null) selectedMoveId = record.Id;
            Find<TextBlock>("HistoryTitle").Text = record != null ? record.Show + " · " + record.Time
                : dockRecords == null ? "" : dockRecords.Count == 0 ? "No moves have been recorded." : "Select a move.";
            Find<TextBlock>("HistoryDetails").Text = record == null ? "" : record.Original + " → " + record.Destination +
                Environment.NewLine + string.Format(CultureInfo.CurrentCulture, "{0:N0} undoable in this batch. {1}", count, record.Note).TrimEnd();
        }

        private async Task UndoFromDock(bool batch)
        {
            var entry = historyGrid.SelectedItem as HistoryEntry;
            if (entry == null || operation != null || dockRead != null || activeReview != 3) return;
            var selected = dockRecords.Where(record => (batch ? record.Batch == entry.Record.Batch : record == entry.Record)
                && HistoryWindow.CanUndo(record)).ToArray();
            if (selected.Length == 0 || !HistoryWindow.ConfirmUndo(Window, selected)) return;
            var current = StartOperation("Checking recorded folders…");
            string result;
            try
            {
                result = await HistoryWindow.UndoAsync(history, selected, current.Token, CreateProgress(current));
            }
            finally
            {
                ResetPreview();
                FinishOperation();
            }
            SetStatus(result.Split('\n')[0].TrimEnd() + " Scan again to refresh the library after undo.");
            if (result.Contains(Environment.NewLine)) ReviewWindows.Prompt(Window, result, "Undo moves");
        }
    }
}
