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
        private void Explain()
        {
            var row = Selected;
            if (row == null || operation != null || ReadLimits(selectedMode, out var criteria) != null) return;
            var dialog = Sheet(Window, "Scan decision", 880, 540);
            bool bitrate = selectedMode == SortingMode.Bitrate;
            var labels = Preview.FormatCriteria(criteria, selectedMode);
            dialog.ContentArea.PackStart(Heading(row.Show + "  ·  " + row.Current + " → " + row.Destination +
                "  ·  " + row.Decision), false, false, 0);
            string text = row.ScanReason + (row.ScanReason == row.Detail ? "" : "\n" + row.Detail);
            dialog.ContentArea.PackStart(Text(text, true), false, false, 0);
            dialog.ContentArea.PackStart(Text((bitrate ? "Mbps" : "Decimal GB") +
                $"  ·  Gigas ≥ {labels[0]}  ·  High {labels[1]} to {labels[2]}  ·  Low < {labels[3]}\n" +
                "Shared cutoffs count toward the higher tier.", true), false, false, 0);
            dialog.ContentArea.PackStart(Text($"{row.Episodes} episodes  ·  Gigas {row.Gigas}  ·  High {row.High}  ·  Low {row.Low}" +
                $"  ·  {row.Episodes - row.Gigas - row.High - row.Low} outside tiers or unreadable", true), false, false, 0);
            var list = Table("Episode decisions", "Video or disc file", "File size", "Bitrate", "Decision");
            list.Columns[2].Visible = bitrate;
            var model = (ListStore)list.Model;
            foreach (var episode in row.EpisodeResults)
                model.AppendValues(episode.File, episode.Size, episode.Bitrate, episode.Outcome);
            dialog.ContentArea.PackStart(Scroll(list), true, true, 0);
            dialog.ShowAll();
            dialog.Run();
            Widgets.CloseDialog(dialog);
        }

        private List<ComparisonChoice> ComparisonChoices(Row left)
        {
            return left.HasDuplicateMergeConflict ? MergePreview.Peers(left, rows).Select(peer => new ComparisonChoice {
                Show = peer, IsSuggested = true, Label = peer.Show + " · " + peer.Library +
                    (peer.FolderPath == left.ScanTargetPath ? " · existing destination" : " · same proposed destination")
            }).ToList() : DuplicateComparison.Choices(left, rows);
        }

        private void Compare()
        {
            var left = Selected;
            if (left == null || operation != null) return;
            bool merge = left.HasDuplicateMergeConflict;
            var choices = ComparisonChoices(left);
            if (choices.Count == 0) { status.Text = "No second folder available. Scan again to refresh."; return; }

            var dialog = Sheet(Window, merge ? "Preview duplicate merge" : "Compare show folders", 1000, 650);
            if (merge)
                dialog.ContentArea.PackStart(Text("Proposed destination · " + left.ScanTargetPath, true), false, false, 0);
            var picker = Options("Compare with", choices.Select(c => c.Label).ToArray());
            int index = choices.FindIndex(c => c.Show == partner);
            picker.Active = index >= 0 ? index : choices[0].IsSuggested ? 0 : -1;
            dialog.ContentArea.PackStart(Text("Compare with"), false, false, 0);
            dialog.ContentArea.PackStart(picker, false, false, 0);
            var sides = Line(12);
            sides.Homogeneous = true;
            var a = Text("Left · " + left.FolderPath, true);
            var b = Text("Right", true);
            foreach (var label in new[] { a, b })
            {
                label.Selectable = true;
                sides.PackStart(label, true, true, 0);
            }
            dialog.ContentArea.PackStart(sides, false, false, 0);
            var note = Text("Choose a second folder to compare.", true);
            dialog.ContentArea.PackStart(note, false, false, 0);
            var list = Table("Episode coverage", "Episode", "Comparison", "Left folder", "Right folder");
            list.Columns[1].Visible = merge;
            dialog.ContentArea.PackStart(Scroll(list), true, true, 0);
            dialog.ContentArea.PackStart(Text(merge
                ? "Read-only preview. Identical files match byte for byte. Bonus videos match by relative path. No files will be merged."
                : "Episodes match by season and episode number, or by filename if numbering is unavailable.", true), false, false, 0);
            var model = (ListStore)list.Model;
            CancellationTokenSource comparing = null;
            bool closing = false;
            async void Load()
            {
                if (picker.Active < 0 || comparing != null) return;
                var right = choices[picker.Active].Show;
                using var current = new CancellationTokenSource();
                comparing = current;
                var token = current.Token;
                model.Clear();
                picker.Sensitive = false;
                a.Text = "Left · " + left.FolderPath;
                b.Text = "Right · " + right.FolderPath;
                note.Text = "Reading both folders…";
                var progress = new Progress<string>(message => { if (comparing == current) note.Text = message; });
                try
                {
                    var lines = await Task.Run(() => {
                        bool available = true;
                        try { MediaMetadata.ValidateAvailability(); }
                        catch (IOException) { available = false; }
                        if (merge)
                        {
                            var preview = new MergePreview(left.FolderPath, right.FolderPath, available, token, progress);
                            return (preview.Lines, preview.Summary, "", "");
                        }
                        var media = available ? cache.Value : null;
                        try
                        {
                            var result = new DuplicateComparison(left, right, media, token);
                            return (result.Lines, result.CoverageSummary, result.LeftSummary, result.RightSummary);
                        }
                        finally { media?.Save(); }
                    });
                    token.ThrowIfCancellationRequested();
                    note.Text = lines.Item2;
                    if (!merge) { a.Text += "\n" + lines.Item3; b.Text += "\n" + lines.Item4; }
                    foreach (var line in lines.Item1)
                        model.AppendValues(line.Episode, line.Result ?? "", line.Left, line.Right);
                }
                catch (OperationCanceledException) { note.Text = "Canceled."; }
                catch (Exception ex) { note.Text = "Comparison failed. " + ex.Message; }
                finally
                {
                    comparing = null;
                    picker.Sensitive = true;
                    if (closing) dialog.Respond(ResponseType.Close);
                }
            }
            picker.Changed += delegate { Load(); };
            dialog.ShowAll();
            Load();
            while (true)
            {
                dialog.Run();
                if (comparing == null) break;
                closing = true;
                comparing.Cancel();
                note.Text = "Canceling safely…";
            }
            Widgets.CloseDialog(dialog);
        }
    }
}
