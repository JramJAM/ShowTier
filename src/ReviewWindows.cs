// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace AnimeOrganizer
{
    internal static class ReviewWindows
    {
        internal static bool Prompt(Window owner, string message, string title, bool confirmation = false)
        {
            return Confirm(owner, message, title, confirmation ? "_Yes" : null);
        }

        internal static bool Confirm(Window owner, string message, string title, string action)
        {
            bool confirmation = action != null;
            var body = new StackPanel { Margin = new Thickness(20) };
            var dialog = Dialog(owner, title, body, 470, 180);
            dialog.MinWidth = 300;
            dialog.MinHeight = 120;
            dialog.MaxHeight = SystemParameters.WorkArea.Height;
            dialog.SizeToContent = SizeToContent.Height;
            var messageText = Text(message);
            body.Children.Add(new ScrollViewer { Content = messageText, MaxHeight = SystemParameters.WorkArea.Height / 2,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0) };
            body.Children.Add(buttons);
            var dismiss = Action(owner, confirmation ? action == "_Yes" ? "_No" : "_Cancel" : "_OK");
            dismiss.IsDefault = true;
            dismiss.IsCancel = true;
            dismiss.Click += delegate { dialog.DialogResult = false; };
            buttons.Children.Add(dismiss);
            if (confirmation)
            {
                var yes = Action(owner, action);
                yes.Style = (Style)owner.FindResource("Primary");
                yes.Margin = new Thickness(8, 0, 0, 0);
                yes.Click += delegate { dialog.DialogResult = true; };
                buttons.Children.Add(yes);
            }
            dialog.Loaded += delegate { dismiss.Focus(); };
            return dialog.ShowDialog() == true;
        }

        public static void Explain(Window owner, Row row, SortingMode mode, TierCriteria criteria)
        {
            var body = new DockPanel { Margin = new Thickness(20), LastChildFill = true };
            var dialog = Dialog(owner, "Scan decision", body, 920, 570);
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            heading.Children.Add(Heading(row.Show));
            heading.Children.Add(Text(row.Current + (row.Destination == "—" ? "" : " → " + row.Destination) + "   ·   " + row.Status));
            heading.Children.Add(Text(row.ScanReason ?? row.Detail));
            if (row.Detail != row.ScanReason) heading.Children.Add(Text(row.Detail));
            bool bitrate = mode == SortingMode.Bitrate;
            var scale = bitrate ? TierCriteria.BitsPerMegabit : TierCriteria.BytesPerGb;
            heading.Children.Add(Text(string.Format(CultureInfo.CurrentCulture,
                "{0} · Gigas at least {1} · High {2} to {3} · Low under {4}. Shared cutoffs count toward the higher tier.",
                bitrate ? "Mbps" : "Decimal GB", criteria.GigasOver / scale, criteria.HighMin / scale,
                criteria.HighMax / scale, criteria.LowUnder / scale)));
            heading.Children.Add(Text(string.Format(CultureInfo.CurrentCulture,
                "{0:N0} main episodes · Gigas {1:N0} · High {2:N0} · Low {3:N0} · {4:N0} outside tiers or unreadable",
                row.Episodes, row.Gigas, row.High, row.Low, row.Episodes - row.Gigas - row.High - row.Low)));
            DockPanel.SetDock(heading, Dock.Top);
            body.Children.Add(heading);
            var close = Action(owner, "Close");
            close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(close, Dock.Bottom);
            body.Children.Add(close);
            var grid = Table("Episode decisions");
            Column(grid, "Video or disc file", "File", 1, true);
            Column(grid, "File size", "Size", 105);
            if (bitrate) Column(grid, "Bitrate", "Bitrate", 120);
            Column(grid, "Decision", "Outcome", 175);
            grid.ItemsSource = row.EpisodeResults;
            body.Children.Add(grid);
            dialog.ShowDialog();
        }

        public static Window Dialog(Window owner, string title, UIElement body, int width, int height)
        {
            var window = new Window
            {
                Owner = owner, Title = title, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(width, SystemParameters.WorkArea.Width), Height = Math.Min(height, SystemParameters.WorkArea.Height),
                MinWidth = 580, MinHeight = 370, Resources = owner.Resources, Background = owner.Background, Foreground = owner.Foreground,
                FontFamily = owner.FontFamily, FontSize = owner.FontSize, Icon = owner.Icon, ShowInTaskbar = false, Content = body
            };
            SystemAppearance.Attach(window);
            return window;
        }

        public static Button Action(Window owner, string label)
        {
            return new Button { Content = label, Style = (Style)owner.TryFindResource(typeof(Button)), MinHeight = 34 };
        }

        public static TextBlock Text(string value)
        {
            return new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        }

        public static TextBlock Heading(string value)
        {
            var title = Text(value);
            title.FontSize = 19;
            title.FontWeight = FontWeights.SemiBold;
            return title;
        }

        public static DataGrid Table(string name)
        {
            var table = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
                CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                RowHeaderWidth = 0, ColumnHeaderHeight = 32, EnableRowVirtualization = true
            };
            table.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "GridLine");
            table.SetResourceReference(DataGrid.RowBackgroundProperty, "Surface");
            table.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "AlternateRow");
            table.SetResourceReference(Control.BackgroundProperty, "Surface");
            AutomationProperties.SetName(table, name);
            return table;
        }

        public static void Column(DataGrid grid, string header, string property, int width, bool fill = false)
        {
            var text = new Style(typeof(TextBlock));
            text.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(6, 4, 6, 4)));
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(property), ElementStyle = text,
                Width = new DataGridLength(width, fill ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Pixel)
            });
        }
    }

    // Both views show the same read-only comparison. Expanding a finished preview
    // reuses its report instead of hashing both libraries a second time.
    internal sealed class ComparisonReport
    {
        internal string LeftSummary;
        internal string RightSummary;
        internal string Summary;
        internal List<CoverageLine> Lines;

        internal static ComparisonReport Read(Row left, Row right, bool merge, Lazy<MediaCache> cache,
            CancellationToken token, IProgress<string> progress)
        {
            token.ThrowIfCancellationRequested();
            bool hasMetadata = true;
            try { MediaMetadata.ValidateAvailability(); }
            catch (System.IO.IOException) { hasMetadata = false; }
            token.ThrowIfCancellationRequested();
            if (merge)
            {
                var preview = new MergePreview(left, right, hasMetadata, token, progress);
                return new ComparisonReport { Summary = preview.Summary, Lines = preview.Lines };
            }
            var available = hasMetadata ? cache.Value : null;
            try
            {
                var result = new DuplicateComparison(left, right, available, token);
                return new ComparisonReport
                {
                    LeftSummary = result.LeftSummary, RightSummary = result.RightSummary,
                    Summary = result.CoverageSummary + Environment.NewLine +
                        "Coverage matches recognized season and episode numbers, or filenames when numbering is unavailable.",
                    Lines = result.Lines
                };
            }
            finally { if (available != null) available.Save(); }
        }
    }

    internal sealed class ComparisonWindow
    {
        private readonly Window window;
        private readonly Row left;
        private readonly Lazy<MediaCache> cache;
        private readonly bool mergePreview;
        private readonly ComboBox picker;
        private readonly DataGrid coverage;
        private readonly TextBlock leftSummary;
        private readonly TextBlock rightSummary;
        private readonly TextBlock rightPath;
        private readonly TextBlock status;
        private CancellationTokenSource operation;
        private bool closeAfterWork;
        private ComparisonReport initialReport;

        public ComparisonWindow(Window owner, Row row, IEnumerable<Row> rows, Lazy<MediaCache> cache, bool mergePreview = false)
        {
            left = row;
            this.cache = cache;
            this.mergePreview = mergePreview;
            var body = new DockPanel { Margin = new Thickness(20) };
            string title = mergePreview ? "Preview duplicate merge" : "Compare show folders";
            window = ReviewWindows.Dialog(owner, title, body, 1060, 650);
            var controls = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            controls.Children.Add(ReviewWindows.Heading(title));
            if (mergePreview) controls.Children.Add(ReviewWindows.Text("Proposed destination: " + row.ScanTargetPath));
            var label = ReviewWindows.Text("Compare with");
            controls.Children.Add(label);
            var choices = Choices(left, rows, mergePreview);
            picker = new ComboBox
            {
                Height = 34, Margin = new Thickness(0, 5, 0, 5),
                ItemsSource = choices, DisplayMemberPath = "Label", IsTextSearchEnabled = true,
                SelectedIndex = choices.Count > 0 && choices[0].IsSuggested ? 0 : -1
            };
            TextSearch.SetTextPath(picker, "Label");
            AutomationProperties.SetName(picker, "Compare with show folder");
            controls.Children.Add(picker);
            var columns = new Grid { Margin = new Thickness(0, 8, 0, 4) };
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.Children.Add(Side("Left · " + left.Show, left.FolderPath, out leftSummary));
            var right = Side("Right", "", out rightSummary);
            rightPath = (TextBlock)right.Children[1];
            right.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(right, 1);
            columns.Children.Add(right);
            controls.Children.Add(columns);
            status = ReviewWindows.Text("Choose a second show folder to compare.");
            controls.Children.Add(status);
            if (mergePreview) controls.Children.Add(ReviewWindows.Text(
                "Episodes are matched by number or filename. Bonus videos use their relative paths. " +
                "Identical means the file contents match. Different files can also reflect audio, subtitles or tags."));
            DockPanel.SetDock(controls, Dock.Top);
            body.Children.Add(controls);
            var close = ReviewWindows.Action(owner, "Close");
            close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(close, Dock.Bottom);
            body.Children.Add(close);
            coverage = ReviewWindows.Table("Episode coverage comparison");
            ReviewWindows.Column(coverage, "Episode", "Episode", 125);
            if (mergePreview) ReviewWindows.Column(coverage, "Comparison", "Result", 150);
            ReviewWindows.Column(coverage, "Left folder", "Left", 1, true);
            ReviewWindows.Column(coverage, "Right folder", "Right", 1, true);
            body.Children.Add(coverage);
            window.Loaded += async delegate { await Refresh(); };
            picker.SelectionChanged += async delegate { if (window.IsLoaded) await Refresh(); };
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (operation == null) return;
                args.Cancel = true;
                closeAfterWork = true;
                operation.Cancel();
            };
        }

        public void Show() { window.ShowDialog(); }

        internal static List<ComparisonChoice> Choices(Row left, IEnumerable<Row> rows, bool merge)
        {
            return merge ? rows.Select(peer => new ComparisonChoice
            {
                Show = peer, IsSuggested = true, Label = peer.Show + " · " + peer.Library +
                    (string.Equals(peer.FolderPath, left.ScanTargetPath, Organizer.PathComparison)
                        ? " · existing destination" : " · same proposed destination")
            }).ToList() : DuplicateComparison.Choices(left, rows);
        }

        internal void Expand(Row right, ComparisonReport report)
        {
            picker.SelectedItem = picker.Items.Cast<ComparisonChoice>().First(choice => choice.Show == right);
            initialReport = report;
            Show();
        }

        private static StackPanel Side(string title, string path, out TextBlock summary)
        {
            var side = new StackPanel();
            side.Children.Add(ReviewWindows.Heading(title));
            side.Children.Add(ReviewWindows.Text(path));
            summary = ReviewWindows.Text("");
            side.Children.Add(summary);
            return side;
        }

        private async Task Refresh()
        {
            var choice = picker.SelectedItem as ComparisonChoice;
            if (choice == null || operation != null) return;
            operation = new CancellationTokenSource();
            var token = operation.Token;
            picker.IsEnabled = false;
            rightPath.Text = choice.Show.FolderPath;
            leftSummary.Text = rightSummary.Text = "";
            coverage.ItemsSource = null;
            status.Text = mergePreview ? "Reading both video folders…" : "Reading episode coverage and bitrate…";
            try
            {
                IProgress<string> progress = new Progress<string>(message =>
                {
                    if (operation != null && operation.Token == token) status.Text = message;
                });
                var result = initialReport ?? await Task.Run(() =>
                    ComparisonReport.Read(left, choice.Show, mergePreview, cache, token, progress));
                initialReport = null;
                leftSummary.Text = result.LeftSummary;
                rightSummary.Text = result.RightSummary;
                status.Text = result.Summary;
                coverage.ItemsSource = result.Lines;
            }
            catch (OperationCanceledException) { status.Text = "Comparison canceled."; }
            catch (Exception ex) { status.Text = "Comparison failed. " + ex.Message; }
            finally
            {
                operation.Dispose();
                operation = null;
                picker.IsEnabled = true;
                if (closeAfterWork) window.Close();
            }
        }
    }
}
